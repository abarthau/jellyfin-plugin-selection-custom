using Jellyfin.Plugin.SelectionFilms.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SelectionFilms;

/// <summary>Point d'entrée du plugin.</summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Sélection Films";

    public override string Description => "Crée et tient à jour des listes de films à voir prochainement et à voir en famille.";

    // Ne jamais changer : Jellyfin identifie le plugin et sa configuration par ce GUID.
    public override Guid Id => Guid.Parse("72107376-c63b-4bae-b6e8-72793d61cc94");

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "SelectionFilms",
            DisplayName = Name,
            EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html",
            EnableInMainMenu = true,
            MenuIcon = "movie_filter"
        };
    }
}
