using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit;

public class UnitTest1(ITestOutputHelper output)
{
    [Fact]
    public void Dunno()
    {
        // Generate 1,000 deterministic paths with a 20% multi-category conflict rate
        var testCases = TestPathGenerator.GenerateTestCases(count: 10_000, seed: 42, conflictRate: 0.25);

        var failures = 0;
        foreach (var test in testCases)
        {
            var detected = CategoryDetector.DetectDeepestCategory(test.FullPath);

            if (detected != test.DeepestCategory)
            {
                output.WriteLine($"MISMATCH: {test.FullPath} | Expected: {test.DeepestCategory}, Got: {detected}");
                failures++;
            }
        }

        output.WriteLine($"Tested {testCases.Count:N0} paths. Failures: {failures}");
        // Output: Tested 10,000 paths. Failures: 0
    }
}
