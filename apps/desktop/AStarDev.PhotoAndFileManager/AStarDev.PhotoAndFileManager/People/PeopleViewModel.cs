using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>A person's card: the clearest face, the name to edit, how many faces, and whether it is selected for merging or ignoring.</summary>
internal sealed partial class PersonCardViewModel : ObservableObject
{
    private readonly Func<PersonCardViewModel, string?, Task> rename;

    /// <summary>Shows <paramref name="person"/>; a changed name is passed to <paramref name="rename"/>.</summary>
    public PersonCardViewModel(PersonSummary person, string facesText, Func<PersonCardViewModel, string?, Task> rename)
    {
        (Id, Cover, FacesText, this.rename) = (person.Id, person.Cover, facesText, rename);
        name = person.Name ?? string.Empty;
    }

    /// <summary>The person's id.</summary>
    public Guid Id { get; }

    /// <summary>The face shown on the card.</summary>
    public FaceSummary Cover { get; }

    /// <summary>How many faces, such as "12 faces".</summary>
    public string FacesText { get; }

    /// <summary>The name; saved when it changes.</summary>
    public string Name
    {
        get => name;
        set
        {
            if (!SetProperty(ref name, value)) return;

            Renaming = rename(this, value);
        }
    }

    /// <summary>The last name change being saved.</summary>
    public Task Renaming { get; private set; } = Task.CompletedTask;

    /// <summary>The face, once rendered.</summary>
    [ObservableProperty]
    public partial IImage? Face { get; set; }

    /// <summary>Whether the card is selected for merging or ignoring.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    private string name;
}

/// <summary>One face of the person opened on the people screen.</summary>
/// <param name="face">The face.</param>
internal sealed partial class FaceTileViewModel(FaceSummary face) : ObservableObject
{
    /// <summary>The face.</summary>
    public FaceSummary Face { get; } = face;

    /// <summary>The face, once rendered.</summary>
    [ObservableProperty]
    public partial IImage? Image { get; set; }

    /// <summary>Whether the face is selected for splitting off or marking as not a person.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// The people screen: a card for every person, most faces first, to name, merge or ignore; opening a card shows its faces, to split some off into a person of their own
/// or mark them as not a person. Grouping happens in the background; the screen shows its result when refreshed.
/// </summary>
/// <param name="store">Reads and changes the people.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats the counts.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="render">Renders a face; <see cref="FaceCrop.Render"/> outside tests.</param>
/// <param name="post">Runs an action on the UI thread.</param>
internal sealed partial class PeopleViewModel(
    PeopleStore store,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Func<FaceSummary, Option<byte[]>> render,
    Action<Action> post) : ObservableObject
{
    /// <summary>The people, most faces first.</summary>
    public ObservableCollection<PersonCardViewModel> People { get; } = [];

    /// <summary>The faces of the opened person, clearest first.</summary>
    public ObservableCollection<FaceTileViewModel> Faces { get; } = [];

    /// <summary>The opened person; none while the cards show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPersonOpen))]
    public partial PersonCardViewModel? OpenPerson { get; private set; }

    /// <summary>Whether a person's faces show instead of the cards.</summary>
    public bool IsPersonOpen => OpenPerson is not null;

    /// <summary>What went wrong, or that there is nobody yet; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Renders the card's face, unless it has one already.</summary>
    public async Task ShowFaceAsync(PersonCardViewModel card)
    {
        if (card.Face is not null) return;

        var image = await RenderAsync(card.Cover);
        post(() => card.Face ??= image);
    }

    /// <summary>Renders the face tile's image, unless it has one already.</summary>
    public async Task ShowFaceAsync(FaceTileViewModel tile)
    {
        if (tile.Image is not null) return;

        var image = await RenderAsync(tile.Face);
        post(() => tile.Image ??= image);
    }

    /// <summary>Loads the people again.</summary>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var read = await store.PeopleAsync(cancellationToken);
        post(() =>
        {
            People.Clear();
            _ = read.Tap(
                people =>
                {
                    foreach (var person in people) People.Add(new PersonCardViewModel(person, person.Faces == 1 ? localisation.Get(PhotoManagerText.PersonOneFace) : localisation.Format(PhotoManagerText.PersonFaces, ("count", person.Faces.ToString(culture))), RenameAsync));
                    MessageText = people.Count == 0 ? localisation.Get(PhotoManagerText.PeopleEmpty) : string.Empty;
                },
                Show);
        });
    }

