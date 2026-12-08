using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Presentation.Localisation;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Localisation;

public sealed class LocalisationErrorShould
{
    [Fact]
    public void expose_a_code_and_link_for_every_case()
    {
        IErrorInfo[] cases =
        [
            new MalformedResource("Tray", "bad"),
            new DuplicateKey("Tray.ToolTip"),
            new ForeignKey("Tray", "Other.Key")
        ];

        cases.ShouldAllBe(error => error.Code.Value.StartsWith("CS-UI-") && error.HelpLink == ErrorLinks.Root + error.Code.Value);
        cases.Select(error => error.Code.Value).Distinct().Count().ShouldBe(cases.Length);
    }
}
