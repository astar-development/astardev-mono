using AStarDev.PhotoAndFileManager.Ai;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class EmbeddingShould
{
    [Fact]
    public void scale_a_vector_to_unit_length()
        => Embedding.Normalise([3f, 4f]).ShouldBe([0.6f, 0.8f], 1e-6f);

    [Fact]
    public void leave_a_zero_vector_alone()
        => Embedding.Normalise([0f, 0f]).ShouldBe([0f, 0f]);

    [Fact]
    public void compare_unit_vectors_by_cosine()
    {
        Embedding.Similarity([1f, 0f], [1f, 0f]).ShouldBe(1f);
        Embedding.Similarity([1f, 0f], [0f, 1f]).ShouldBe(0f);
        Embedding.Similarity(Embedding.Normalise([1f, 1f]), [1f, 0f]).ShouldBe(MathF.Sqrt(0.5f), 1e-6f);
    }

    [Fact]
    public void store_a_vector_in_half_the_bytes_and_read_it_back_closely()
    {
        var vector = Embedding.Normalise([.. Enumerable.Range(1, 512).Select(index => MathF.Sin(index))]);

        var stored = Embedding.ToBytes(vector);

        stored.Length.ShouldBe(1024);
        Embedding.FromBytes(stored).ShouldBe(vector, 1e-3f);
    }
}
