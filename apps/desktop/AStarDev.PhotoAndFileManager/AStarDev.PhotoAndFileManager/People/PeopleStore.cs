using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>A person as the people screen shows them: the name, how many faces, and the clearest face to show.</summary>
/// <param name="Id">The person's id.</param>
/// <param name="Name">The name; none until the user gives one.</param>
/// <param name="Faces">How many faces.</param>
/// <param name="Cover">The clearest face.</param>
internal sealed record PersonSummary(Guid Id, string? Name, int Faces, FaceSummary Cover);

/// <summary>A face and where to find it.</summary>
/// <param name="Id">The face's id.</param>
/// <param name="Path">The photo's file.</param>
/// <param name="Orientation">The photo's EXIF orientation.</param>
/// <param name="Box">The face's box as fractions of the upright photo: left, top, width, height.</param>
internal sealed record FaceSummary(Guid Id, string Path, int? Orientation, (float Left, float Top, float Width, float Height) Box);

/// <summary>
/// Groups faces into people and keeps the user's corrections. Grouping, run whenever faces were found since the last run:
/// <list type="number">
/// <item>keeps every face of a named or ignored person, and every face the user placed;</item>
/// <item>puts each new or loose face with the kept person whose average face is at least <see cref="JoinSimilarity"/> like it, so new photos of a named person join them;</item>
/// <item>groups the rest with <see cref="FaceClusters"/>; a group keeps the id of the earlier group most of its faces were in, so groups stay put across runs.</item>
/// </list>
/// </summary>
/// <param name="database">The photo index.</param>
internal sealed class PeopleStore(PhotoDatabase database)
{
    /// <summary>How similar two faces must be to link when grouping; SFace's own threshold for the same person is 0.363, and same-person pairs measured 0.6 to 0.77.</summary>
    public const float ClusterSimilarity = 0.45f;

    /// <summary>How similar a new face must be to a kept person's average face to join them.</summary>
    public const float JoinSimilarity = 0.4f;

    /// <summary>How many faces a group needs.</summary>
    public const int MinimumFaces = 2;

    /// <summary>Groups the faces found since the last run, if any.</summary>
    /// <returns>How many faces were considered; 0 when nothing was new.</returns>
    public Task<Result<int, string>> GroupAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            if (!await context.Faces.AnyAsync(face => !face.Grouped && !face.NotAPerson, token)) return 0;

            var faces = await context.Faces.Where(face => !face.NotAPerson).OrderBy(face => face.Id).ToListAsync(token);
            var people = await context.People.ToDictionaryAsync(person => person.Id, token);
            var kept = people.Values.Where(person => person.Name is not null || person.Ignored).Select(person => person.Id)
                .Union(faces.Where(face => face.Pinned && face.PersonId is not null).Select(face => face.PersonId!.Value)).ToHashSet();
            var vectors = faces.ToDictionary(face => face.Id, face => Embedding.FromBytes(face.Embedding));
            var centroids = faces.Where(face => face.PersonId is { } id && kept.Contains(id)).GroupBy(face => face.PersonId!.Value)
                .ToDictionary(person => person.Key, person => Average(person.Select(face => vectors[face.Id])));

            var pool = faces.Where(face => face.PersonId is not { } id || !kept.Contains(id)).ToList();
            var loose = new List<PhotoFace>();
            foreach (var face in pool)
            {
                // A face already in an unnamed group stays there, else splitting faces off would pull the rest of their group after them.
                if (face.Grouped && face.PersonId is not null)
                {
                    loose.Add(face);
                    continue;
                }

                var best = centroids.Select(person => (person.Key, Similarity: Embedding.Similarity(vectors[face.Id], person.Value))).DefaultIfEmpty().MaxBy(person => person.Similarity);
                if (best.Similarity >= JoinSimilarity) face.PersonId = best.Key;
                else loose.Add(face);
            }

            var groups = FaceClusters.Group([.. loose.Select(face => vectors[face.Id])], ClusterSimilarity, MinimumFaces);
            var taken = new HashSet<Guid>(kept);
            foreach (var group in loose.Select((face, index) => (Face: face, Group: groups[index])).Where(member => member.Group >= 0).GroupBy(member => member.Group)
                         .OrderByDescending(group => group.Count()).ThenBy(group => group.First().Face.Id))
            {
                var earlier = group.Select(member => member.Face.PersonId).OfType<Guid>().Where(id => !taken.Contains(id))
                    .GroupBy(id => id).OrderByDescending(ids => ids.Count()).ThenBy(ids => ids.Key).Select(ids => (Guid?)ids.Key).FirstOrDefault();
                var id = earlier ?? Guid.NewGuid();
                if (earlier is null) people[id] = context.People.Add(new Person { Id = id }).Entity;
                _ = taken.Add(id);
                foreach (var member in group) member.Face.PersonId = id;
            }

            foreach (var face in loose.Where((_, index) => groups[index] < 0)) face.PersonId = null;
            foreach (var face in faces) face.Grouped = true;
            _ = await context.SaveChangesAsync(token);
            _ = await context.People.Where(person => person.Name == null && !person.Ignored && !context.Faces.Any(face => face.PersonId == person.Id)).ExecuteDeleteAsync(token);

