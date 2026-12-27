using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class HammingIndexShould
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(13)]
    [InlineData(HammingIndex.MaxDistance)]
    public void find_the_same_pairs_as_comparing_every_pair(int distance)
    {
        var hashes = Hashes(3000, 638);

        var index = new HammingIndex(hashes);
        var found = Enumerable.Range(0, hashes.Count).SelectMany(first => index.Near(first, distance).Select(near => (first, near.Index, near.Distance))).ToList();

        var expected = (from first in Enumerable.Range(0, hashes.Count)
                        from second in Enumerable.Range(0, hashes.Count)
                        let apart = PerceptualHash.Distance(hashes[first], hashes[second])
                        where first != second && apart <= distance
                        select (first, second, apart)).ToList();
        found.ShouldBe(expected, ignoreOrder: true);
        found.Count.ShouldBeGreaterThan(distance == 0 ? 0 : 100);
    }

    [Fact]
    public void refuse_a_distance_beyond_the_largest_it_searches()
        => Should.Throw<ArgumentOutOfRangeException>(() => new HammingIndex([1L, 2L]).Near(0, HammingIndex.MaxDistance + 1).ToList());

    // Random hashes, every 10th a near copy of the one before (0 to 16 bits flipped) and every 300th an exact copy.
    private static List<long> Hashes(int count, int seed)
    {
        var random = new Random(seed);
        var hashes = new List<long>();
        for (var number = 0; number < count; number++)
        {
            if (number % 300 == 299) hashes.Add(hashes[^1]);
            else if (number % 10 == 9) hashes.Add(Flip(hashes[^1], random.Next(0, 17), random));
            else hashes.Add(random.NextInt64(long.MinValue, long.MaxValue));
        }

        return hashes;
    }

    private static long Flip(long hash, int bits, Random random)
    {
        foreach (var bit in Enumerable.Range(0, 64).OrderBy(_ => random.Next()).Take(bits)) hash ^= 1L << bit;

        return hash;
    }
}
