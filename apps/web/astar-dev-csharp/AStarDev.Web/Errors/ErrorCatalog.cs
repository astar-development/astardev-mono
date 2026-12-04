namespace AStarDev.Web.Errors;

/// <summary>The help for every CloudSync error code, shared by the error list and the individual help pages.</summary>
public static class ErrorCatalog
{
    private static readonly Dictionary<string, string> headings = new()
    {
        ["CLASSIFY"] = "File classification",
        ["DAEMON"] = "Background service",
        ["DB"] = "Database",
        ["IPC"] = "Communication between the app and the background service",
        ["ONEDRIVE"] = "OneDrive",
        ["PORTS"] = "Cloud provider and stored data",
        ["SYNC"] = "Synchronisation",
        ["UI"] = "Desktop app",
    };

    /// <summary>Every entry, ordered by code.</summary>
    public static IReadOnlyList<ErrorHelpEntry> All { get; } =
    [
        new("CS-CLASSIFY-0001", "Built-in classification data is invalid",
            "The classification data shipped with CloudSync is missing or does not make sense, for example a term names a category that the data does not define.",
            "Retrying will not help because the fault is in the application build. Install a newer or repaired build of CloudSync, and include this code when reporting the issue."),

        new("CS-DAEMON-0001", "Background service did not start",
            "A stage of the CloudSync background service's startup failed, for example because another instance already holds it, the database could not be prepared, or stored data could not be read.",
            "Check the application log for the name of the failed stage and its cause, resolve that cause, and start CloudSync again."),

        new("CS-DAEMON-0002", "Could not move a file to the trash",
            "CloudSync tried to move a duplicate copy to the desktop trash with gio trash, but the move failed, for example because the drive has no trash folder or the file cannot be moved. The file was left where it was; CloudSync never deletes it permanently instead.",
            "Check that the gio tool is installed and that the drive holding the file supports a trash folder, then try again. You can also move or delete the file yourself."),

        new("CS-DB-0001", "Database is unavailable",
            "CloudSync could not reach or prepare its database, for example because its folder is missing or cannot be written to, or the file is locked. The same code is logged when the database fails its integrity check and CloudSync enters recovery mode, leaving the file untouched.",
            "Check the application log for the reason. Make sure the database folder exists and is writable and that no other program is locking the file, then restart CloudSync. If the integrity check failed, keep a copy of the database file and include this code when reporting the issue."),

        new("CS-DB-0002", "Database upgrade failed",
            "The database passed its integrity check but applying a migration failed, so CloudSync cannot rely on its structure and does not start.",
            "Check the application log for the reason the migration failed, resolve it, and restart CloudSync. If it keeps failing, include this code when reporting the issue."),

        new("CS-IPC-0001", "Could not connect to the background service",
            "A connection between the CloudSync app and its background service could not be opened.",
            "Check that the CloudSync background service is running, then try again. The application log includes the reason the connection failed."),

        new("CS-IPC-0002", "Not connected to the background service",
            "CloudSync tried to send a request before a connection to the background service had been made.",
            "Wait for the app to connect, or restart CloudSync, then try again. If it keeps happening, include this code when reporting the issue."),

        new("CS-IPC-0003", "Connection to the background service was lost",
            "An open connection between the app and the background service ended or broke, for example because the other side went away.",
            "Check that the background service is still running, restart CloudSync if necessary, and check the application log for the reason."),

        new("CS-IPC-0004", "Message is too large",
            "A message between the app and the background service is bigger than the allowed maximum, so it was not sent or not read.",
            "Include this code, the sizes given in the error message, and what you were doing at the time when reporting the issue."),

        new("CS-IPC-0005", "Message could not be understood",
            "Data sent between the app and the background service is not a valid message.",
            "Make sure the app and the background service are from the same CloudSync version, then restart both. If it keeps happening, include this code when reporting the issue."),

        new("CS-IPC-0006", "Background service could not complete the request",
            "The background service answered a request with a failure: handling it failed, or the service has no handler for it.",
            "Read the message shown with the error, which describes the failure, and check the application log. Resolve the reported cause and try again."),

        new("CS-IPC-0007", "Background service cannot accept connections",
            "The background service could not start, or could not keep, listening for connections from the app.",
            "Check the application log for the reason, make sure only one copy of the background service is running, and restart CloudSync."),

        new("CS-ONEDRIVE-0001", "OneDrive account is not signed in",
            "The account is not in the stored OneDrive sign-in, so CloudSync cannot sign it in without your help.",
            "Sign in to the OneDrive account again."),

        new("CS-ONEDRIVE-0002", "Keyring tool did not start",
            "CloudSync could not start the secret-tool program, which it uses to keep the OneDrive sign-in in the system keyring.",
            "Install libsecret's secret-tool and make sure a keyring such as gnome-keyring or KWallet is running, then try again."),

        new("CS-PORTS-0001", "Cloud provider asked CloudSync to slow down",
            "The cloud provider limited the rate of requests and said how long to wait before trying again.",
            "Wait a while before retrying. If it happens repeatedly, include this code when reporting the issue."),

        new("CS-PORTS-0002", "Temporary problem",
            "A temporary problem stopped the request, such as a network drop, a time-out, a server error or CloudSync's own stored state being briefly unreadable. It is safe to retry.",
            "Check your network connection and try again after a short wait. If it persists, check the application log for the reason."),

        new("CS-PORTS-0003", "Sign-in was refused",
            "CloudSync could not authenticate with the cloud provider, or could not read or store the sign-in. Retrying the same request will not help.",
            "Sign in to the account again. If the message mentions the keyring or configuration, fix that first, and check the application log for the reason."),

        new("CS-PORTS-0004", "Request cannot be completed",
            "The request was rejected for a reason that will not go away by itself, such as a missing item or a forbidden operation.",
            "Read the reason shown with the error, correct the cause, such as a missing file or folder, and then try the action again."),

        new("CS-PORTS-0005", "Change tracking position has expired",
            "The cloud provider no longer accepts the saved position used to ask for changes, for example because it expired. The folder has to be listed again from the start.",
            "Let CloudSync list the folder again. If the error keeps returning, include this code when reporting the issue."),

        new("CS-PORTS-0006", "Account was not found",
            "CloudSync has no stored account with the requested identity.",
            "Check that the account is still set up in CloudSync, and add it again if it is missing. Retrying without adding it will not help."),

        new("CS-PORTS-0007", "Account already exists",
            "The account being added is already stored, so nothing was written.",
            "Use the existing account instead of adding it again."),

        new("CS-PORTS-0008", "Stored data could not be accessed",
            "CloudSync could not complete a request against its stored data, for example because the database is locked, unreadable or in recovery mode.",
            "Check the application log for the reason, make sure no other program is using the database, and restart CloudSync before trying again."),

        new("CS-PORTS-0009", "Sync job was not found",
            "CloudSync has no stored sync job with the requested identity.",
            "Refresh the view and check that the sync job still exists. Add it again if it is missing."),

        new("CS-PORTS-0010", "Account already has a sync job",
            "Each account has one sync job and this account already has one, so nothing was written.",
            "Change the account's existing sync job instead of adding another."),

        new("CS-PORTS-0011", "Folder is already selected",
            "The sync job already includes this folder, so nothing was written.",
            "No further action is needed to include the folder. Refresh the folder selection if it does not show as selected."),

        new("CS-PORTS-0012", "Folder is not part of the sync job",
            "The sync job does not include the folder that the request refers to.",
            "Refresh the folder selection and check which folders are included, then try again."),

        new("CS-PORTS-0013", "Operation is not running",
            "No running operation matches the request: it is missing, was never started, or has already finished. Nothing was changed.",
            "Refresh the view to see the current state of the operation."),

        new("CS-PORTS-0014", "Operation is not in the failed list",
            "No given-up (dead-lettered) operation matches the request: it is missing or has another status, for example because it was already queued again or dropped. Nothing was changed.",
            "Refresh the list of failed operations and act on the entries that are still there."),

        new("CS-PORTS-0015", "Conflict was not found",
            "No stored conflict matches the request: it was never stored, or was removed with its sync job. Nothing was changed.",
            "Refresh the list of conflicts. Retrying the same request will not help."),

        new("CS-PORTS-0016", "Unknown setting",
            "The name of the setting being saved is not one that CloudSync knows, so nothing was written.",
            "Make sure the app and the background service are from the same CloudSync version. If they are, include this code when reporting the issue."),

        new("CS-PORTS-0017", "Setting value is not valid",
            "The value does not fit the setting, for example text where a number of days is expected. Nothing was written.",
            "Enter a value of the kind the setting expects and save it again."),

        new("CS-PORTS-0018", "Category was not found",
            "No classification category matches the request.",
            "Refresh the categories, add the category if it is missing, and try again."),

        new("CS-PORTS-0019", "Category already exists",
            "A category with the same identity or the same name, ignoring upper and lower case, is already stored. Nothing was written.",
            "Use the existing category or choose a different name."),

        new("CS-PORTS-0020", "Category is not empty",
            "The category still holds terms, so it cannot be removed. Nothing was changed.",
            "Move or remove the category's terms, then remove the category."),

        new("CS-PORTS-0021", "Term was not found",
            "No classification term matches the request.",
            "Refresh the terms, add the term if it is missing, and try again."),

        new("CS-PORTS-0022", "Term already exists",
            "The category already holds a term with the same text, or the term's identity is already taken. Nothing was written.",
            "Use the existing term or enter different text."),

        new("CS-PORTS-0023", "File or folder was not found",
            "No synchronised item matches the request, so it cannot be linked to a term. Nothing was written.",
            "Refresh the view and check that the item is still synchronised, then try again."),

        new("CS-PORTS-0024", "Term text is empty",
            "The text is empty once surrounding spaces are removed, so it cannot be a term. Nothing was written.",
            "Enter some text for the term and try again."),

        new("CS-PORTS-0025", "Import file is not valid",
            "The file offered for import is not a valid classification export. Nothing was written.",
            "Read the reason shown with the error and choose a valid classification export file."),

        new("CS-PORTS-0026", "List of failed operations has changed",
            "The number of given-up (dead-lettered) operations is not the number expected, because some were added or resolved since the list was last read. Nothing was changed.",
            "Refresh the list of failed operations, review it, and repeat the action."),

        new("CS-SYNC-0001", "Folder is not ready for change tracking",
            "The folder has no completed first listing, or no saved position to continue from, so CloudSync cannot ask the provider for its changes.",
            "Allow the first listing of the folder to finish. If the error persists, check the application log for why the listing has not completed."),

        new("CS-SYNC-0002", "Changes could not be fetched",
            "The cloud provider could not return the changes to a folder.",
            "Check your network connection and account sign-in, and check the application log for the provider's reason."),

        new("CS-SYNC-0003", "Change tracking state could not be saved",
            "CloudSync could not read or write its stored state while processing changes. The previous change tracking position is still stored.",
            "Check the application log for the storage reason, make sure the database is accessible, and let CloudSync run again."),

        new("CS-SYNC-0004", "Folder could not be listed again",
            "The saved change tracking position was no longer valid, and listing the folder again did not complete or gave no new position. Progress is kept, so the next run continues the listing.",
            "Check your network connection and let CloudSync run again. If it keeps failing, check the application log."),

        new("CS-SYNC-0005", "Local files could not be accessed",
            "CloudSync could not list, read or watch files on disk, for example because the local sync folder is missing or unreadable.",
            "Check that the local sync folder exists and that you have permission to read it, then check the application log for the reason."),

        new("CS-SYNC-0006", "Local file changes could not be recorded",
            "CloudSync could not read or write its stored record of the files on disk.",
            "Check the application log for the storage reason, make sure the database is accessible, and let CloudSync run again."),

        new("CS-SYNC-0007", "Conflict is not open",
            "The conflict is not open, so there is nothing to resolve. It may already have been resolved. Nothing was changed.",
            "Refresh the list of conflicts."),

        new("CS-SYNC-0008", "Conflicting item is no longer known",
            "The background service no longer knows the file or folder in the conflict, for example after it was listed again from the start. Nothing was changed.",
            "Refresh the list of conflicts and check the current state of the file or folder."),

        new("CS-SYNC-0009", "Conflicting item still has outstanding work",
            "The item has queued, running or failed operations that resolving the conflict would collide with. Nothing was changed.",
            "Wait for the item's operations to finish, or drop the failed ones, then resolve the conflict again."),

        new("CS-SYNC-0010", "Copy of the local version could not be made",
            "CloudSync could not make the copy that keeps your local version, so the conflict stays open and the local file is untouched.",
            "Check the reason in the application log, make sure the sync folder can be written to and has free space, then resolve the conflict again."),

        new("CS-SYNC-0011", "Conflict resolution could not be saved",
            "CloudSync could not read or write its stored data while resolving a conflict. The conflict may be left partly resolved; queued work is kept.",
            "Make sure the database is accessible, then resolve the conflict again."),

        new("CS-SYNC-0012", "Path is outside the sync folder",
            "A file path points outside the local sync folder, so CloudSync refused to act on it.",
            "Check the name and location of the item named in the error. If it looks correct, include this code when reporting the issue."),

        new("CS-UI-0001", "Invalid localisation resource",
            "A localisation resource file could not be read as valid JSON containing string values.",
            "Check the resource file for valid JSON syntax and ensure every value is a string, then restart CloudSync."),

        new("CS-UI-0002", "Duplicate localisation key",
            "More than one localisation resource file defines the same key.",
            "Find the duplicate key in the localisation resources and keep or rename the intended definition."),

        new("CS-UI-0003", "Localisation key belongs to another feature",
            "A localisation key does not use the prefix for the feature whose resource file contains it.",
            "Rename the key to use its resource file's feature prefix, then check for any references to the old key."),

        new("CS-UI-0004", "Screen is not registered",
            "CloudSync tried to navigate to a screen that is not registered with the application.",
            "Check the requested destination and the application's screen registrations. If this keeps happening, include this error code when reporting the issue."),

        new("CS-UI-0005", "Desktop notifications are unavailable",
            "A desktop notification service is not available or installed on this platform.",
            "Check that notifications are supported and enabled on this device. The application log may include details about the unavailable notifier."),

        new("CS-UI-0006", "Desktop notification failed",
            "The desktop notification service was available but did not accept the notification.",
            "Check the operating system's notification settings and the application log, then try the action again."),

        new("CS-UI-0007", "No application is available for theming",
            "CloudSync could not apply a theme because the Avalonia application is not running.",
            "Try again after the application has started. If the error persists, include this code when reporting the issue."),

        new("CS-UI-0008", "Unknown theme",
            "The requested theme does not have a resource dictionary registered with the application.",
            "Choose a theme supported by this version of CloudSync. If the theme should be available, include this error code when reporting the issue."),

        new("CS-UI-0009", "Localisation resources are invalid",
            "CloudSync could not load its localisation resources because resource validation failed.",
            "Check the application log for the specific resource validation error, correct the resource definition, and restart CloudSync."),

        new("CS-UI-0010", "Desktop notification helper did not start",
            "CloudSync could not start the program used to send desktop notifications.",
            "Check that the platform's notification helper is installed and available, then review the application log for details."),
    ];

    /// <summary>The entry for <paramref name="code"/>, ignoring case as routes do, or <see langword="null"/> when there is none.</summary>
    /// <param name="code">The code to look up.</param>
    public static ErrorHelpEntry? Find(string code) => All.FirstOrDefault(entry => string.Equals(entry.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The readable category heading of <paramref name="module"/>, or the module itself when it has none.</summary>
    /// <param name="module">The module segment of an error code.</param>
    public static string HeadingFor(string module) => headings.GetValueOrDefault(module, module);
}