            return pool.Count;
        }, cancellationToken);

    /// <summary>The people to show, most faces first: everyone not ignored with at least one face.</summary>
    public Task<Result<IReadOnlyList<PersonSummary>, string>> PeopleAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var counts = await context.Faces.Where(face => face.PersonId != null).GroupBy(face => face.PersonId!.Value)
                .Select(person => new { Id = person.Key, Count = person.Count() }).ToDictionaryAsync(person => person.Id, person => person.Count, token);
            var people = await context.People.AsNoTracking().Where(person => !person.Ignored).ToListAsync(token);
            var covers = await Faces(context, context.Faces.Where(face => face.PersonId != null)).ToListAsync(token);
            var best = covers.GroupBy(face => face.Face.PersonId!.Value).ToDictionary(person => person.Key, person => person.MaxBy(face => face.Face.Sharpness * face.Face.Width)!);

            return (IReadOnlyList<PersonSummary>)[.. people.Where(person => counts.ContainsKey(person.Id) && best.ContainsKey(person.Id))
                .Select(person => new PersonSummary(person.Id, person.Name, counts[person.Id], Summary(best[person.Id])))
                .OrderByDescending(person => person.Faces).ThenBy(person => person.Name ?? "￿", StringComparer.CurrentCulture).ThenBy(person => person.Id)];
        }, cancellationToken);

    /// <summary>The faces of one person, clearest first.</summary>
    public Task<Result<IReadOnlyList<FaceSummary>, string>> FacesAsync(Guid personId, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
            (IReadOnlyList<FaceSummary>)[.. (await Faces(context, context.Faces.Where(face => face.PersonId == personId)).ToListAsync(token)).OrderByDescending(face => face.Face.Sharpness).Select(Summary)],
            cancellationToken);

    /// <summary>
    /// Names a person; a name another person already has merges the two, and an empty name takes the name away.
    /// </summary>
    /// <returns>The id of the person who now has the name, which is another person's when the two merged.</returns>
    public Task<Result<Guid, string>> NameAsync(Guid personId, string? name, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            var person = await context.People.SingleAsync(row => row.Id == personId, token);
            var namesake = name is null ? null : await context.People.FirstOrDefaultAsync(row => row.Id != personId && row.Name == name, token);
            if (namesake is not null)
            {
                await MoveAsync(context, [personId], namesake.Id, token);

                return namesake.Id;
            }

            person.Name = name;
            _ = await context.SaveChangesAsync(token);

            return personId;
        }, cancellationToken);

    /// <summary>Puts every face of <paramref name="others"/> with <paramref name="personId"/> and removes the others.</summary>
    public Task<Result<Unit, string>> MergeAsync(Guid personId, IReadOnlyCollection<Guid> others, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            await MoveAsync(context, [.. others.Where(other => other != personId)], personId, token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Takes faces away from their person into a new, unnamed person of their own.</summary>
    /// <returns>The new person's id.</returns>
    public Task<Result<Guid, string>> SplitAsync(IReadOnlyCollection<Guid> faceIds, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var id = Guid.NewGuid();
            _ = context.People.Add(new Person { Id = id });
            _ = await context.SaveChangesAsync(token);
            _ = await context.Faces.Where(face => faceIds.Contains(face.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(face => face.PersonId, id).SetProperty(face => face.Pinned, true).SetProperty(face => face.Grouped, true), token);

            return id;
        }, cancellationToken);

    /// <summary>Marks faces as not a person's, so they are never grouped.</summary>
    public Task<Result<Unit, string>> NotAPersonAsync(IReadOnlyCollection<Guid> faceIds, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            _ = await context.Faces.Where(face => faceIds.Contains(face.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(face => face.PersonId, (Guid?)null).SetProperty(face => face.NotAPerson, true), token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Ignores people: hidden here and never tagged, while their faces stay with them so they do not come back as a new group.</summary>
    public Task<Result<Unit, string>> IgnoreAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            _ = await context.People.Where(person => personIds.Contains(person.Id)).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.Ignored, true), token);

            return Unit.Instance;
        }, cancellationToken);

    private static async Task MoveAsync(PhotoIndexDbContext context, IReadOnlyCollection<Guid> from, Guid to, CancellationToken cancellationToken)
    {
        _ = await context.Faces.Where(face => face.PersonId == to || (face.PersonId != null && from.Contains(face.PersonId.Value)))
            .ExecuteUpdateAsync(setters => setters.SetProperty(face => face.PersonId, to).SetProperty(face => face.Pinned, true), cancellationToken);
        _ = await context.People.Where(person => from.Contains(person.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private static IQueryable<FaceRow> Faces(PhotoIndexDbContext context, IQueryable<PhotoFace> faces)
        => faces.AsNoTracking().Join(context.Photos.AsNoTracking().Where(photo => photo.LocalPath != null), face => face.ItemId, photo => photo.ItemId,
            (face, photo) => new FaceRow(face, photo.LocalPath!, photo.Orientation));

    private static FaceSummary Summary(FaceRow row) => new(row.Face.Id, row.Path, row.Orientation, (row.Face.Left, row.Face.Top, row.Face.Width, row.Face.Height));

    private static float[] Average(IEnumerable<float[]> vectors)
    {
        var list = vectors.ToList();
        var sum = new float[list[0].Length];
        foreach (var vector in list) System.Numerics.Tensors.TensorPrimitives.Add(sum, vector, sum);

        return Embedding.Normalise(sum);
    }

    private sealed record FaceRow(PhotoFace Face, string Path, int? Orientation);
}
