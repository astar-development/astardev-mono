using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Localisation;

public sealed class LocalisationServiceShould
{
    private static readonly DateTimeOffset Moment = new(2026, 11, 21, 0, 0, 0, TimeSpan.Zero);

    private static LocalisationService Create(string language, string culture = "en-GB")
    {
        var catalogues = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["en-GB"] = new Dictionary<string, string>
            {
                ["Common.Hello"] = "Hello",
                ["Common.OnlyDefault"] = "Default only",
                ["Common.Items"] = "{count} items synced on {date}",
                ["Common.Twice"] = "{name} and {name}"
            },
            ["it-IT"] = new Dictionary<string, string> { ["Common.Hello"] = "Ciao" }
        };

        return new LocalisationService(new CultureService(culture, new UtcZoneTime()), catalogues, language);
    }

    [Fact]
    public void list_every_language_with_texts() => Create("en-GB").Languages.ShouldBe(["en-GB", "it-IT"]);
    [Fact]
    public void switch_the_texts_to_the_chosen_language()
    {
        var service = Create("en-GB");

        service.Use("it-IT");

        service.Language.ShouldBe("it-IT");
        service.Get(LocalisationKey.From("Common.Hello")).ShouldBe("Ciao");
    }

    [Fact]
    public void switch_the_culture_with_the_language()
    {
        var culture = new CultureService("en-GB");
        var service = new LocalisationService(culture, new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-GB"] = new Dictionary<string, string>(), ["es-ES"] = new Dictionary<string, string>() }, "en-GB");

        service.Use("es-ES");

        culture.FormatNumber(1234567).ShouldBe("1.234.567");
    }

    [Fact]
    public void announce_a_change_of_language()
    {
        var service = Create("en-GB");
        var changed = new List<string?>();
        service.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        service.Use("it-IT");

        changed.ShouldBe([nameof(LocalisationService.Language)]);
    }

    [Fact]
    public void announce_nothing_when_the_language_stays_the_same()
    {
        var service = Create("it-IT");
        var changed = new List<string?>();
        service.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        service.Use("it-IT");

        changed.ShouldBeEmpty();
    }

    [Fact]
    public void switch_to_the_default_language_for_a_language_without_texts()
    {
        var service = Create("it-IT");

        service.Use("fr-FR");

        service.Language.ShouldBe("en-GB");
    }

    [Fact]
    public void return_the_text_of_the_active_language() => Create("it-IT").Get(LocalisationKey.From("Common.Hello")).ShouldBe("Ciao");

    [Fact]
    public void fall_back_to_the_default_language_for_a_missing_key() => Create("it-IT").Get(LocalisationKey.From("Common.OnlyDefault")).ShouldBe("Default only");

    [Fact]
    public void return_the_marked_key_when_no_language_has_it() => Create("en-GB").Get(LocalisationKey.From("Common.Nope")).ShouldBe("!Common.Nope!");

    [Fact]
    public void fill_template_parameters()
    {
        var text = Create("en-GB").Format(LocalisationKey.From("Common.Items"), ("count", 1234), ("date", Moment));

        text.ShouldBe("1,234 items synced on 21/11/2026");
    }

    [Fact]
    public void format_parameters_for_the_culture_not_the_language()
    {
        var text = Create("en-GB", "en-US").Format(LocalisationKey.From("Common.Items"), ("count", 5), ("date", Moment));

        text.ShouldBe("5 items synced on 11/21/2026");
    }

    [Fact]
    public void fill_a_repeated_parameter_everywhere_and_leave_unknown_ones()
    {
        var service = Create("en-GB");

        service.Format(LocalisationKey.From("Common.Twice"), ("name", "A")).ShouldBe("A and A");
        service.Format(LocalisationKey.From("Common.Items"), ("count", 1)).ShouldBe("1 items synced on {date}");
    }
}
