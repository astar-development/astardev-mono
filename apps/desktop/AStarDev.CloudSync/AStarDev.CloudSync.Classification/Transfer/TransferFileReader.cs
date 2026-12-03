using System.Text;
using System.Text.Json;
using AStarDev.CloudSync.Classification.Engine;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification.Transfer;

/// <summary>A term of a file that passed every check, with its text normalised.</summary>
internal sealed record PlannedTerm(string Text, string Category, TermSource Source, TermStatus Status)
{
    public override string ToString() => "PlannedTerm(redacted)";
}

/// <summary>What a valid file asks for. Every term names one of <paramref name="Categories"/> exactly.</summary>
internal sealed record ImportPlan(IReadOnlyList<string> Categories, IReadOnlyList<PlannedTerm> Terms);

/// <summary>Reads and checks a whole file before anything is written, so an invalid one changes nothing.</summary>
internal static class TransferFileReader
{
    internal const int Version = 1;

    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    internal static Result<ImportPlan, ClassificationError> Read(ReadOnlyMemory<byte> file)
    {
        var json = file.Span.StartsWith(Encoding.UTF8.Preamble) ? file[Encoding.UTF8.Preamble.Length..] : file;

        return Try.Run(() => Option.FromNullable(JsonSerializer.Deserialize<ImportedFile>(json.Span, Options)))
            .Match(
                parsed => parsed.Match(Check, () => Invalid("it is empty")),
                _ => Invalid("it is not a classification export"));
    }

    private static Result<ImportPlan, ClassificationError> Check(ImportedFile file)
    {
        if (file.Version != Version) return Invalid("its version is not supported");
        if (file.Categories.Any(category => string.IsNullOrWhiteSpace(category?.Name))) return Invalid("a category has no name");

        List<string> categories = [.. file.Categories.Select(category => category!.Name.Trim()).Distinct(StringComparer.Ordinal)];
        List<PlannedTerm> terms = [];
        foreach (var term in file.Terms)
        {
            if (term is null || ClassificationText.NormaliseTerm(term.Text) is not Option<string>.Some text) return Invalid("a term has no text");

            var name = term.Category.Trim();
            var category = categories.Find(candidate => candidate == name) ?? categories.Find(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));
            if (category is null) return Invalid("a term names a category the file does not list");
            if (!IsNameOf<TermSource>(term.Source) || !IsNameOf<TermStatus>(term.Status)) return Invalid("a term has an unknown source or status");

            terms.Add(new PlannedTerm(text.Value, category, Enum.Parse<TermSource>(term.Source), Enum.Parse<TermStatus>(term.Status)));
        }

        return new Ok<ImportPlan, ClassificationError>(new ImportPlan(categories, terms));
    }

    // Enum.TryParse alone would also take numbers.
    private static bool IsNameOf<T>(string value) where T : struct, Enum => Enum.GetNames<T>().Contains(value, StringComparer.Ordinal);

    private static Result<ImportPlan, ClassificationError> Invalid(string reason) => new Fail<ImportPlan, ClassificationError>(new InvalidImportFile(reason));
}
