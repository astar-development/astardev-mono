using System.Numerics.Tensors;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>
/// Groups face embeddings with Chinese whispers on a nearest-neighbour graph: each face links to its <see cref="Neighbours"/> most similar faces that are similar enough,
/// then every face takes, round after round, the group its links weigh most towards. A face takes one group, so a few in-between faces cannot chain two people together
/// the way single-link grouping does.
/// </summary>
internal static class FaceClusters
{
    /// <summary>How many of its most similar faces each face links to; few enough that the faces a person's own faces outnumber cannot pull two people together.</summary>
    private const int Neighbours = 10;

    /// <summary>The most rounds of passing groups on; grouping usually settles well before.</summary>
    private const int MaximumRounds = 30;

    /// <summary>
    /// Groups <paramref name="faces"/>, visiting them in the order given, so the same faces always make the same groups.
    /// </summary>
    /// <param name="faces">Unit-length embeddings.</param>
    /// <param name="similarity">How similar two faces must be to link.</param>
    /// <param name="minimumFaces">How many faces a group needs to count as one.</param>
    /// <returns>Each face's group number, or -1 for a face that belongs to no group.</returns>
    public static int[] Group(IReadOnlyList<float[]> faces, float similarity, int minimumFaces)
    {
        var links = Links(faces, similarity);
        var labels = Enumerable.Range(0, faces.Count).ToArray();
        var weights = new Dictionary<int, float>();
        for (var round = 0; round < MaximumRounds; round++)
        {
            var changed = false;
            for (var face = 0; face < faces.Count; face++)
            {
                if (links[face].Count == 0) continue;

                weights.Clear();
                foreach (var (other, weight) in links[face]) weights[labels[other]] = weights.GetValueOrDefault(labels[other]) + weight;
                var best = weights.OrderByDescending(label => label.Value).ThenBy(label => label.Key).First().Key;
                changed |= best != labels[face];
                labels[face] = best;
            }

            if (!changed) break;
        }

        var sizes = labels.CountBy(label => label).ToDictionary();
        var numbers = new Dictionary<int, int>();

        return [.. labels.Select(label => sizes[label] < minimumFaces ? -1 : numbers.TryGetValue(label, out var number) ? number : numbers[label] = numbers.Count)];
    }

    private static Dictionary<int, float>[] Links(IReadOnlyList<float[]> faces, float similarity)
    {
        var nearest = new (int Face, float Similarity)[faces.Count][];
        _ = Parallel.For(0, faces.Count, face => nearest[face] = Nearest(faces, face, similarity));
        var links = faces.Select(_ => new Dictionary<int, float>()).ToArray();
        for (var face = 0; face < faces.Count; face++)
        {
            foreach (var (other, weight) in nearest[face])
            {
                links[face][other] = weight;
                links[other][face] = weight;
            }
        }

        return links;
    }

    private static (int Face, float Similarity)[] Nearest(IReadOnlyList<float[]> faces, int face, float similarity)
    {
        var nearest = new PriorityQueue<int, float>(Neighbours + 1);
        for (var other = 0; other < faces.Count; other++)
        {
            if (other == face) continue;

            var weight = TensorPrimitives.Dot(faces[face], faces[other]);
            if (weight < similarity) continue;

            nearest.Enqueue(other, weight);
            if (nearest.Count > Neighbours) _ = nearest.Dequeue();
        }

        return [.. nearest.UnorderedItems];
    }
}
