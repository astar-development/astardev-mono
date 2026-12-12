using System.Numerics.Tensors;

namespace AStarDev.PhotoManager.People;

/// <summary>Groups face embeddings by density (DBSCAN on cosine similarity): faces with enough close neighbours start a group, and each group takes in every face close to one of its own.</summary>
internal static class FaceClusters
{
    /// <summary>
    /// Groups <paramref name="faces"/>, visiting them in the order given, so the same faces always make the same groups.
    /// shortcut: compares every pair, fine for tens of thousands of faces; index the embeddings when libraries grow far beyond that.
    /// </summary>
    /// <param name="faces">Unit-length embeddings.</param>
    /// <param name="similarity">How similar two faces must be to count as neighbours.</param>
    /// <param name="minimumFaces">How many faces, itself included, a face needs within reach to start a group.</param>
    /// <returns>Each face's group number, or -1 for a face that belongs to no group.</returns>
    public static int[] Group(IReadOnlyList<float[]> faces, float similarity, int minimumFaces)
    {
        var neighbours = faces.Select((_, index) => new List<int>()).ToArray();
        for (var first = 0; first < faces.Count; first++)
        {
            for (var second = first + 1; second < faces.Count; second++)
            {
                if (TensorPrimitives.Dot(faces[first], faces[second]) < similarity) continue;

                neighbours[first].Add(second);
                neighbours[second].Add(first);
            }
        }

        var groups = Enumerable.Repeat(-1, faces.Count).ToArray();
        var visited = new bool[faces.Count];
        var next = 0;
        for (var face = 0; face < faces.Count; face++)
        {
            if (visited[face] || neighbours[face].Count + 1 < minimumFaces) continue;

            var group = next++;
            var queue = new Queue<int>([face]);
            visited[face] = true;
            while (queue.TryDequeue(out var member))
            {
                groups[member] = group;
                if (neighbours[member].Count + 1 < minimumFaces) continue;

                foreach (var neighbour in neighbours[member].Where(neighbour => !visited[neighbour]))
                {
                    visited[neighbour] = true;
                    queue.Enqueue(neighbour);
                }
            }
        }

        return groups;
    }
}
