using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Observability;

public sealed class TelemetrySamplerShould
{
    private static TelemetrySampler Create(int storeEvery) => new(Options.Create(new TelemetrySamplingOptions { StoreEvery = storeEvery }));

    [Fact]
    public void store_the_first_and_then_every_nth_entry_of_a_kind()
    {
        var sampler = Create(3);

        var stored = Enumerable.Range(0, 7).Select(_ => sampler.ShouldStore("cloudsync.reconcile", 0)).ToList();

        stored.ShouldBe([true, false, false, true, false, false, true]);
    }

    [Fact]
    public void count_each_source_and_event_id_on_its_own()
    {
        var sampler = Create(10);
        sampler.ShouldStore("busy", 1);

        var stored = new[] { sampler.ShouldStore("busy", 1), sampler.ShouldStore("busy", 2), sampler.ShouldStore("rare", 1) };

        stored.ShouldBe([false, true, true]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(-5)]
    public void store_everything_when_store_every_is_one_or_less(int storeEvery)
    {
        var sampler = Create(storeEvery);

        var stored = Enumerable.Range(0, 5).Select(_ => sampler.ShouldStore("work", 0));

        stored.ShouldAllBe(store => store);
    }
}
