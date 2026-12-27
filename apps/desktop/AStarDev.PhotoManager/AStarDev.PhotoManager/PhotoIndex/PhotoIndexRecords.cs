using AStarDev.CloudSync.IPC;

namespace AStarDev.PhotoManager.PhotoIndex;

/// <summary>How far one processing stage, such as reading metadata or hashing, has got with a photo.</summary>
internal enum ProcessingState
{
    /// <summary>Not done yet, or to be done again because the file changed.</summary>
    Pending,

    /// <summary>Done for the file's current content.</summary>
    Done,

    /// <summary>Tried and failed; the reason is kept beside it.</summary>
    Failed,

    /// <summary>Not done because the stage never handles this kind of file, such as an SVG; the reason is kept beside it.</summary>
    Skipped
}

/// <summary>Why a processing stage, such as reading metadata or hashing, did not do a photo.</summary>
/// <param name="State"><see cref="ProcessingState.Skipped"/> for a kind of file the stage never handles; <see cref="ProcessingState.Failed"/> when it went wrong.</param>
/// <param name="Reason">Why, in a few words.</param>
internal sealed record PhotoNotProcessed(ProcessingState State, string Reason);

/// <summary>
/// One file CloudSync knows about, keyed by CloudSync's item id, with what the photo manager learns about it. Queries see photos and videos only, unless they ignore the query filter.
/// The file columns come from the daemon's <c>ListImageFiles</c>; the nullable ones are filled by later processing stages.
/// </summary>
internal sealed class Photo
{
    /// <summary>CloudSync's item id.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The account that holds the file.</summary>
    public Guid AccountId { get; set; }

    /// <summary>The account's display name.</summary>
    public string AccountName { get; set; } = string.Empty;

    /// <summary>The path below the account's sync root, with <c>/</c> separators.</summary>
    public string RelativePath { get; set; } = string.Empty;

    /// <summary>The absolute path on this machine; <see langword="null"/> when the file is not on disk.</summary>
    public string? LocalPath { get; set; }

    /// <summary>The size in bytes.</summary>
    public long Size { get; set; }

    /// <summary>The local QuickXorHash in base64; <see langword="null"/> when not on disk or not hashed yet.</summary>
    public string? LocalHash { get; set; }

    /// <summary>When the file was last modified.</summary>
    public DateTimeOffset ModifiedUtc { get; set; }

    /// <summary>When CloudSync first saw the file.</summary>
    public DateTimeOffset FirstSeenUtc { get; set; }

    /// <summary>The file's active CloudSync classification terms.</summary>
    public List<Guid> TermIds { get; set; } = [];

    /// <summary>The names of the CloudSync categories of the file's active terms, such as <c>Photo</c> or <c>Document</c>.</summary>
    public List<string> Categories { get; set; } = [];

    /// <summary>The CloudSync place names matched from the file's path, such as <c>paris</c>.</summary>
    public List<string> Places { get; set; } = [];

    /// <summary>The full listing that last saw the file; a full listing drops every row it did not see.</summary>
    public long ListedInRun { get; set; }

    /// <summary>
    /// When the photo was taken, as local wall-clock time: the camera's clock from EXIF, or the file's modified time in this machine's time zone when the photo records no date
    /// (then <see cref="DateTakenEstimated"/> is <see langword="true"/>).
    /// </summary>
    public DateTime? DateTaken { get; set; }

    /// <summary>
    /// The date taken the user set because the photo's own is missing or wrong, as local wall-clock time; <see langword="null"/> when none is set.
    /// Kept apart from <see cref="DateTaken"/>, so reading the metadata again does not undo it, and never written to the file.
    /// </summary>
    public DateTime? DateOverride { get; set; }

    /// <summary>
    /// When the photo goes on the timeline: <see cref="DateOverride"/> when set, otherwise <see cref="DateTaken"/> when the photo recorded it on or after 1 January 1990;
    /// <see langword="null"/> when that is only a fallback, earlier, or not read yet. The database works it out; it is never written.
    /// </summary>
    public DateTime? TimelineDate { get; private set; }

    /// <summary>The UTC offset of <see cref="DateTaken"/> in minutes; <see langword="null"/> when the photo records a date but no offset, so the instant is unknown.</summary>
    public int? DateTakenOffsetMinutes { get; set; }

    /// <summary>Whether <see cref="DateTaken"/> is estimated, for example from the file's dates, rather than read from the photo.</summary>
    public bool? DateTakenEstimated { get; set; }

