namespace AStarDev.FunctionalParadigm;

/// <summary>
/// Pipeline operators for <see cref="Result{TResult,TError}" /> and <c>Task&lt;Result&lt;TResult, TError&gt;&gt;</c>, so a chain of
/// failable steps reads as one expression instead of a guard and cast per step.
/// </summary>
/// <remarks>
/// Every operator short-circuits on the first <see cref="Fail{TError}" />: later delegates never run and that failure is returned.
/// Delegates are not guarded: an exception they throw, including <see cref="OperationCanceledException" />, propagates.
/// </remarks>
/// <example>
/// <code>
/// Result&lt;DashboardView, IpcError&gt; view = await jobs.ListAsync(cancellationToken)
///     .BindAsync(all =&gt; operations.CountAsync(all, cancellationToken))
///     .MapAsync(counts =&gt; new DashboardView(counts));
/// </code>
/// </example>
public static class ResultExtensions
{
    extension<TResult, TError>(Result<TResult, TError> result)
    {
        /// <summary>Collapses the result to one value: <c>onOk</c> runs for an <see cref="Ok{TResult}" />, <c>onFail</c> for a <see cref="Fail{TError}" />. Exactly one runs.</summary>
        /// <example>
        /// <code>
        /// var message = Parse(text).Match(number =&gt; $"parsed {number}", error =&gt; $"rejected: {error}");
        /// </code>
        /// </example>
        public TOut Match<TOut>(Func<TResult, TOut> onOk, Func<TError, TOut> onFail)
            => result switch
            {
                Ok<TResult> ok => onOk(ok.Value),
                Fail<TError> fail => onFail(fail.Error)
            };

        /// <summary>Transforms the success value and passes a failure through untouched.</summary>
        /// <example>
        /// <code>
        /// Result&lt;int, string&gt; length = Read(path).Map(text =&gt; text.Length);
        /// </code>
        /// </example>
        public Result<TNew, TError> Map<TNew>(Func<TResult, TNew> selector)
            => result switch
            {
                Ok<TResult> ok => new Ok<TNew>(selector(ok.Value)),
                Fail<TError> fail => fail
            };

        /// <summary>Chains a step that can itself fail; it runs only for an <see cref="Ok{TResult}" />. Use <c>Map</c> when the step cannot fail.</summary>
        /// <example>
        /// <code>
        /// Result&lt;int, string&gt; half = Parse("84").Bind(Halve);
        /// </code>
        /// </example>
        public Result<TNew, TError> Bind<TNew>(Func<TResult, Result<TNew, TError>> binder)
            => result switch
            {
                Ok<TResult> ok => binder(ok.Value),
                Fail<TError> fail => fail
            };

        /// <summary>Runs a side effect for a success, such as logging, and returns the result unchanged.</summary>
        public Result<TResult, TError> Tap(Action<TResult> onOk)
        {
            if (result.Value is Ok<TResult> ok) onOk(ok.Value);

            return result;
        }

        /// <summary>Runs a side effect for a failure, such as logging, and returns the result unchanged.</summary>
        public Result<TResult, TError> TapError(Action<TError> onFail)
        {
            if (result.Value is Fail<TError> fail) onFail(fail.Error);

            return result;
        }

        /// <summary><c>Map</c> with an asynchronous selector, awaited only for an <see cref="Ok{TResult}" />.</summary>
        public async Task<Result<TNew, TError>> MapAsync<TNew>(Func<TResult, Task<TNew>> selector)
            => result switch
            {
                Ok<TResult> ok => new Ok<TNew>(await selector(ok.Value).ConfigureAwait(false)),
                Fail<TError> fail => fail
            };

        /// <summary><c>Bind</c> with an asynchronous binder, awaited only for an <see cref="Ok{TResult}" />.</summary>
        /// <example>
        /// <code>
        /// var conflict = await Load(id).BindAsync(found =&gt; store.ResolveAsync(found, cancellationToken));
        /// </code>
        /// </example>
        public async Task<Result<TNew, TError>> BindAsync<TNew>(Func<TResult, Task<Result<TNew, TError>>> binder)
            => result switch
            {
                Ok<TResult> ok => await binder(ok.Value).ConfigureAwait(false),
                Fail<TError> fail => fail
            };

        /// <summary><c>Match</c> where only the success handler is asynchronous; it is awaited only for an <see cref="Ok{TResult}" />.</summary>
        public async Task<TOut> MatchAsync<TOut>(Func<TResult, Task<TOut>> onOk, Func<TError, TOut> onFail)
            => result switch
            {
                Ok<TResult> ok => await onOk(ok.Value).ConfigureAwait(false),
                Fail<TError> fail => onFail(fail.Error)
            };
    }

