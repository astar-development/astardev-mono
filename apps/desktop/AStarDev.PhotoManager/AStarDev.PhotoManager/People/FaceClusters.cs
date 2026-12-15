using System.Numerics.Tensors;

namespace AStarDev.PhotoManager.People;

/// <summary>Groups face embeddings by density (DBSCAN on cosine similarity): faces with enough close neighbours start a group, and each group takes in every face close to one of its own.</summary>
internal static class FaceClusters
{
    private const double SearchTolerance = 1e-6;

    /// <summary>
    /// Groups <paramref name="faces"/>, visiting them in the order given, so the same faces always make the same groups.
    /// </summary>
    /// <param name="faces">Unit-length embeddings.</param>
    /// <param name="similarity">How similar two faces must be to count as neighbours.</param>
    /// <param name="minimumFaces">How many faces, itself included, a face needs within reach to start a group.</param>
    /// <returns>Each face's group number, or -1 for a face that belongs to no group.</returns>
    public static int[] Group(IReadOnlyList<float[]> faces, float similarity, int minimumFaces)
    {
        var index = new SimilarityIndex(faces, similarity);
        var core = new bool[faces.Count];
        for (var face = 0; face < faces.Count; face++)
        {
            var count = 1;
            if (count < minimumFaces) index.VisitSimilar(face, _ => ++count < minimumFaces);

            core[face] = count >= minimumFaces;
        }

        var groups = Enumerable.Repeat(-1, faces.Count).ToArray();
        var visited = new bool[faces.Count];
        var next = 0;
        for (var face = 0; face < faces.Count; face++)
        {
            if (visited[face] || !core[face]) continue;

            var group = next++;
            var queue = new Queue<int>([face]);
            visited[face] = true;
            var neighbours = new List<int>();
            while (queue.TryDequeue(out var member))
            {
                groups[member] = group;
                if (!core[member]) continue;

                neighbours.Clear();
                index.VisitSimilar(member, neighbour =>
                {
                    neighbours.Add(neighbour);

                    return true;
                });
                neighbours.Sort();
                foreach (var neighbour in neighbours)
                {
                    if (visited[neighbour]) continue;

                    visited[neighbour] = true;
                    queue.Enqueue(neighbour);
                }
            }
        }

        return groups;
    }

    private sealed class SimilarityIndex
    {
        private readonly IReadOnlyList<float[]> faces;
        private readonly float similarity;
        private readonly double radius;
        private readonly Node? root;

        public SimilarityIndex(IReadOnlyList<float[]> faces, float similarity)
        {
            this.faces = faces;
            this.similarity = similarity;
            var maximumNormSquared = faces.Select(SquaredNorm).DefaultIfEmpty(0).Max();
            var dotTolerance = faces.Count == 0 ? 0 : faces[0].Length * 1e-6 * Math.Max(1, maximumNormSquared);
            // A qualifying cosine dot product bounds the Euclidean distance, allowing exact tree pruning.
            var radiusSquared = float.IsNaN(similarity) || float.IsNegativeInfinity(similarity)
                ? 4 * maximumNormSquared
                : Math.Max(0, (2 * maximumNormSquared) - (2 * (similarity - dotTolerance)));
            radius = Math.Sqrt(radiusSquared) + SearchTolerance;
            root = Build(Enumerable.Range(0, faces.Count).ToArray(), 0, faces.Count);
        }

        public void VisitSimilar(int face, Func<int, bool> visit)
        {
            _ = Search(root, face, visit);
        }

        private Node? Build(int[] indices, int start, int count)
        {
            if (count == 0) return null;

            var pivot = indices[start];
            var distances = new (int Index, double Distance)[count - 1];
            for (var offset = 0; offset < distances.Length; offset++)
            {
                var index = indices[start + offset + 1];
                distances[offset] = (index, EuclideanDistance(faces[pivot], faces[index]));
            }

            Array.Sort(distances, static (first, second) =>
            {
                var order = first.Distance.CompareTo(second.Distance);

                return order != 0 ? order : first.Index.CompareTo(second.Index);
            });
            var middle = distances.Length / 2;
            var splitDistance = distances.Length == 0 ? 0 : distances[middle].Distance;
            for (var offset = 0; offset < distances.Length; offset++) indices[start + offset + 1] = distances[offset].Index;

            return new Node(
                pivot,
                splitDistance,
                Build(indices, start + 1, middle),
                Build(indices, start + middle + 1, distances.Length - middle));
        }

        private bool Search(Node? node, int face, Func<int, bool> visit)
        {
            if (node is null) return true;

            var dot = TensorPrimitives.Dot(faces[face], faces[node.Index]);
            var distance = EuclideanDistance(faces[face], faces[node.Index]);
            if (node.Index != face && !(dot < similarity) && !visit(node.Index)) return false;

            var searchInner = distance - radius <= node.SplitDistance + SearchTolerance;
            var searchOuter = distance + radius >= node.SplitDistance - SearchTolerance;
            if (searchInner && !Search(node.Inner, face, visit)) return false;

            return !searchOuter || Search(node.Outer, face, visit);
        }

        private static double EuclideanDistance(float[] first, float[] second)
        {
            var squared = 0d;
            for (var index = 0; index < first.Length; index++)
            {
                var difference = (double)first[index] - second[index];
                squared += difference * difference;
            }

            return Math.Sqrt(squared);
        }

        private static double SquaredNorm(float[] vector)
        {
            var squared = 0d;
            foreach (var value in vector) squared += (double)value * value;

            return squared;
        }

        private sealed record Node(int Index, double SplitDistance, Node? Inner, Node? Outer);
    }
}
