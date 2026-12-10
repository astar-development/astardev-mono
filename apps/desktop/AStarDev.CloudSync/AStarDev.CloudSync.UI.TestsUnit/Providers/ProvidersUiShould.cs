using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Providers.Views;

namespace AStarDev.CloudSync.UI.TestsUnit.Providers;

public sealed class ProvidersUiShould
{
    [Fact]
    public void reference_no_provider_implementation_assembly()
    {
        var references = typeof(ProviderDescriptor).Assembly.GetReferencedAssemblies().Select(name => name.Name);

        references.ShouldNotContain(name => name!.Contains("OneDrive", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void keep_provider_specific_names_out_of_the_provider_view_models_and_views()
    {
        var types = typeof(ProviderDescriptor).Assembly.GetTypes().Concat(typeof(ProvidersView).Assembly.GetTypes()).Where(type => type.Namespace is "AStarDev.CloudSync.Presentation.Providers" or "AStarDev.CloudSync.UI.Providers.Views");

        types.ShouldNotContain(type => type.Name.Contains("OneDrive", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void define_a_theme_colour_and_a_shared_icon_for_every_health_state()
    {
        var themes = Path.Combine(AppContext.BaseDirectory, "Themes");
        var dark = File.ReadAllText(Path.Combine(themes, "Dark", "Common.axaml"));
        var icons = File.ReadAllText(Path.Combine(themes, "Shared", "Icons.axaml"));

        foreach (var health in Enum.GetValues<ProviderHealth>())
        {
            var shown = ProviderHealthViewModel.For(health, EnglishTexts.Create());
            dark.ShouldContain($"\"{shown.ColourKey}\"");
            icons.ShouldContain($"\"{shown.IconKey}\"");
        }
    }

    [Theory]
    [InlineData(nameof(ProviderHealth.Healthy), "Healthy", "Trust.Healthy.Brush")]
    [InlineData(nameof(ProviderHealth.Syncing), "Syncing", "Trust.Active.Brush")]
    [InlineData(nameof(ProviderHealth.Warning), "Needs attention", "Trust.Attention.Brush")]
    [InlineData(nameof(ProviderHealth.Error), "Critical", "Trust.Critical.Brush")]
    [InlineData(nameof(ProviderHealth.AuthenticationRequired), "Sign-in required", "Trust.Attention.Brush")]
    [InlineData(nameof(ProviderHealth.Offline), "Offline", "Trust.Critical.Brush")]
    public void word_and_colour_each_health_state_from_the_shared_map(string health, string text, string colour)
    {
        var shown = ProviderHealthViewModel.For(Enum.Parse<ProviderHealth>(health), EnglishTexts.Create());

        (shown.Text, shown.ColourKey).ShouldBe((text, colour));
    }
}
