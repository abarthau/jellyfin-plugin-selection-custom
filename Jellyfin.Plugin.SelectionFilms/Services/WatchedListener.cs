using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Hosting;

namespace Jellyfin.Plugin.SelectionFilms.Services;

/// <summary>Relance la mise à jour quand un film vient d'être vu, ou marqué vu / non vu.</summary>
public sealed class WatchedListener(IUserDataManager userDataManager, ITaskManager taskManager) : IHostedService, IDisposable
{
    // Regroupe les changements rapprochés (marquer dix films comme vus ne lance qu'une mise à jour).
    private static readonly TimeSpan _delay = TimeSpan.FromSeconds(30);

    private Timer? _timer;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _timer = new Timer(_ => taskManager.QueueScheduledTask<RefreshSelectionsTask>());
        userDataManager.UserDataSaved += OnUserDataSaved;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        userDataManager.UserDataSaved -= OnUserDataSaved;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Dispose();

    private void OnUserDataSaved(object? sender, UserDataSaveEventArgs e)
    {
        var watchedChanged = e.SaveReason == UserDataSaveReason.TogglePlayed
            || (e.SaveReason == UserDataSaveReason.PlaybackFinished && e.UserData.Played);

        if (watchedChanged && e.Item is Movie && Plugin.Instance?.Configuration.RefreshWhenWatched == true)
        {
            _timer?.Change(_delay, Timeout.InfiniteTimeSpan);
        }
    }
}
