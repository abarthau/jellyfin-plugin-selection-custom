using System.Text.Json;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SelectionFilms.Services;

/// <summary>
/// Mémorise les listes créées par le plugin, pour ne jamais modifier ni supprimer une liste
/// faite à la main qui porterait le même nom.
/// </summary>
public class PlaylistStore(IApplicationPaths paths, ILogger<PlaylistStore> logger)
{
    private string FilePath => Path.Combine(paths.PluginConfigurationsPath, "Jellyfin.Plugin.SelectionFilms.playlists.json");

    public Dictionary<string, Guid> Load()
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, Guid>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Fichier {Path} illisible : de nouvelles listes seront créées", FilePath);
            return [];
        }
    }

    public void Save(Dictionary<string, Guid> playlists)
    {
        Directory.CreateDirectory(paths.PluginConfigurationsPath);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(playlists));
        File.Move(temporary, FilePath, overwrite: true);
    }
}