    /// <summary>Merges the selected people into the one with a name, else the one with the most faces.</summary>
    [RelayCommand]
    private async Task MergeAsync(CancellationToken cancellationToken)
    {
        var selected = People.Where(person => person.IsSelected).ToList();
        if (selected.Count < 2) return;

        var target = selected.FirstOrDefault(person => person.Name.Length > 0) ?? selected[0];
        await AfterAsync(await store.MergeAsync(target.Id, [.. selected.Select(person => person.Id)], cancellationToken), cancellationToken);
    }

    /// <summary>Ignores the selected people.</summary>
    [RelayCommand]
    private async Task IgnoreAsync(CancellationToken cancellationToken)
    {
        var selected = People.Where(person => person.IsSelected).Select(person => person.Id).ToList();
        if (selected.Count == 0) return;

        await AfterAsync(await store.IgnoreAsync(selected, cancellationToken), cancellationToken);
    }

    /// <summary>Shows a person's faces.</summary>
    [RelayCommand]
    private async Task OpenAsync(PersonCardViewModel person, CancellationToken cancellationToken)
    {
        var read = await store.FacesAsync(person.Id, cancellationToken);
        post(() =>
        {
            Faces.Clear();
            _ = read.Tap(
                faces =>
                {
                    foreach (var face in faces) Faces.Add(new FaceTileViewModel(face));
                    OpenPerson = person;
                },
                Show);
        });
    }

    /// <summary>Goes back to the cards.</summary>
    [RelayCommand]
    private Task CloseAsync(CancellationToken cancellationToken)
    {
        OpenPerson = null;
        Faces.Clear();

        return RefreshAsync(cancellationToken);
    }

    /// <summary>Moves the selected faces into a new person of their own.</summary>
    [RelayCommand]
    private Task SplitOffAsync(CancellationToken cancellationToken)
        => OnSelectedFacesAsync(async (faces, token) => (await store.SplitAsync(faces, token)).Map(_ => Unit.Instance), cancellationToken);

    /// <summary>Marks the selected faces as not a person's.</summary>
    [RelayCommand]
    private Task NotAPersonAsync(CancellationToken cancellationToken) => OnSelectedFacesAsync(store.NotAPersonAsync, cancellationToken);

    private async Task OnSelectedFacesAsync(Func<IReadOnlyCollection<Guid>, CancellationToken, Task<Result<Unit, string>>> change, CancellationToken cancellationToken)
    {
        var selected = Faces.Where(face => face.IsSelected).ToList();
        if (selected.Count == 0) return;

        var changed = await change([.. selected.Select(face => face.Face.Id)], cancellationToken);
        post(() => _ = changed.Tap(done => { foreach (var face in selected) _ = Faces.Remove(face); }, Show));
    }

    private async Task RenameAsync(PersonCardViewModel card, string? name)
    {
        var renamed = await store.NameAsync(card.Id, name, CancellationToken.None);
        if (renamed is Ok<Guid, string> { Value: var id } && id != card.Id) await RefreshAsync(CancellationToken.None);
        else post(() => _ = renamed.Tap(_ => MessageText = string.Empty, Show));
    }

    private async Task AfterAsync(Result<Unit, string> changed, CancellationToken cancellationToken)
    {
        if (changed is Fail<Unit, string> failed) post(() => Show(failed.Error));
        else await RefreshAsync(cancellationToken);
    }

    private void Show(string reason) => MessageText = localisation.Format(PhotoManagerText.PeopleFailed, ("reason", reason));

    private async Task<IImage?> RenderAsync(FaceSummary face)
        => (await Task.Run(() => render(face))) is Option<byte[]>.Some some ? images(new MemoryStream(some.Value)) : null;
}
