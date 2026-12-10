using System.Text;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;
using Microsoft.AspNetCore.Components.Forms;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class ClassificationsPageShould : WebComponentContext
{
    private static readonly Guid Colour = Guid.NewGuid();
    private static readonly Guid Red = Guid.NewGuid();

    private static FakeIpcClient Client() => new([], available: true)
    {
        ClassificationTermsReply = _ => new Ok<ClassificationTermsView, IpcError>(new ClassificationTermsView([new ClassificationCategoryView(Colour, "Colour")], [new ClassificationTermView(Red, "red", Colour, "Seed", false, 1)], 1)),
        TermFilesReply = _ => new Ok<TermFilesView, IpcError>(new TermFilesView(1, [new TermFileView(Guid.NewGuid(), "Photos/red.jpg", "Ada")]))
    };

    [Fact]
    public void show_the_terms_and_the_files_of_the_chosen_term()
    {
        UseClient(Client());

        var page = Render<ClassificationsPage>();

        page.WaitForAssertion(() => page.FindAll(".classification-term").ShouldHaveSingleItem());
        page.Find(".classification-term").TextContent.ShouldContain("Colour  ·  Seed  ·  1 file");
        page.Find(".classification-term").Click();
        page.WaitForAssertion(() => page.Find(".classification-files").TextContent.ShouldContain("Photos/red.jpg"));
    }

    [Fact]
    public void send_a_new_category_from_the_editor()
    {
        var client = Client();
        UseClient(client);
        var page = Render<ClassificationsPage>();

        page.Find(".classification-new-category input").Input("Weather");
        page.Find(".classification-new-category button").Click();

        page.WaitForAssertion(() => client.Sent.ShouldContain(new CreateCategory("Weather")));
    }

    [Fact]
    public void promote_a_suggestion_into_the_chosen_category()
    {
        var client = Client();
        client.SuggestionsReply = _ => new Ok<ClassificationSuggestionsView, IpcError>(new ClassificationSuggestionsView([new ClassificationSuggestionView("zorblax", 4, false)], 1));
        UseClient(client);
        var page = Render<ClassificationsPage>();
        page.WaitForAssertion(() => page.FindAll(".classification-term").ShouldHaveSingleItem());

        page.Find(".classification-tab-suggestions").Click();
        page.WaitForAssertion(() => page.FindAll(".classification-suggestion").ShouldHaveSingleItem());
        page.Find(".classification-suggestion-category select").Change(Colour.ToString());
        page.Find(".classification-suggestion .classification-promote").Click();

        page.WaitForAssertion(() => client.Sent.ShouldContain(new PromoteSuggestion("zorblax", Colour)));
    }

    [Fact]
    public void start_a_reclassify_and_show_its_progress()
    {
        var client = Client();
        UseClient(client);
        var page = Render<ClassificationsPage>();
        page.WaitForAssertion(() => page.Find(".classification-reclassify").TextContent.ShouldContain("Last run: none yet"));

        page.Find(".classification-reclassify button").Click();

        page.WaitForAssertion(() => client.Sent.ShouldContain(new StartReclassify()));
        page.WaitForAssertion(() => page.Find(".classification-reclassify button").HasAttribute("disabled").ShouldBeTrue());
    }

    [Fact]
    public void download_the_export()
    {
        UseClient(Client());
        var page = Render<ClassificationsPage>();

        page.Find(".classification-export").Click();

        page.WaitForAssertion(() => JSInterop.VerifyInvoke("cloudSync.download").Arguments[0].ShouldBe("classifications.json"));
    }

    [Fact]
    public void import_the_uploaded_file()
    {
        var client = Client();
        client.ImportSummaryReply = new Ok<ClassificationImportSummaryView, IpcError>(new ClassificationImportSummaryView(1, 2));
        UseClient(client);
        var page = Render<ClassificationsPage>();

        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("{\"terms\":[]}", "classifications.json"));

        page.WaitForAssertion(() => page.Find(".classification-transfer").TextContent.ShouldContain("Import finished. Categories added: 1. Terms added or updated: 2."));
        Encoding.UTF8.GetString(client.Sent.OfType<ImportClassification>().ShouldHaveSingleItem().Content).ShouldBe("{\"terms\":[]}");
    }
}
