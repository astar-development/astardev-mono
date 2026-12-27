using AStarDev.PhotoAndFileManager.Localisation;

namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>Words a <see cref="ClassificationError"/> for the user.</summary>
internal static class ClassificationErrorText
{
    /// <summary>One sentence that says why the change was refused or failed.</summary>
    public static string Describe(this LocalisationService localisation, ClassificationError error) => error.Reason switch
    {
        ClassificationFailure.CategoryNotFound => localisation.Get(ClassificationsText.ErrorCategoryNotFound),
        ClassificationFailure.CategoryNameTaken => localisation.Get(ClassificationsText.ErrorCategoryNameTaken),
        ClassificationFailure.CategoryNameEmpty => localisation.Get(ClassificationsText.ErrorCategoryNameEmpty),
        ClassificationFailure.CategoryNotEmpty => localisation.Get(ClassificationsText.ErrorCategoryNotEmpty),
        ClassificationFailure.TermNotFound => localisation.Get(ClassificationsText.ErrorTermNotFound),
        ClassificationFailure.TermTaken => localisation.Get(ClassificationsText.ErrorTermTaken),
        ClassificationFailure.TermTextEmpty => localisation.Get(ClassificationsText.ErrorTermTextEmpty),
        ClassificationFailure.FileNotFound => localisation.Get(ClassificationsText.ErrorFileNotFound),
        ClassificationFailure.InvalidImportFile => localisation.Format(ClassificationsText.ErrorInvalidImportFile, ("reason", localisation.Get(LocalisationKey.From(error.Detail ?? string.Empty)))),
        _ => localisation.Format(ClassificationsText.ErrorStorage, ("reason", error.Detail))
    };
}
