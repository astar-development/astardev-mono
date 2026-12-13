namespace AStarDev.WallhavenScraper.Localisation;

/// <summary>Keys of the scrape controls' texts, from <c>Localisation/Strings/&lt;language&gt;/Scrape.json</c>.</summary>
public static class ScrapeText
{
    /// <summary>Localisation key for <c>Scrape.Run</c>.</summary>
    public static readonly LocalisationKey Run = LocalisationKey.From("Scrape.Run");
    /// <summary>Localisation key for <c>Scrape.Cancel</c>.</summary>
    public static readonly LocalisationKey Cancel = LocalisationKey.From("Scrape.Cancel");
    /// <summary>Localisation key for <c>Scrape.Running</c>.</summary>
    public static readonly LocalisationKey Running = LocalisationKey.From("Scrape.Running");
    /// <summary>Localisation key for <c>Scrape.Progress</c>.</summary>
    public static readonly LocalisationKey Progress = LocalisationKey.From("Scrape.Progress");
    /// <summary>Localisation key for <c>Scrape.FinishedNoErrors</c>.</summary>
    public static readonly LocalisationKey FinishedNoErrors = LocalisationKey.From("Scrape.FinishedNoErrors");

    /// <summary>Localisation key for <c>Scrape.Finished</c>.</summary>
    public static readonly LocalisationKey Finished = LocalisationKey.From("Scrape.Finished");
    /// <summary>Localisation key for <c>Scrape.Cancelled</c>.</summary>
    public static readonly LocalisationKey Cancelled = LocalisationKey.From("Scrape.Cancelled");
    /// <summary>Localisation key for <c>Scrape.StartFailed</c>.</summary>
    public static readonly LocalisationKey StartFailed = LocalisationKey.From("Scrape.StartFailed");
    /// <summary>Localisation key for <c>Scrape.ShowThumbnail</c>.</summary>
    public static readonly LocalisationKey ShowThumbnail = LocalisationKey.From("Scrape.ShowThumbnail");
    /// <summary>Localisation key for <c>Scrape.RateLimitQueued</c>.</summary>
    public static readonly LocalisationKey RateLimitQueued = LocalisationKey.From("Scrape.RateLimitQueued");
    /// <summary>Localisation key for <c>Scrape.RateLimitRetry</c>.</summary>
    public static readonly LocalisationKey RateLimitRetry = LocalisationKey.From("Scrape.RateLimitRetry");
}
