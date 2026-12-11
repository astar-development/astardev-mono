namespace AStarDev.CloudSync.Web.TestsIntegration;

[Collection("Website collection")]
public class SearchPageShould(WebsiteFixture websiteFixture)
{
    [Fact]
    public async Task load_with_its_heading_and_title()
        => await PageLoad.ShouldLoadAsync(websiteFixture, "/search", "Search", "Search");
}
