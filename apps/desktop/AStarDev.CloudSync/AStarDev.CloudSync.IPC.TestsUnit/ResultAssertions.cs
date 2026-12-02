using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.IPC.TestsUnit;

internal static class ResultAssertions
{
    public static T ShouldSucceed<T>(this Result<T, IpcError> result)
        => result.ShouldBeOfType<Ok<T, IpcError>>().Value;

    public static IpcError ShouldFail<T>(this Result<T, IpcError> result)
        => result.ShouldBeOfType<Fail<T, IpcError>>().Error;

    public static async Task ShouldBeCancelledAsync(Func<Task> operation)
    {
        var exception = await Record.ExceptionAsync(operation);

        exception.ShouldBeAssignableTo<OperationCanceledException>();
    }
}
