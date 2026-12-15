using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.SelectionFilms.Services;

/// <summary>Tâche planifiée qui met les sélections à jour, chaque nuit par défaut.</summary>
public class RefreshSelectionsTask(SelectionService service) : IScheduledTask
{
    public string Name => "Mettre à jour les sélections de films";

    public string Key => "SelectionFilmsRefresh";

    public string Description => "Met à jour les listes de lecture créées à partir de vos sélections.";

    public string Category => "Sélection Custom";

    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        => service.RefreshAsync(Plugin.Instance!.Configuration, progress, cancellationToken);

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() =>
    [
        new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(4).Ticks
        }
    ];
}
