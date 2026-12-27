using System.Numerics;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>
/// Finds the 64-bit hashes within a Hamming distance of a given one without comparing every pair, by multi-index hashing.
/// Each hash is filed four times, once under each of its 16-bit quarters. Two hashes at most <c>d</c> bits apart differ in at most <c>d / 4</c> bits in at least one quarter,
/// so only the hashes filed under quarter values that close to the query's are compared: 137 of the 65,536 values per quarter at the default distance of 8.
/// </summary>
internal sealed class HammingIndex
{
    /// <summary>The largest distance searched. Beyond it every quarter is searched almost whole, and unrelated photos start to match.</summary>
    public const int MaxDistance = 16;

    private const int Quarters = 4;
    private const int QuarterBits = 16;
    private const int QuarterValues = 1 << QuarterBits;

    // Masks[r]: every 16-bit value with at most r bits set, for r up to MaxDistance / Quarters.
    private static readonly int[][] Masks = [.. Enumerable.Range(0, (MaxDistance / Quarters) + 1).Select(bits => Enumerable.Range(0, QuarterValues).Where(mask => BitOperations.PopCount((uint)mask) <= bits).ToArray())];

    private readonly long[] hashes;

    // Per quarter, the hash numbers sorted by that quarter's value, the hashes in the same order (so a bucket is read in one sweep), and where each value's run starts.
    private readonly int[][] filed = new int[Quarters][];
    private readonly long[][] filedHashes = new long[Quarters][];
    private readonly int[][] starts = new int[Quarters][];

    /// <summary>Files every hash; a hash is known by its position in <paramref name="hashes"/>.</summary>
    public HammingIndex(IReadOnlyList<long> hashes)
    {
        this.hashes = [.. hashes];
        for (var quarter = 0; quarter < Quarters; quarter++)
        {
            var start = new int[QuarterValues + 1];
            foreach (var hash in this.hashes) start[Quarter(hash, quarter) + 1]++;
            for (var value = 0; value < QuarterValues; value++) start[value + 1] += start[value];

            var next = start[..^1];
            var numbers = new int[this.hashes.Length];
            var sorted = new long[this.hashes.Length];
            for (var number = 0; number < this.hashes.Length; number++)
            {
                var at = next[Quarter(this.hashes[number], quarter)]++;
                (numbers[at], sorted[at]) = (number, this.hashes[number]);
            }

            (filed[quarter], filedHashes[quarter], starts[quarter]) = (numbers, sorted, start);
        }
    }

    /// <summary>Every other hash within <paramref name="distance"/> bits of hash number <paramref name="number"/>, each once.</summary>
    /// <param name="number">The hash's position in the list the index was built from.</param>
    /// <param name="distance">The most bits that may differ, 0 to <see cref="MaxDistance"/>.</param>
    /// <returns>The other hash's number and how many bits differ.</returns>
    public IEnumerable<(int Index, int Distance)> Near(int number, int distance)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(distance);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(distance, MaxDistance);

        return Search(number, distance);
    }

    private static int Quarter(long hash, int quarter) => (int)(((ulong)hash >> (quarter * QuarterBits)) & (QuarterValues - 1));

    // Most hashes have no near neighbour, so the list is made only for the first one found.
    private IReadOnlyList<(int Index, int Distance)> Search(int number, int distance)
    {
        List<(int Index, int Distance)>? found = null;
        var hash = hashes[number];
        var radius = distance / Quarters;
        for (var quarter = 0; quarter < Quarters; quarter++)
        {
            var (numbers, sorted, start) = (filed[quarter], filedHashes[quarter], starts[quarter]);
            var value = Quarter(hash, quarter);
            foreach (var mask in Masks[radius])
            {
                var near = value ^ mask;
                for (var at = start[near]; at < start[near + 1]; at++)
                {
                    var apart = PerceptualHash.Distance(hash, sorted[at]);
                    if (apart > distance || numbers[at] == number || FoundInEarlierQuarter(hash ^ sorted[at], quarter, radius)) continue;

                    (found ??= []).Add((numbers[at], apart));
                }
            }
        }

        return found ?? [];
    }

    // A pair close enough in an earlier quarter was already returned from that quarter.
    private static bool FoundInEarlierQuarter(long difference, int quarter, int radius)
    {
        for (var earlier = 0; earlier < quarter; earlier++)
        {
            if (BitOperations.PopCount((uint)Quarter(difference, earlier)) <= radius) return true;
        }

        return false;
    }
}
