using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public record GeneratedPathTestCase(
    string FullPath,
    bool ShouldBeIgnored,
    string? PrimaryCategory,      // First category injected (top-down)
    string? DeepestCategory,      // Closest category to the file (bottom-up)
    IReadOnlyList<string> AllInjectedCategories,
    bool InDirectory,
    bool InFileName
);

public class TestPathGenerator
{
    private static readonly string[] Categories =
    {
        "Finance", "HR", "Legal", "Marketing", "Sales",
        "Engineering", "Operations", "Support", "Security", "Compliance",
        "Logistics", "Procurement", "Research", "Design", "Product",
        "Executive", "Training", "Facilities", "Audit", "Strategy"
    };

    private static readonly string[] FillerWords =
    {
        "Data", "Archive", "2025", "2026", "Internal", "General",
        "Project", "Misc", "Temp", "Review", "Q1", "Q2", "Q3", "Q4",
        "Backup", "Shared", "Docs", "Reports", "Logs", "Assets"
    };

    private static readonly string[] Extensions = { ".pdf", ".docx", ".xlsx", ".txt", ".csv" };

    /// <summary>
    /// Deterministically generates file paths along with ground-truth metadata.
    /// </summary>
    /// <param name="count">Number of test cases to generate.</param>
    /// <param name="seed">Fixed seed for deterministic output.</param>
    /// <param name="conflictRate">Probability (0.0 to 1.0) of injecting a second distinct category.</param>
    public static List<GeneratedPathTestCase> GenerateTestCases(
        int count,
        int seed = 42,
        double conflictRate = 0.15)
    {
        var rng = new Random(seed);
        var results = new List<GeneratedPathTestCase>(count);

        for (var i = 0; i < count; i++)
        {
            var primaryCat = Categories[rng.Next(Categories.Length)];

            // Determine if we will inject a second, conflicting category
            var injectConflict = rng.NextDouble() < conflictRate;
            var secondaryCat = primaryCat;
            while (injectConflict && secondaryCat == primaryCat)
            {
                secondaryCat = Categories[rng.Next(Categories.Length)];
            }

            // 1. Build Directory Hierarchy (1 to 5 segments deep)
            var depth = rng.Next(1, 6);
            var segments = new string[depth];
            var segmentCategories = new string?[depth];

            var includeInDir = rng.NextDouble() < 0.75;
            if (includeInDir)
            {
                var primaryDirIdx = rng.Next(depth);
                segmentCategories[primaryDirIdx] = primaryCat;

                // If conflict is active and we have room, place secondary category in a different folder
                if (injectConflict && depth > 1)
                {
                    var secondaryDirIdx = primaryDirIdx;
                    while (secondaryDirIdx == primaryDirIdx)
                    {
                        secondaryDirIdx = rng.Next(depth);
                    }
                    segmentCategories[secondaryDirIdx] = secondaryCat;
                }
            }

            for (var d = 0; d < depth; d++)
            {
                var baseWord = FillerWords[rng.Next(FillerWords.Length)];
                segments[d] = segmentCategories[d] != null
                    ? $"{baseWord}_{segmentCategories[d]}"
                    : $"{baseWord}_{rng.Next(100, 999)}";
            }

            // 2. Build File Name (33% chance to include a category)
            var includeInFile = rng.NextDouble() < 0.33;
            string? fileCategory = null;

            if (includeInFile)
            {
                // If conflict is active, bias the file toward using the secondary category
                fileCategory = injectConflict ? secondaryCat : primaryCat;
            }

            var fileBase = FillerWords[rng.Next(FillerWords.Length)];
            var ext = Extensions[rng.Next(Extensions.Length)];
            var fileName = fileCategory != null
                ? $"{fileBase}_{fileCategory}_{i:D4}{ext}"
                : $"{fileBase}_Document_{i:D4}{ext}";

            // 3. Compile Ground-Truth Order (Top-Down from Root -> Folder -> File)
            var orderedCategories = new List<string>();
            foreach (var cat in segmentCategories)
            {
                if (cat != null) orderedCategories.Add(cat);
            }
            if (fileCategory != null)
            {
                orderedCategories.Add(fileCategory);
            }

            var fullPath = Path.Combine(Path.Combine(segments), fileName);

            results.Add(new GeneratedPathTestCase(
                FullPath: fullPath,
                ShouldBeIgnored: orderedCategories.Count == 0,
                PrimaryCategory: orderedCategories.FirstOrDefault(),
                DeepestCategory: orderedCategories.LastOrDefault(),
                AllInjectedCategories: orderedCategories,
                InDirectory: includeInDir,
                InFileName: includeInFile
            ));
        }

        return results;
    }
}
