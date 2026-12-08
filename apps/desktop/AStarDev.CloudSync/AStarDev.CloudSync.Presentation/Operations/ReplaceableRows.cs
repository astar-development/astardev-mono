using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace AStarDev.CloudSync.Presentation.Operations;

/// <summary>Rows replaced as a whole: the list hears that it was emptied, which drops its selection, and then once that it was filled, however many rows arrive.</summary>
internal sealed class ReplaceableRows : ObservableCollection<OperationRowViewModel>
{
    /// <summary>Replaces every row with <paramref name="rows"/>, in their order.</summary>
    /// <param name="rows">The rows to show.</param>
    public void ReplaceWith(IEnumerable<OperationRowViewModel> rows)
    {
        Clear();
        foreach (var row in rows) Items.Add(row);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
