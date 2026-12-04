using AStarDev.Web.Errors;
using Bunit;

namespace AStarDev.Web.TestsUnit.Errors;

public class GivenTheErrorListPage : Bunit.BunitContext
{
    [Fact]
    public void when_rendered_then_every_catalog_entry_links_to_its_help_page_with_code_and_title()
    {
        var cut = Render<ErrorList>();

        var links = cut.FindAll("a.error-list-link").Select(link => (Href: link.GetAttribute("href"), Text: link.TextContent)).ToList();
        links.Select(link => link.Href).ShouldBe(ErrorCatalog.All.Select(entry => $"/errors/{entry.Code}"), ignoreOrder: true);
        ErrorCatalog.All.ShouldAllBe(entry => links.Any(link => link.Text.Contains(entry.Code) && link.Text.Contains(entry.Title)));
    }

    [Fact]
    public void when_rendered_then_each_module_has_a_readable_heading_over_its_codes_in_order()
    {
        var cut = Render<ErrorList>();

        var sections = cut.FindAll("section.error-list-category");
        sections.Count.ShouldBe(ErrorCatalog.All.Select(entry => entry.Module).Distinct().Count());

        foreach (var section in sections)
        {
            var codes = section.QuerySelectorAll("a.error-list-link code").Select(code => code.TextContent).ToList();
            var module = codes[0].Split('-')[1];

            codes.ShouldAllBe(code => code.Split('-')[1] == module);
            codes.ShouldBe(codes.Order(StringComparer.Ordinal));
            section.QuerySelector("h2")!.TextContent.ShouldBe(ErrorCatalog.HeadingFor(module));
            ErrorCatalog.HeadingFor(module).ShouldNotBe(module);
        }
    }
}
