using System.Text.Json.Serialization;
using AStarDev.CloudSync.IPC;

namespace AStarDev.PhotoAndFileManager.Classification.Copying;

/// <summary>What the copy of CloudSync's terms and tags is doing. Stored by name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CopyState>))]
internal enum CopyState
{
    /// <summary>Not run since the app started.</summary>
    Starting,

    /// <summary>CloudSync cannot be reached.</summary>
    WaitingForCloudSync,

    /// <summary>The tags need their files, which are still being listed.</summary>
    WaitingForIndex,

    /// <summary>Under way.</summary>
    Copying,

    /// <summary>Everything was sent, but not everything could be stored, or it changed meanwhile; it starts over.</summary>
    Incomplete,

    /// <summary>CloudSync refused, or the database could not be written.</summary>
    Failed,

    /// <summary>Every term and tag is stored.</summary>
    Complete,

    /// <summary>CloudSync no longer holds classifications. What an interrupted copy had already stored is kept.</summary>
    NotNeeded
}

/// <summary>How far the copy is. Stored with every page, so it carries on there.</summary>
/// <param name="State">What it is doing; stored only as <see cref="CopyState.Copying"/>, <see cref="CopyState.Incomplete"/>, <see cref="CopyState.Complete"/> or <see cref="CopyState.NotNeeded"/>.</param>
/// <param name="TermsSent">How many terms CloudSync holds.</param>
/// <param name="TermsStored">How many of them are stored.</param>
/// <param name="TagsTotal">How many user tags CloudSync said it holds.</param>
/// <param name="TagsSent">How many user tags it sent.</param>
/// <param name="TagsStored">How many of them are stored.</param>
/// <param name="TagsWithoutFile">How many of them are for a file that is not in the index.</param>
/// <param name="After">The last tag sent; <see langword="null"/> to start from the beginning, terms included.</param>
/// <param name="Reason">Why it failed, with <see cref="CopyState.Failed"/>.</param>
internal sealed record CopyStatus(
    CopyState State, int TermsSent = 0, int TermsStored = 0, long TagsTotal = 0, long TagsSent = 0, long TagsStored = 0, long TagsWithoutFile = 0, UserFileTagView? After = null, string? Reason = null)
{
    /// <summary>Whether it never has to run again.</summary>
    public bool IsFinished => State is CopyState.Complete or CopyState.NotNeeded;
}
