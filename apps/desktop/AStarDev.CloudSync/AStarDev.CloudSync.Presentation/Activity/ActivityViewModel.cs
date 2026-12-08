using System.Collections.ObjectModel;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Operations;

namespace AStarDev.CloudSync.Presentation.Activity;

/// <summary>The Activity screen: what is happening now. Shows what the daemon reports for each job, then the pending and running operations the daemon queued.</summary>
internal sealed class ActivityViewModel : OperationListViewModel, IScreen
{
    private readonly ILocalisationService localisation;

    /// <summary>Creates the screen with its filters and starts following the daemon's activities.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="culture">Formats every date, time and number.</param>
    /// <param name="connection">Holds the activities and the queue the daemon reported; the screen rebuilds its rows whenever they change.</param>
    public ActivityViewModel(ILocalisationService localisation, ICultureService culture, ConnectionViewModel connection)
        : base(localisation, culture, [OperationStatus.Pending, OperationStatus.Running], true)
    {
        this.localisation = localisation;
        void Rebuild()
        {
            DaemonActivities.Clear();
            foreach (var activity in connection.Activities) DaemonActivities.Add(new DaemonActivityRowViewModel(activity, localisation, culture));
            OnPropertyChanged(nameof(HasDaemonActivities));
        }

        connection.Activities.CollectionChanged += (_, _) => Rebuild();
        Rebuild();
        FollowQueue(connection, _ => { });
    }

    /// <summary>What the daemon is doing for each job, in the daemon's own numbers.</summary>
    public ObservableCollection<DaemonActivityRowViewModel> DaemonActivities { get; } = [];

    /// <summary>Whether the daemon has reported anything, so the section can hide itself when idle.</summary>
    public bool HasDaemonActivities => DaemonActivities.Count > 0;

    /// <summary>Heading of the daemon activity section.</summary>
    public string DaemonActivitiesHeading => localisation.Get(ActivityText.Daemon_Heading);

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Activity;

    /// <inheritdoc/>
    public string Title => localisation.Get(ActivityText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(ActivityText.Glyph);
}
