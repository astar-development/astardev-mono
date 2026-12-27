using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.People;

namespace AStarDev.PhotoAndFileManager.TestsUnit.People;

public sealed class FaceClustersShould
{
    [Fact]
    public void group_close_faces_and_leave_a_lone_face_out()
    {
        float[][] faces = [Near(0, 0.1f), Near(1, 0.1f), Near(0, 0.2f), Near(1, 0.2f), Near(2, 0)];

        FaceClusters.Group(faces, 0.9f, 2).ShouldBe([0, 1, 0, 1, -1]);
    }

    [Fact]
    public void keep_two_people_apart_when_a_chain_of_in_between_faces_joins_them()
    {
        float[][] anna = [.. Enumerable.Range(0, 6).Select(step => Angle(step * 0.5f))];
        float[][] chain = [.. Enumerable.Range(1, 17).Select(step => Angle(step * 5f))];
        float[][] ben = [.. Enumerable.Range(0, 6).Select(step => Angle(90 - (step * 0.5f)))];

        var groups = FaceClusters.Group([.. anna, .. chain, .. ben], MathF.Cos(6 * MathF.PI / 180), 2);

        var annaGroup = groups[..anna.Length].Distinct().ShouldHaveSingleItem();
        var benGroup = groups[^ben.Length..].Distinct().ShouldHaveSingleItem();
        annaGroup.ShouldBeGreaterThanOrEqualTo(0);
        benGroup.ShouldBeGreaterThanOrEqualTo(0);
        benGroup.ShouldNotBe(annaGroup);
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
