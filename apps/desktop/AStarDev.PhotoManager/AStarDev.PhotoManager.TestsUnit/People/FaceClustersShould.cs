using System.Numerics.Tensors;
using AStarDev.PhotoManager.Ai;
using AStarDev.PhotoManager.People;

namespace AStarDev.PhotoManager.TestsUnit.People;

public sealed class FaceClustersShould
{
    [Fact]
    public void group_close_faces_and_leave_a_lone_face_out()
    {
        float[][] faces = [Near(0, 0.1f), Near(1, 0.1f), Near(0, 0.2f), Near(1, 0.2f), Near(2, 0)];

        FaceClusters.Group(faces, 0.9f, 2).ShouldBe([0, 1, 0, 1, -1]);
    }

    [Fact]
    public void reach_a_face_through_a_chain_of_neighbours()
    {
        float[][] faces = [Angle(0), Angle(20), Angle(40), Angle(60)];

        FaceClusters.Group(faces, MathF.Cos(25 * MathF.PI / 180), 2).ShouldBe([0, 0, 0, 0]);
        FaceClusters.Group(faces, MathF.Cos(15 * MathF.PI / 180), 2).ShouldBe([-1, -1, -1, -1]);
    }

    [Fact]
    public void give_the_same_groups_for_the_same_faces()
    {
        float[][] faces = [Near(1, 0.1f), Near(0, 0.1f), Near(1, 0.2f), Near(0, 0.2f)];

        FaceClusters.Group(faces, 0.9f, 2).ShouldBe(FaceClusters.Group(faces, 0.9f, 2));
        FaceClusters.Group(faces, 0.9f, 2).ShouldBe([0, 1, 0, 1]);
    }

    [Fact]
    public void match_brute_force_groups_for_varied_embeddings_and_thresholds()
    {
        var random = new Random(1729);
        var faces = Enumerable.Range(0, 120)
            .Select(_ => Embedding.Normalise(Enumerable.Range(0, 12).Select(_ => (random.NextSingle() * 2) - 1).ToArray()))
            .ToArray();

        foreach (var similarity in new[] { 0.15f, 0.45f, 0.8f })
        foreach (var minimumFaces in new[] { 1, 2, 4 })
            FaceClusters.Group(faces, similarity, minimumFaces).ShouldBe(
                BruteForceGroup(faces, similarity, minimumFaces),
                $"Similarity {similarity}; minimum faces {minimumFaces}");
    }

    internal static float[] Near(int axis, float offset)
    {
        var vector = new float[4];
        vector[axis] = 1;
        vector[3] = offset;

        return Embedding.Normalise(vector);
    }

    private static float[] Angle(float degrees) => [MathF.Cos(degrees * MathF.PI / 180), MathF.Sin(degrees * MathF.PI / 180)];

    private static int[] BruteForceGroup(IReadOnlyList<float[]> faces, float similarity, int minimumFaces)
    {
        var neighbours = faces.Select(_ => new List<int>()).ToArray();
        for (var first = 0; first < faces.Count; first++)
        for (var second = first + 1; second < faces.Count; second++)
        {
            if (TensorPrimitives.Dot(faces[first], faces[second]) < similarity) continue;

            neighbours[first].Add(second);
            neighbours[second].Add(first);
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
