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

    internal static float[] Near(int axis, float offset)
    {
        var vector = new float[4];
        vector[axis] = 1;
        vector[3] = offset;

        return Embedding.Normalise(vector);
    }

    private static float[] Angle(float degrees) => [MathF.Cos(degrees * MathF.PI / 180), MathF.Sin(degrees * MathF.PI / 180)];
}
