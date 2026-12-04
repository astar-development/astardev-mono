using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>What listing a scope needs, whether by the initial crawl or by delta pages: the provider to ask, whose account to ask as, where to store the answer and whom to tell.</summary>
/// <param name="Provider">Lists the remote items.</param>
/// <param name="Accounts">Supplies the account a job runs for.</param>
/// <param name="Index">Stores the pages with their checkpoint or token.</param>
/// <param name="Scopes">Holds the scopes of a job.</param>
/// <param name="Progress">Hears how far a scope has got.</param>
internal sealed record CrawlContext(ICloudProvider Provider, IJobAccounts Accounts, IItemIndexStore Index, ISyncScopeStore Scopes, ICrawlProgressSink Progress);
