namespace AStarDev.CloudSync.SyncEngine.TestsUnit;

public sealed class SyncPlannerOptionsShould
{
    [Fact]
    public void plan_500_items_a_page_by_default() => SyncPlannerOptions.Default.PageSize.ShouldBe(500);
}
