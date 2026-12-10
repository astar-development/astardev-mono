namespace AStarDev.CloudSync.Web.TestsIntegration;

[Collection("Website collection")]
public class QueuePageShould(WebsiteFixture websiteFixture)
{
    [Fact]
    public async Task load_with_its_heading_and_title()
        => await PageLoad.ShouldLoadAsync(websiteFixture, "/queue", "Queue", "Queue");
}
