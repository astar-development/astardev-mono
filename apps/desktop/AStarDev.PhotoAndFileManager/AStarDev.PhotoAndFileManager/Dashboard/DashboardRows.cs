namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>One account the dashboard can be narrowed to.</summary>
/// <param name="Id">The account's identity; <see langword="null"/> for all accounts.</param>
/// <param name="Name">The name shown in the account picker.</param>
internal sealed record AccountOption(Guid? Id, string Name);

/// <summary>One row of the size table.</summary>
/// <param name="Label">The band, such as <c>1.0 MB to 10 MB</c>.</param>
/// <param name="Files">How many files fall in it.</param>
/// <param name="Size">Their total size.</param>
internal sealed record SizeBandRow(string Label, string Files, string Size);

/// <summary>One row of the largest files table.</summary>
/// <param name="Name">The file name.</param>
/// <param name="Folder">The folder it sits in, below its sync root.</param>
/// <param name="Account">The account it belongs to.</param>
/// <param name="Size">Its size.</param>
internal sealed record LargestFileRow(string Name, string Folder, string Account, string Size);

/// <summary>One row of the file type or category table.</summary>
/// <param name="Name">The extension or category.</param>
/// <param name="Files">How many files it has.</param>
/// <param name="Size">Their total size; empty where it is not known.</param>
internal sealed record CountRow(string Name, string Files, string Size);