    /// <summary>The width in pixels.</summary>
    public int? Width { get; set; }

    /// <summary>The height in pixels.</summary>
    public int? Height { get; set; }

    /// <summary>The EXIF orientation, 1 to 8.</summary>
    public int? Orientation { get; set; }

    /// <summary>The camera maker.</summary>
    public string? CameraMake { get; set; }

    /// <summary>The camera model.</summary>
    public string? CameraModel { get; set; }

    /// <summary>The GPS latitude in degrees.</summary>
    public double? Latitude { get; set; }

    /// <summary>The GPS longitude in degrees.</summary>
    public double? Longitude { get; set; }

    /// <summary>The town nearest <see cref="Latitude"/> and <see cref="Longitude"/>, from the embedded GeoNames gazetteer; <see langword="null"/> when the photo has no GPS position or none is near.</summary>
    public string? Town { get; set; }

    /// <summary>The region <see cref="Town"/> is in, such as <c>Andalusia</c>; empty when GeoNames names none.</summary>
    public string? Region { get; set; }

    /// <summary>The country <see cref="Town"/> is in, in English.</summary>
    public string? Country { get; set; }

    /// <summary>The town last sent to CloudSync as a place tag; differs from <see cref="Town"/> until the change is sent.</summary>
    public string? TaggedTown { get; set; }

    /// <summary>The country last sent to CloudSync as a place tag; differs from <see cref="Country"/> until the change is sent.</summary>
    public string? TaggedCountry { get; set; }

    /// <summary>The sub-second part of the time taken, as recorded, used to order shots of a burst.</summary>
    public string? SubSecondTime { get; set; }

    /// <summary>The camera's burst identifier, when it records one.</summary>
    public string? BurstId { get; set; }

    /// <summary>The difference hash.</summary>
    public long? DHash { get; set; }

    /// <summary>The perceptual hash.</summary>
    public long? PHash { get; set; }

    /// <summary>The version of the hashing that produced <see cref="DHash"/> and <see cref="PHash"/>.</summary>
    public int? HashVersion { get; set; }

    /// <summary>How far reading the metadata has got.</summary>
    public ProcessingState MetadataState { get; set; }

    /// <summary>Why reading the metadata failed or was skipped.</summary>
    public string? MetadataFailure { get; set; }

    /// <summary>How far the perceptual hashing has got.</summary>
    public ProcessingState PerceptualHashState { get; set; }

    /// <summary>Why the perceptual hashing failed or was skipped.</summary>
    public string? PerceptualHashFailure { get; set; }

    /// <summary>
    /// Whether the photo's similar pairs are up to date with its perceptual hash and metadata. The sync and the hash worker clear it when either changes;
    /// the similar photos refresh then pairs the photo again and sets it.
    /// </summary>
    public bool PairsFound { get; set; }

    /// <summary>When the photo was last shown in the memories.</summary>
    public DateTimeOffset? LastShownUtc { get; set; }

    /// <summary>When the photo was last set as wallpaper; kept apart from <see cref="LastShownUtc"/> so the wallpaper and the memories have their own repeat windows.</summary>
    public DateTimeOffset? LastWallpaperUtc { get; set; }

    /// <summary>How far computing the photo's CLIP embedding has got; the embedding itself is a <see cref="PhotoEmbedding"/>.</summary>
    public ProcessingState ClipState { get; set; }

    /// <summary>Why the CLIP embedding failed or was skipped.</summary>
    public string? ClipFailure { get; set; }

    /// <summary>The model version that made the photo's CLIP embedding; a photo embedded by another is done again.</summary>
    public string? ClipVersion { get; set; }

    /// <summary>The vocabulary the photo's AI tags were scored against; <see langword="null"/> until scored, and again whenever its CLIP embedding changes.</summary>
    public string? TagVocabulary { get; set; }

    /// <summary>How far finding the photo's faces has got; the faces themselves are <see cref="PhotoFace"/> rows.</summary>
    public ProcessingState FaceState { get; set; }

    /// <summary>Why finding faces failed or was skipped.</summary>
    public string? FaceFailure { get; set; }

    /// <summary>The models and settings that found the photo's faces; a photo done by others is done again.</summary>
    public string? FaceVersion { get; set; }

    /// <summary>How far scoring the photo's blur and exposure has got.</summary>
    public ProcessingState QualityState { get; set; }

    /// <summary>Why scoring blur and exposure failed or was skipped.</summary>
    public string? QualityFailure { get; set; }