    extension<TResult, TError>(Task<Result<TResult, TError>> resultTask)
    {
        /// <summary><c>Map</c> on a task, so a pipeline need not await each step. Awaiting the task can throw; only a <see cref="Fail{TError}" /> value short-circuits.</summary>
        public async Task<Result<TNew, TError>> MapAsync<TNew>(Func<TResult, TNew> selector)
            => (await resultTask.ConfigureAwait(false)).Map(selector);

        /// <summary><c>Map</c> on a task with an asynchronous selector, awaited only for an <see cref="Ok{TResult}" />.</summary>
        public async Task<Result<TNew, TError>> MapAsync<TNew>(Func<TResult, Task<TNew>> selector)
            => await (await resultTask.ConfigureAwait(false)).MapAsync(selector).ConfigureAwait(false);

        /// <summary><c>Bind</c> on a task with a synchronous binder.</summary>
        public async Task<Result<TNew, TError>> BindAsync<TNew>(Func<TResult, Result<TNew, TError>> binder)
            => (await resultTask.ConfigureAwait(false)).Bind(binder);

        /// <summary><c>Bind</c> on a task with an asynchronous binder, awaited only for an <see cref="Ok{TResult}" />.</summary>
        public async Task<Result<TNew, TError>> BindAsync<TNew>(Func<TResult, Task<Result<TNew, TError>>> binder)
            => await (await resultTask.ConfigureAwait(false)).BindAsync(binder).ConfigureAwait(false);

        /// <summary><c>MapError</c> on a task: translates the error of a failure and passes a success through.</summary>
        public async Task<Result<TResult, TNewError>> MapErrorAsync<TNewError>(Func<TError, TNewError> map)
            => (await resultTask.ConfigureAwait(false)).MapError(map);

        /// <summary><c>Tap</c> on a task: runs a side effect for a success and returns the result unchanged.</summary>
        public async Task<Result<TResult, TError>> TapAsync(Action<TResult> onOk)
            => (await resultTask.ConfigureAwait(false)).Tap(onOk);

        /// <summary><c>TapError</c> on a task: runs a side effect for a failure and returns the result unchanged.</summary>
        public async Task<Result<TResult, TError>> TapErrorAsync(Action<TError> onFail)
            => (await resultTask.ConfigureAwait(false)).TapError(onFail);

        /// <summary><c>Match</c> on a task. Awaiting the task can throw; only a <see cref="Fail{TError}" /> value reaches <c>onFail</c>.</summary>
        public async Task<TOut> MatchAsync<TOut>(Func<TResult, TOut> onOk, Func<TError, TOut> onFail)
            => (await resultTask.ConfigureAwait(false)).Match(onOk, onFail);
    }

    extension<T>(IEnumerable<T> items)
    {
        /// <summary>Folds the items, in order, into one value through a step that can fail. The first <see cref="Fail{TError}" /> stops the fold: later items are not visited.</summary>
        /// <param name="seed">The value before the first item; returned unchanged when there are no items.</param>
        /// <param name="step">Combines the value so far with the next item into a new value. Return a new value rather than changing the one passed in.</param>
        /// <example>
        /// <code>
        /// Result&lt;int, string&gt; total = lines.Fold(0, (sum, line) =&gt; Parse(line).Map(number =&gt; sum + number));
        /// </code>
        /// </example>
        public Result<TAcc, TError> Fold<TAcc, TError>(TAcc seed, Func<TAcc, T, Result<TAcc, TError>> step)
        {
            Result<TAcc, TError> folded = new Ok<TAcc>(seed);
            foreach (var item in items)
            {
                folded = folded.Bind(value => step(value, item));
                if (folded.Value is Fail<TError>) break;
            }

            return folded;
        }

        /// <summary><c>Fold</c> with an asynchronous step, awaited one item at a time in order. The first <see cref="Fail{TError}" /> stops the fold: later steps never start.</summary>
        /// <param name="seed">The value before the first item; returned unchanged when there are no items.</param>
        /// <param name="step">Combines the value so far with the next item into a new value. Return a new value rather than changing the one passed in.</param>
        /// <example>
        /// <code>
        /// var pages = await jobIds.FoldAsync(ImmutableDictionary&lt;Guid, Page&gt;.Empty, (found, id) =&gt; client.ReadAsync(id, cancellationToken).MapAsync(page =&gt; found.SetItem(id, page)));
        /// </code>
        /// </example>
        public async Task<Result<TAcc, TError>> FoldAsync<TAcc, TError>(TAcc seed, Func<TAcc, T, Task<Result<TAcc, TError>>> step)
        {
            Result<TAcc, TError> folded = new Ok<TAcc>(seed);
            foreach (var item in items)
            {
                folded = await folded.BindAsync(value => step(value, item)).ConfigureAwait(false);
                if (folded.Value is Fail<TError>) break;
            }

            return folded;
        }
    }
}
