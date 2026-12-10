using AStarDev.CloudSync.Errors;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Providers;

/// <summary>A failed provider request.</summary>
/// <param name="Message">What went wrong, worded for the user.</param>
/// <param name="TraceId">The daemon trace that handled the failed request, when the daemon sent one.</param>
/// <param name="Code">The code of the failure; <c>default</c> when it has none, which hides the code and the help link.</param>
internal sealed record ProviderFailure(string Message, Option<string> TraceId, ErrorCode Code);