    /// <summary>The way the scores were measured, see <c>PhotoQualityWorker.Version</c>.</summary>
    public int? QualityVersion { get; set; }

    /// <summary>How sharp the photo is: the variance of the Laplacian of its grey levels at 1024 pixels; blurred shots score low.</summary>
    public double? Sharpness { get; set; }

    /// <summary>The share of the photo's pixels that are nearly black, 0 to 1.</summary>
    public float? DarkShare { get; set; }

    /// <summary>The share of the photo's pixels that are nearly white, 0 to 1.</summary>
    public float? BrightShare { get; set; }

    /// <summary>The rule that found the photo a screenshot; none when it is not one, or not checked yet.</summary>
    public Cleanup.ScreenshotRule? ScreenshotRule { get; set; }

    /// <summary>Whether the photo was checked for a screenshot since it, or its AI tags, last changed.</summary>
    public bool ScreenshotChecked { get; set; }

    /// <summary>Whether the file is a photo, a video or another file, such as a document. Other files are hidden from every query that does not ignore the query filter; raw SQL must leave them out itself.</summary>
    public FileKind Kind { get; set; }

    /// <summary>Whether the file is new or renamed since it was last classified.</summary>
    public bool ClassificationPending { get; set; } = true;

    /// <summary>Whether the file is a video rather than a photo, by its extension; videos are read by the video worker and skip every photo stage.</summary>
    public bool IsVideo { get; set; }

    /// <summary>How long the video runs, in seconds; none for a photo, or until it is read.</summary>
    public double? DurationSeconds { get; set; }

    /// <summary>The video's codec, such as <c>h264</c>; none for a photo, or until it is read.</summary>
    public string? VideoCodec { get; set; }

    /// <summary>The event the photo belongs to; none when it has no timeline date or events are not worked out yet.</summary>
    public long? EventId { get; set; }

    /// <summary>Whether the events were worked out since the photo, or its date, last changed.</summary>
    public bool EventChecked { get; set; }

    /// <summary>Whether the user placed the photo in its event by merging, splitting or marking it not an event, so grouping leaves it where it is.</summary>
    public bool EventPinned { get; set; }
}

/// <summary>What the user said about an AI tag.</summary>
internal enum TagReview
{
    /// <summary>The tag is right: keep it whatever its score.</summary>
    Accepted,

    /// <summary>The tag is wrong: never send it.</summary>
    Rejected
}

/// <summary>
/// A CloudSync term the photo's CLIP embedding scored well against, such as <c>beach</c> in <c>Scene</c>. Kept in the photo index; only accepted tags go to CloudSync.
/// A tag is accepted while its <see cref="Score"/> is above zero and either the user accepted it or, unreviewed, it reaches the threshold in settings.
/// </summary>
internal sealed class PhotoTag
{
    /// <summary>CloudSync's item id of the photo.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The CloudSync category, such as <c>Scene</c>.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>The CloudSync term, such as <c>beach</c>.</summary>
    public string Term { get; set; } = string.Empty;

    /// <summary>The cosine similarity of the photo and the term; 0 once the term no longer scores, such as when the user ignored it in CloudSync.</summary>
    public float Score { get; set; }

    /// <summary>What the user said about the tag; <see langword="null"/> until reviewed.</summary>
    public TagReview? Review { get; set; }

    /// <summary>Whether CloudSync has the tag: set once it is sent, cleared once it is removed.</summary>
    public bool Sent { get; set; }
}

/// <summary>
/// A face found in a photo, clear and large enough to recognise. Positions are fractions of the upright photo's width and height, so they hold at any size.
/// Deleted with its photo, and replaced when the photo's faces are found again.
/// </summary>
internal sealed class PhotoFace
{
    /// <summary>The face's own id.</summary>
    public Guid Id { get; set; }

    /// <summary>CloudSync's item id of the photo.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The left edge of the face's box.</summary>
    public float Left { get; set; }

    /// <summary>The top edge of the face's box.</summary>
    public float Top { get; set; }

    /// <summary>The width of the face's box.</summary>
    public float Width { get; set; }

    /// <summary>The height of the face's box.</summary>
    public float Height { get; set; }

    /// <summary>The right eye, left eye, nose tip, right and left mouth corners as ten floats, x then y for each.</summary>
    public byte[] Landmarks { get; set; } = [];

    /// <summary>How sure the detector is that it is a face, 0 to 1.</summary>
    public float Score { get; set; }

