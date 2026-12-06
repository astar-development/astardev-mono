using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.WallhavenScraper.Database.Migrations;

/// <summary>
/// Rewrites stored web search paths (<c>search?</c>, with or without a leading <c>/</c>) in the search prefix and Top path to the API search,
/// as saving and importing do: Wallhaven's web search sends HTML the scraper cannot read.
/// </summary>
public partial class _20261206075244_RewriteWebSearchPaths : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var column in new[] { "SearchStringPrefix", "TopWallpapers" })
        {
            migrationBuilder.Sql($"UPDATE Settings SET {column} = '/api/v1/search?' || substr({column}, 9) WHERE {column} LIKE '/search?%';");
            migrationBuilder.Sql($"UPDATE Settings SET {column} = 'api/v1/search?' || substr({column}, 8) WHERE {column} LIKE 'search?%';");
        }
    }

    /// <inheritdoc />
    /// <remarks>Does nothing: the web search paths never worked, so there is nothing worth restoring.</remarks>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
