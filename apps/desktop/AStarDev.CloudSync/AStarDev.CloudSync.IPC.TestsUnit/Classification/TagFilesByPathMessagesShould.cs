using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.IPC.TestsUnit.Classification;

public sealed class TagFilesByPathMessagesShould
{
    [Fact]
    public void RoundTrip()
    {
        var tagging = Guid.NewGuid();

        var command = Wire(new TagFilesByPath(tagging, [new PathTags("/home/ada/Pictures/beach.jpg", [new PathTag("Jane Doe", "People")])]));
        var query = Wire(new GetFileTagging(tagging));
        var view = Wire(new FileTaggingView([new PathTaggingView("/home/ada/Pictures/beach.jpg", PathTaggingOutcome.NotYetKnown)]));

        command.TaggingId.ShouldBe(tagging);
        var file = command.Files.ShouldHaveSingleItem();
        file.Path.ShouldBe("/home/ada/Pictures/beach.jpg");
        var tag = file.Tags.ShouldHaveSingleItem();
        (tag.Text, tag.Category).ShouldBe(("Jane Doe", "People"));
        file.ToString().ShouldNotContain("beach");
        query.TaggingId.ShouldBe(tagging);
        var path = view.Files.ShouldHaveSingleItem();
        (path.Path, path.Outcome).ShouldBe(("/home/ada/Pictures/beach.jpg", PathTaggingOutcome.NotYetKnown));
        path.ToString().ShouldNotContain("beach");
    }

    [Fact]
    public void RoundTripAnUntagging()
    {
        var tagging = Guid.NewGuid();

        var command = Wire(new UntagFilesByPath(tagging, [new PathTags("/home/ada/Pictures/beach.jpg", [new PathTag("Spain", "Place")])]));
        var view = Wire(new FileTaggingView([new PathTaggingView("/home/ada/Pictures/beach.jpg", PathTaggingOutcome.Untagged)]));

        command.TaggingId.ShouldBe(tagging);
        var tag = command.Files.ShouldHaveSingleItem().Tags.ShouldHaveSingleItem();
        (tag.Text, tag.Category).ShouldBe(("Spain", "Place"));
        view.Files.ShouldHaveSingleItem().Outcome.ShouldBe(PathTaggingOutcome.Untagged);
    }

    private static T Wire<T>(T message) => IpcJson.FromElement<T>(IpcJson.ToElement(message).ShouldSucceed()).ShouldSucceed();
}
