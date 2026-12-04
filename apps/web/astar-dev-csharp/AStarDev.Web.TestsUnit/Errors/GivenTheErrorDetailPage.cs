using AStarDev.Web.Errors;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.Web.TestsUnit.Errors;

public class GivenTheErrorDetailPage : Bunit.BunitContext
{
    [Theory]
    [InlineData("CS-UI-0001", "Invalid localisation resource")]
    [InlineData("CS-UI-0010", "Desktop notification helper did not start")]
    public void when_the_code_is_known_then_its_help_is_rendered(string code, string title)
    {
        var cut = Render<ErrorDetail>(parameters => parameters.Add(page => page.Code, code));

        cut.Find("h1").TextContent.ShouldBe(title);
        cut.Find("code").TextContent.ShouldBe(code);
    }

    [Fact]
    public void when_the_code_is_unknown_then_the_page_is_reported_as_not_found()
    {
        var reported = false;
        Services.GetRequiredService<NavigationManager>().OnNotFound += (_, _) => reported = true;

        var cut = Render<ErrorDetail>(parameters => parameters.Add(page => page.Code, "CS-UI-9999"));

        reported.ShouldBeTrue();
        cut.Markup.Trim().ShouldBeEmpty();
    }
}
