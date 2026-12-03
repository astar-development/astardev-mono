namespace AStarDev.CloudSync.IPC;

/// <summary>The startup step the daemon is on, so the UI can tell the user what is happening before the daemon is ready. After <see cref="Ready"/>, the steps are listed in the order they run.</summary>
public enum StartupStep
{
    /// <summary>Startup has finished; the daemon serves every request.</summary>
    Ready,

    /// <summary>The single-instance check passed and the services are starting.</summary>
    StartingServices,

    /// <summary>The database file is checked for corruption and pending migrations are applied.</summary>
    PreparingDatabase,

    /// <summary>The built-in classification terms are loaded into the database.</summary>
    LoadingClassification,

    /// <summary>The stored accounts are read.</summary>
    LoadingAccounts,

    /// <summary>One stored account signs in again from its stored token; the detail names the account.</summary>
    SigningIn,

    /// <summary>Operations left running by a daemon that stopped are put back in the queue.</summary>
    RecoveringOperations,

    /// <summary>The open conflicts are counted.</summary>
    CountingConflicts,

    /// <summary>One enabled sync job resumes its crawl and starts watching its local folder; the detail names the job.</summary>
    ResumingSync,

    /// <summary>The handlers for every other request are being registered.</summary>
    AcceptingConnections
}
