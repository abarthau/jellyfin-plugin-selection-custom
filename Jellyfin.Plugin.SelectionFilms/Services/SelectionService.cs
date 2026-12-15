using System.Globalization;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SelectionFilms.Configuration;
using Jellyfin.Plugin.SelectionFilms.Selection;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Playlists;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Playlists;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SelectionFilms.Services;

/// <summary>Calcule les sélections et les écrit dans des listes de lecture Jellyfin.</summary>
public class SelectionService(
    ILibraryManager libraryManager,
    IUserManager userManager,
    IUserDataManager userDataManager,
    IPlaylistManager playlistManager,
    PlaylistStore store,
    ILogger<SelectionService> logger)
{
    private const string FamilyKey = "family";

    public async Task RefreshAsync(PluginConfiguration config, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var activeUsers = userManager.GetUsers().Where(u => !u.HasPermission(PermissionKind.IsDisabled)).ToList();
        var playlists = store.Load();
        var wanted = new HashSet<string>();

        var soonUsers = !config.SoonEnabled
            ? []
            : config.SoonUserIds.Length == 0
                ? activeUsers
                : activeUsers.Where(u => config.SoonUserIds.Contains(u.Id)).ToList();
        var steps = soonUsers.Count + 1;

        for (var i = 0; i < soonUsers.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var user = soonUsers[i];
            var key = "soon:" + user.Id.ToString("N", CultureInfo.InvariantCulture);
            wanted.Add(key);

            // L'échec d'un utilisateur ne doit pas priver les autres de leur liste.
            try
            {
                var films = SelectSoon(user, config);
                await WritePlaylistAsync(playlists, key, config.SoonName, user, [], films).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Échec de la sélection de {User}", user.Username);
            }

            progress.Report(100.0 * (i + 1) / steps);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var family = GetFamily(config, activeUsers);
        if (family.Count > 0)
        {
            wanted.Add(FamilyKey);
            var films = SelectFamily(family, config);
            var shares = family.Skip(1).Select(u => new PlaylistUserPermissions(u.Id)).ToList();
            await WritePlaylistAsync(playlists, FamilyKey, config.FamilyName, family[0], shares, films).ConfigureAwait(false);
        }

        // Retire les listes du plugin qui ne sont plus demandées.
        foreach (var (key, id) in playlists.Where(p => !wanted.Contains(p.Key)).ToList())
        {
            DeletePlaylist(id);
            playlists.Remove(key);
            store.Save(playlists);
        }

        progress.Report(100);
    }

    // Le premier membre possède la liste ; un administrateur est préféré.
    private static List<User> GetFamily(PluginConfiguration config, List<User> activeUsers)
    {
        if (!config.FamilyEnabled)
        {
            return [];
        }

        var administrators = activeUsers.Where(u => u.HasPermission(PermissionKind.IsAdministrator));
        return config.FamilyUserIds.Length == 0
            ? administrators.Take(1).ToList()
            : activeUsers
                .Where(u => config.FamilyUserIds.Contains(u.Id))
                .OrderByDescending(u => u.HasPermission(PermissionKind.IsAdministrator))
                .ToList();
    }

    private IReadOnlyList<Film> SelectSoon(User user, PluginConfiguration config)
    {
        var library = LoadLibrary(user);
        return FilmSelector.Select(
            library.Films,
            library.WatchedKeys,
            FilmSelector.BuildTaste(library.Watched),
            new Criteria
            {
                Size = config.SoonSize,
                MinRating = config.SoonMinRating,
                RotationDays = config.RotationDays,
                Seed = user.Id.ToString("N", CultureInfo.InvariantCulture)
            },
            DateTime.Now);
    }

    private IReadOnlyList<Film> SelectFamily(List<User> family, PluginConfiguration config)
    {
        var libraries = family.Select(LoadLibrary).ToList();

        // Seuls les films accessibles à chaque membre (bibliothèques, contrôle parental) sont proposés.
        var films = libraries
            .Skip(1)
            .Select(l => l.Films.Select(f => f.Id).ToHashSet())
            .Aggregate(libraries[0].Films.AsEnumerable(), (common, ids) => common.Where(f => ids.Contains(f.Id)));

        var watched = new HashSet<string>(libraries[0].WatchedKeys);
        foreach (var library in libraries.Skip(1))
        {
            if (config.FamilyUnseenByAll)
            {
                watched.UnionWith(library.WatchedKeys);
            }
            else
            {
                watched.IntersectWith(library.WatchedKeys);
            }
        }

        return FilmSelector.Select(
            films.ToList(),
            watched,
            FilmSelector.BuildTaste(libraries.SelectMany(l => l.Watched)),
            new Criteria
            {
                Size = config.FamilySize,
                MinRating = config.FamilyMinRating,
                RotationDays = config.RotationDays,
                Seed = FamilyKey,
                MaxAge = config.FamilyMaxAge,
                AllowUnrated = config.FamilyAllowUnrated,
                MaxMinutes = config.FamilyMaxMinutes,
                RequiredGenres = config.FamilyGenres,
                ExcludedGenres = config.FamilyExcludedGenres
            },
            DateTime.Now);
    }

    private UserLibrary LoadLibrary(User user)
    {
        // La requête liée à l'utilisateur applique ses droits d'accès et son contrôle parental.
        var movies = libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = [BaseItemKind.Movie],
            Recursive = true,
            IsVirtualItem = false,
            DtoOptions = new DtoOptions(false) { Fields = [ItemFields.ProviderIds, ItemFields.Genres] }
        }).OfType<Movie>().ToList();

        var userData = userDataManager.GetUserDataBatch(movies, user);
        var films = movies.Select(ToFilm).ToList();
        var watched = films
            .Where(f => userData.TryGetValue(f.Id, out var data) && data.Played)
            .Select(f => (Film: f, Favorite: userData[f.Id].IsFavorite))
            .ToList();

        return new UserLibrary(films, watched, watched.Select(w => w.Film.Key).ToHashSet());
    }

    private static Film ToFilm(Movie movie)
    {
        var tmdb = movie.GetProviderId(MetadataProvider.Tmdb);
        var saga = movie.GetProviderId(MetadataProvider.TmdbCollection);
        return new Film
        {
            Id = movie.Id,
            Name = movie.Name ?? string.Empty,
            Genres = movie.Genres ?? [],
            Rating = movie.CommunityRating ?? movie.CriticRating / 10,
            Released = movie.PremiereDate
                ?? (movie.ProductionYear is > 0 and < 9999 ? new DateTime(movie.ProductionYear.Value, 12, 31) : null),
            Added = movie.DateCreated,
            Age = movie.GetParentalRatingScore()?.Score,
            Minutes = movie.RunTimeTicks is { } ticks ? (int)TimeSpan.FromTicks(ticks).TotalMinutes : null,
            Saga = string.IsNullOrEmpty(saga) ? null : saga,
            Key = string.IsNullOrEmpty(tmdb) ? movie.Id.ToString("N", CultureInfo.InvariantCulture) : "tmdb" + tmdb
        };
    }

    private async Task WritePlaylistAsync(
        Dictionary<string, Guid> playlists,
        string key,
        string name,
        User owner,
        List<PlaylistUserPermissions> shares,
        IReadOnlyList<Film> films)
    {
        var ids = films.Select(f => f.Id).ToList();
        var playlist = playlists.TryGetValue(key, out var playlistId)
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
            playlists[key] = Guid.Parse(created.Id);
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

    private sealed record UserLibrary(
        List<Film> Films,
        List<(Film Film, bool Favorite)> Watched,
        HashSet<string> WatchedKeys);
}