    /// <summary>How sharp the face is: the variance of the Laplacian of its aligned crop.</summary>
    public float Sharpness { get; set; }

    /// <summary>The face's embedding as half-precision floats, see <c>Embedding.ToBytes</c>; close for faces of the same person.</summary>
    public byte[] Embedding { get; set; } = [];

    /// <summary>The person the face belongs to; none while it matches nobody else's face.</summary>
    public Guid? PersonId { get; set; }

    /// <summary>Whether the user put the face with its person, by merging or splitting off, so grouping never moves it.</summary>
    public bool Pinned { get; set; }

    /// <summary>Whether the user said it is not a person's face, so it is never grouped.</summary>
    public bool NotAPerson { get; set; }

    /// <summary>Whether grouping has considered the face since it was found.</summary>
    public bool Grouped { get; set; }
}

/// <summary>A person's name CloudSync has as a <c>People</c> tag on a photo, so only changes are sent. Deleted with its photo.</summary>
internal sealed class PersonTag
{
    /// <summary>CloudSync's item id of the photo.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The person's name, as sent.</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// A group of faces of one person. Unnamed groups come and go as faces are grouped again; a named or ignored person, or one with faces the user placed, stays,
/// and new faces close enough to it join it.
/// </summary>
internal sealed class Person
{
    /// <summary>The person's own id.</summary>
    public Guid Id { get; set; }

    /// <summary>The name the user gave; none until then.</summary>
    public string? Name { get; set; }

    /// <summary>Whether the user chose to ignore the person, such as a stranger in the background: hidden on the people screen and never tagged.</summary>
    public bool Ignored { get; set; }
}

/// <summary>A photo's CLIP embedding: what it shows, as a unit-length vector a label's embedding can be compared with. Deleted with its photo.</summary>
internal sealed class PhotoEmbedding
{
    /// <summary>CloudSync's item id of the photo.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The vector as half-precision floats, see <c>Embedding.ToBytes</c>.</summary>
    public byte[] Vector { get; set; } = [];
}

/// <summary>Two photos whose perceptual hashes are close: within the similarity threshold, or within the burst threshold for shots of a burst.</summary>
internal sealed class SimilarPair
{
    /// <summary>The item id of one photo; the lower of the two, so a pair is stored once.</summary>
    public Guid FirstItemId { get; set; }

    /// <summary>The item id of the other photo.</summary>
    public Guid SecondItemId { get; set; }

    /// <summary>How many bits of their pHashes differ, 0 to 64.</summary>
    public int Distance { get; set; }
}

/// <summary>
/// What the user decided about one set of duplicates, kept so it outlives paging and refreshes.
/// <see cref="SetKey"/> names the set by its content rather than by row or page, see <c>DuplicateReview.DecisionKey</c>.
/// </summary>
internal sealed class DuplicateDecision
{
    /// <summary>The set's kind and content: <c>exact:&lt;size&gt;:&lt;hash&gt;</c>, or <c>similar:</c> or <c>burst:</c> and a SHA-256 of its members' contents.</summary>
    public string SetKey { get; set; } = string.Empty;

    /// <summary>The absolute path of the photo the user chose to keep; <see langword="null"/> to keep the suggested one.</summary>
    public string? KeeperPath { get; set; }

    /// <summary>Whether the user said the photos are not duplicates.</summary>
    public bool NotDuplicates { get; set; }
}

/// <summary>
/// What the user said about one photo: a favourite, or never to be shown as wallpaper or in memories. A row with neither is deleted.
/// Kept apart from <see cref="Photo"/> and keyed by CloudSync's item id, which stays the same when the file moves or is renamed and when the index lists it again,
/// so the marks outlive the sync dropping and re-adding the photo's row.
/// </summary>
internal sealed class PhotoMark
{
    /// <summary>CloudSync's item id.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Whether the user starred the photo.</summary>
    public bool Favourite { get; set; }

    /// <summary>Whether the photo must never be shown as wallpaper or in memories.</summary>
    public bool NeverShow { get; set; }

    /// <summary>Whether the user said the file is not clutter, so the clean-up review leaves it out.</summary>
    public bool NotClutter { get; set; }

    /// <summary>Whether the user put the file on the clean-up removal list.</summary>
    public bool OnCleanupList { get; set; }
}

/// <summary>
/// An event: photos taken close together in time and place, such as a birthday or a day out.
/// Its id stays the same from one run to the next while it keeps most of its photos, so the user's name and cover survive.
/// </summary>
internal sealed class PhotoEvent
{
    /// <summary>The event's id, stable across runs.</summary>
    public long Id { get; set; }

