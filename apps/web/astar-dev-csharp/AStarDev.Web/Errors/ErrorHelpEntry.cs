namespace AStarDev.Web.Errors;

/// <summary>The website help for one CloudSync error code.</summary>
/// <param name="Code">The code the application shows, written <c>CS-&lt;MODULE&gt;-&lt;NNNN&gt;</c>.</param>
/// <param name="Title">The heading of the help page.</param>
/// <param name="Description">The condition that causes the error.</param>
/// <param name="Guidance">What the reader can try.</param>
public sealed record ErrorHelpEntry(string Code, string Title, string Description, string Guidance)
{
    /// <summary>The module segment of <see cref="Code"/>, which is the category the error is listed under.</summary>
    public string Module => Code.Split('-')[1];
}
