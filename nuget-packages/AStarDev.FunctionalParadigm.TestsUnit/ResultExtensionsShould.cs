namespace AStarDev.FunctionalParadigm.TestsUnit;

public sealed class ResultExtensionsShould
{
    private static Result<int, string> Succeeded(int value = 42) => new Ok<int>(value);

    private static Result<int, string> Failed() => new Fail<string>("boom");

    private static Task<Result<int, string>> SucceededTask(int value = 42) => Task.FromResult(Succeeded(value));

    private static Task<Result<int, string>> FailedTask() => Task.FromResult(Failed());

    private static Result<int, string> Halve(int number) => number % 2 == 0 ? new Ok<int>(number / 2) : new Fail<string>("odd");

    [Fact]
    public void match_a_success_to_the_success_handler()
        => Succeeded().Match(value => $"ok {value}", error => error).ShouldBe("ok 42");

    [Fact]
    public void match_a_failure_to_the_failure_handler()
        => Failed().Match(value => $"ok {value}", error => error).ShouldBe("boom");

    [Fact]
    public void map_a_success_value()
        => Succeeded().Map(value => value + 1).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(43);

    [Fact]
    public void map_a_failure_to_the_same_failure()
        => Failed().Map(value => value + 1).Value.ShouldBeOfType<Fail<string>>().Error.ShouldBe("boom");

    [Fact]
    public void not_call_the_selector_of_map_for_a_failure()
    {
        var called = false;

        _ = Failed().Map(value =>
        {
            called = true;
            return value;
        });

        called.ShouldBeFalse();
    }

    [Fact]
    public void bind_a_success_to_the_next_step()
        => Succeeded().Bind(Halve).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(21);

    [Fact]
    public void return_the_failure_of_the_next_step_from_bind()
        => Succeeded(3).Bind(Halve).Value.ShouldBeOfType<Fail<string>>().Error.ShouldBe("odd");

    [Fact]
    public void short_circuit_bind_on_a_failure()
        => Failed().Bind(Halve).Value.ShouldBeOfType<Fail<string>>().Error.ShouldBe("boom");

    [Fact]
    public void tap_a_success_and_return_it_unchanged()
    {
        var seen = 0;

        var tapped = Succeeded().Tap(value => seen = value);

        seen.ShouldBe(42);
        tapped.ShouldBe(Succeeded());
    }

    [Fact]
    public void not_tap_a_failure()
    {
        var called = false;

        _ = Failed().Tap(_ => called = true);

        called.ShouldBeFalse();
    }

    [Fact]
    public void tap_the_error_of_a_failure_and_return_it_unchanged()
    {
        var seen = string.Empty;

        var tapped = Failed().TapError(error => seen = error);

        seen.ShouldBe("boom");
        tapped.ShouldBe(Failed());
    }

    [Fact]
    public void not_tap_the_error_of_a_success()
    {
        var called = false;

        _ = Succeeded().TapError(_ => called = true);

        called.ShouldBeFalse();
    }

    [Fact]
    public async Task map_a_success_with_an_asynchronous_selector()
        => (await Succeeded().MapAsync(value => Task.FromResult(value + 1))).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(43);

    [Fact]
    public async Task not_await_the_selector_of_map_async_for_a_failure()
        => (await Failed().MapAsync(_ => Task.FromException<int>(new InvalidOperationException()))).Value.ShouldBeOfType<Fail<string>>().Error.ShouldBe("boom");

    [Fact]
    public async Task bind_a_success_with_an_asynchronous_binder()
        => (await Succeeded().BindAsync(value => Task.FromResult(Halve(value)))).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(21);

    [Fact]
    public async Task not_await_the_binder_of_bind_async_for_a_failure()
        => (await Failed().BindAsync(_ => Task.FromException<Result<int, string>>(new InvalidOperationException()))).Value.ShouldBeOfType<Fail<string>>().Error.ShouldBe("boom");

    [Fact]
    public async Task match_a_success_with_an_asynchronous_handler()
        => (await Succeeded().MatchAsync(value => Task.FromResult($"ok {value}"), error => error)).ShouldBe("ok 42");

    [Fact]
    public async Task match_a_failure_without_awaiting_the_success_handler()
        => (await Failed().MatchAsync(_ => Task.FromException<string>(new InvalidOperationException()), error => error)).ShouldBe("boom");

    [Fact]
    public async Task map_a_task_of_a_success()
        => (await SucceededTask().MapAsync(value => value + 1)).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(43);

    [Fact]
    public async Task map_a_task_of_a_success_with_an_asynchronous_selector()
        => (await SucceededTask().MapAsync(value => Task.FromResult(value + 1))).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(43);

    [Fact]
    public async Task bind_a_task_of_a_success()
        => (await SucceededTask().BindAsync(Halve)).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(21);

    [Fact]
    public async Task bind_a_task_of_a_success_with_an_asynchronous_binder()
        => (await SucceededTask().BindAsync(value => Task.FromResult(Halve(value)))).Value.ShouldBeOfType<Ok<int>>().Value.ShouldBe(21);

    [Fact]
    public async Task short_circuit_bind_async_on_a_task_of_a_failure()
        => (await FailedTask().BindAsync(_ => Task.FromException<Result<int, string>>(new InvalidOperationException()))).Value.ShouldBeOfType<Fail<string>>().Error.ShouldBe("boom");

    [Fact]
    public async Task map_the_error_of_a_task_of_a_failure()
        => (await FailedTask().MapErrorAsync(error => error.Length)).Value.ShouldBeOfType<Fail<int>>().Error.ShouldBe(4);

    [Fact]
    public async Task tap_a_task_of_a_success()
    {
        var seen = 0;

        _ = await SucceededTask().TapAsync(value => seen = value);

        seen.ShouldBe(42);
    }

    [Fact]
    public async Task match_a_task_of_a_failure()
        => (await FailedTask().MatchAsync(value => $"ok {value}", error => error)).ShouldBe("boom");

    [Fact]
    public async Task propagate_cancellation_thrown_by_an_asynchronous_binder()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(Succeeded().BindAsync(async value =>
        {
            await Task.Delay(Timeout.Infinite, source.Token);

            return Halve(value);
        }));
    }
}
