using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SelectionFilms.Services;

/// <summary>Déclare les services du plugin auprès de Jellyfin.</summary>
public class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<PlaylistStore>();
        serviceCollection.AddSingleton<SelectionService>();
        serviceCollection.AddHostedService<WatchedListener>();
    }
}
