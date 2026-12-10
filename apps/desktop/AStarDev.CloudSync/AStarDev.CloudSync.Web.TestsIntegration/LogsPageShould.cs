namespace AStarDev.CloudSync.Web.TestsIntegration;

[Collection("Website collection")]
public class LogsPageShould(WebsiteFixture websiteFixture)
{
    [Fact]
    public async Task load_with_its_heading_and_title()
        => await PageLoad.ShouldLoadAsync(websiteFixture, "/logs", "Logs", "Logs");
}