    /// <summary>When its first photo was taken.</summary>
    public DateTime Start { get; set; }

    /// <summary>When its last photo was taken.</summary>
    public DateTime End { get; set; }

    /// <summary>How many photos it holds, counting copies of one photo once.</summary>
    public int PhotoCount { get; set; }

    /// <summary>How many photo rows point at it, copies included; a change means photos were removed.</summary>
    public int Members { get; set; }

    /// <summary>The middle of its photos' locations; none when none records one.</summary>
    public double? Latitude { get; set; }

    /// <summary>The middle of its photos' locations; none when none records one.</summary>
    public double? Longitude { get; set; }

    /// <summary>The photo that stands for it.</summary>
    public Guid? CoverItemId { get; set; }

    /// <summary>Whether the user chose the cover, so a run keeps it while the photo is still in the event.</summary>
    public bool CoverChosen { get; set; }

    /// <summary>The name the user gave it; none until they name it.</summary>
    public string? Name { get; set; }

    /// <summary>The trip it is part of; none when it is not part of one.</summary>
    public long? TripId { get; set; }

    /// <summary>Whether the user said its photos are not an event: it is left off the events screen and out of trips, and its photos stay out of other events.</summary>
    public bool NotAnEvent { get; set; }
}

/// <summary>
/// A trip: consecutive events away from home over at least one night, with no event at home between them.
/// Its id stays the same from one run to the next while it keeps most of its events, so the user's name survives.
/// </summary>
internal sealed class PhotoTrip
{
    /// <summary>The trip's id, stable across runs.</summary>
    public long Id { get; set; }

    /// <summary>When its first photo was taken.</summary>
    public DateTime Start { get; set; }

    /// <summary>When its last photo was taken.</summary>
    public DateTime End { get; set; }

    /// <summary>Its main places from the offline place names, such as "Málaga, Spain"; empty when its photos have none.</summary>
    public string Places { get; set; } = string.Empty;

    /// <summary>How many events it spans.</summary>
    public int EventCount { get; set; }

    /// <summary>How many photos it holds, counting copies of one photo once.</summary>
    public int PhotoCount { get; set; }

    /// <summary>The photo that stands for it: the cover of its biggest event.</summary>
    public Guid? CoverItemId { get; set; }

    /// <summary>The name the user gave it; none until they name it.</summary>
    public string? Name { get; set; }
}

/// <summary>An album: rules plus photos added or left out by hand.</summary>
internal sealed class Album
{
    /// <summary>The album's id.</summary>
    public long Id { get; set; }

    /// <summary>Its name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Its <see cref="Albums.AlbumRules"/> as JSON.</summary>
    public string Rules { get; set; } = "{}";

    /// <summary>How many photos it held when last counted.</summary>
    public int CachedCount { get; set; }

    /// <summary>The state of the photo index when it was last counted; none until then.</summary>
    public string? CountStamp { get; set; }
}

/// <summary>A photo added to an album by hand, or left out of it by hand.</summary>
internal sealed class AlbumItem
{
    /// <summary>The album.</summary>
    public long AlbumId { get; set; }

    /// <summary>CloudSync's item id.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Whether it is left out, whatever the rules say; otherwise it is added.</summary>
    public bool Excluded { get; set; }
}

/// <summary>One photo manager setting.</summary>
internal sealed class PhotoIndexSetting
{
    /// <summary>The setting's name.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Its value.</summary>
    public string Value { get; set; } = string.Empty;
}

/// <summary>The single row that says how far the index has followed the daemon.</summary>
internal sealed class PhotoIndexSyncState
{
    /// <summary>Always 1.</summary>
    public int Id { get; set; } = 1;

    /// <summary>The change cursor of the first page of the last complete listing; the next listing asks for changes after it. <see langword="null"/> until one completes.</summary>
    public long? ChangeCursor { get; set; }

    /// <summary>The first page's change cursor of the listing under way; <see langword="null"/> when none is.</summary>
    public long? RunChangeCursor { get; set; }

    /// <summary>The change cursor the listing under way asks from; <see langword="null"/> for a full listing.</summary>
    public long? RunSinceChange { get; set; }

    /// <summary>Where the listing under way carries on: after this item.</summary>
    public Guid? RunAfterItemId { get; set; }

    /// <summary>The number of the latest full listing; see <see cref="Photo.ListedInRun"/>.</summary>
    public long RunNumber { get; set; }
}
