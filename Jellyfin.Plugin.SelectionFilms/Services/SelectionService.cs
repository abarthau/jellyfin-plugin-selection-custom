using System.Globalization;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SelectionFilms.Configuration;
using Jellyfin.Plugin.SelectionFilms.Selection;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Playlists;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.Playlists;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SelectionFilms.Services;

/// <summary>Calcule les sélections et les écrit dans des listes de lecture Jellyfin.</summary>
public class SelectionService(
    ILibraryManager libraryManager,
    IUserManager userManager,
    IUserDataManager userDataManager,
    ILocalizationManager localization,
    IPlaylistManager playlistManager,
    PlaylistStore store,
    ILogger<SelectionService> logger)
{
    public FilmLibrary OpenLibrary() => new(libraryManager, userDataManager, localization);

    /// <summary>Calcule une sélection sans rien écrire, pour son premier destinataire.</summary>
    /// <returns>Le destinataire et son résultat ; null si la sélection n'a pas de destinataire.</returns>
    public (User Recipient, SelectionResult Result)? Preview(SelectionDefinition definition)
    {
        var target = GetTargets(definition, GetActiveUsers()).FirstOrDefault();
        return target is null ? null : (target.Users[0], Compute(OpenLibrary(), definition, target));
    }

    public async Task RefreshAsync(PluginConfiguration config, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var activeUsers = GetActiveUsers();
        var library = OpenLibrary();
        var playlists = store.Load();
        var wanted = new HashSet<string>();
        var work = config.Selections
            .Where(s => s.Enabled)
            .SelectMany(s => GetTargets(s, activeUsers).Select(t => (Definition: s, Target: t)))
            .ToList();

        var failures = 0;
        for (var i = 0; i < work.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (definition, target) = work[i];
            wanted.Add(target.Key);

            // L'échec d'une sélection ne doit pas bloquer les autres ; sa liste reste telle quelle.
            try
            {
                var films = Compute(library, definition, target).Films;
                await WritePlaylistAsync(playlists, definition.Name, target, films).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures++;
                logger.LogError(ex, "Échec de la sélection « {Name} » pour {User}", definition.Name, target.Users[0].Username);
            }

            progress.Report(100.0 * (i + 1) / (work.Count + 1));
        }

        // Retire les listes du plugin qui ne sont plus demandées.
        foreach (var (key, id) in playlists.Where(p => !wanted.Contains(p.Key)).ToList())
        {
            DeletePlaylist(id);
            playlists.Remove(key);
            store.Save(playlists);
        }

        progress.Report(100);

        if (failures > 0)
        {
            // Marque la tâche en échec dans le tableau de bord.
            throw new InvalidOperationException($"{failures} liste(s) non mise(s) à jour : voir les erreurs précédentes du journal.");
        }
    }

    private static SelectionResult Compute(FilmLibrary library, SelectionDefinition definition, Target target)
        => FilmSelector.Select(library.GetCandidates(target.Users), definition, target.Key, DateTime.Now);

    private List<User> GetActiveUsers()
        => userManager.GetUsers().Where(u => !u.HasPermission(PermissionKind.IsDisabled)).ToList();

    private static List<Target> GetTargets(SelectionDefinition definition, List<User> activeUsers)
    {
        // Le premier utilisateur d'une liste partagée la possède ; un administrateur est préféré.
        var byRole = activeUsers.OrderByDescending(u => u.HasPermission(PermissionKind.IsAdministrator)).ToList();
        var chosen = byRole.Where(u => definition.UserIds.Contains(u.Id)).ToList();

        if (definition.Audience == SelectionAudience.EachUser)
        {
            return (definition.UserIds.Length == 0 ? byRole : chosen)
                .Select(u => new Target($"{definition.Id}:{u.Id.ToString("N", CultureInfo.InvariantCulture)}", [u]))
                .ToList();
        }

        var users = definition.UserIds.Length == 0 ? byRole.Take(1).ToList() : chosen;
        return users.Count == 0 ? [] : [new Target(definition.Id, users)];
    }

    private async Task WritePlaylistAsync(Dictionary<string, Guid> playlists, string name, Target target, IReadOnlyList<Film> films)
    {
        var owner = target.Users[0];
        var shares = target.Users.Skip(1).Select(u => new PlaylistUserPermissions(u.Id)).ToList();
        var ids = films.Select(f => f.Id).ToList();
        var playlist = playlists.TryGetValue(target.Key, out var playlistId)
            ? libraryManager.GetItemById(playlistId) as Playlist
            : null;

        // Propriétaire changé, ou liste devenue invisible pour lui : on repart d'une liste neuve.
        if (playlist is not null
            && (!playlist.OwnerUserId.Equals(owner.Id) || playlistManager.GetPlaylistForUser(playlist.Id, owner.Id) is null))
        {
            DeletePlaylist(playlist.Id);
            playlist = null;
        }

        if (playlist is null)
        {
            if (ids.Count == 0)
            {
                logger.LogInformation("Aucun film ne correspond aux critères de « {Name} » pour {User}", name, owner.Username);
                return;
            }

            var created = await playlistManager.CreatePlaylist(new PlaylistCreationRequest
            {
                Name = name,
                UserId = owner.Id,
                ItemIdList = ids,
                MediaType = MediaType.Video,
                Users = shares,
                Public = false
            }).ConfigureAwait(false);

            // Enregistré aussitôt : une interruption ne doit pas laisser de liste orpheline.
            playlists[target.Key] = Guid.Parse(created.Id);
            store.Save(playlists);
            logger.LogInformation("Liste « {Name} » créée pour {User} ({Count} films)", name, owner.Username, ids.Count);
            return;
        }

        var sameFilms = playlist.LinkedChildren.Select(c => c.ItemId).SequenceEqual(ids.Select(id => (Guid?)id));
        var sameShares = playlist.Shares.Select(s => s.UserId).ToHashSet().SetEquals(shares.Select(s => s.UserId));
        if (sameFilms && sameShares && playlist.Name == name)
        {
            return;
        }

        await playlistManager.UpdatePlaylist(new PlaylistUpdateRequest
        {
            Id = playlist.Id,
            UserId = owner.Id,
            Name = name,
            Ids = sameFilms ? null : ids,
            Users = shares
        }).ConfigureAwait(false);
        logger.LogInformation("Liste « {Name} » mise à jour pour {User} ({Count} films)", name, owner.Username, ids.Count);
    }

    // Supprime la liste elle-même, jamais les films qu'elle contient.
    private void DeletePlaylist(Guid id)
    {
        if (libraryManager.GetItemById(id) is Playlist playlist)
        {
            libraryManager.DeleteItem(playlist, new DeleteOptions { DeleteFileLocation = true }, true);
        }
    }

    /// <summary>Une liste de lecture à tenir à jour : sa clé de suivi et ses destinataires.</summary>
    private sealed record Target(string Key, List<User> Users);
}
