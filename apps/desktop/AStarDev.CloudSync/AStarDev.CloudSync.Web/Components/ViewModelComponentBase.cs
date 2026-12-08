using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.AspNetCore.Components;

namespace AStarDev.CloudSync.Web.Components;

/// <summary>
/// A component that re-renders whenever a view model it observes changes, as an Avalonia binding updates its control.
/// A derived component calls <see cref="Observe(INotifyPropertyChanged)"/> for each view model and <see cref="ObserveList"/> for each list it shows, normally in <c>OnInitialized</c>.
/// </summary>
public abstract class ViewModelComponentBase : ComponentBase, IDisposable
{
    private readonly List<INotifyPropertyChanged> properties = [];
    private readonly List<INotifyCollectionChanged> collections = [];

    /// <summary>Re-renders when <paramref name="viewModel"/> raises <see cref="INotifyPropertyChanged.PropertyChanged"/>, until the component is disposed.</summary>
    /// <param name="viewModel">The view model to follow.</param>
    protected void Observe(INotifyPropertyChanged viewModel)
    {
        viewModel.PropertyChanged += OnPropertyChanged;
        properties.Add(viewModel);
    }

    /// <summary>Re-renders when <paramref name="collection"/> raises <see cref="INotifyCollectionChanged.CollectionChanged"/>, until the component is disposed.</summary>
    /// <param name="collection">The list to follow.</param>
    protected void ObserveList(INotifyCollectionChanged collection)
    {
        collection.CollectionChanged += OnCollectionChanged;
        collections.Add(collection);
    }

    /// <summary>Stops following every view model and list, so a closed page does not keep the circuit's view models busy.</summary>
    public void Dispose()
    {
        foreach (var viewModel in properties) viewModel.PropertyChanged -= OnPropertyChanged;
        foreach (var collection in collections) collection.CollectionChanged -= OnCollectionChanged;
        properties.Clear();
        collections.Clear();
        GC.SuppressFinalize(this);
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e) => _ = InvokeAsync(StateHasChanged);

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => _ = InvokeAsync(StateHasChanged);
}
