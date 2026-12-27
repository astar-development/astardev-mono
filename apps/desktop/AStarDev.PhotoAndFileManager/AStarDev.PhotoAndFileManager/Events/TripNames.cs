namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>Names a trip after its places, from the offline place names: "Málaga, Spain" in one country, or its main towns, most photos first, across several.</summary>
internal static class TripNames
{
    private const int MainPlaces = 3;

    /// <summary>The trip's places, for a name such as "Málaga, Spain, June 2019".</summary>
    /// <param name="places">Each photo's town and country; either may be missing.</param>
    /// <returns>The places; empty when no photo has a place name.</returns>
    public static string Places(IEnumerable<(string? Town, string? Country)> places)
    {
        var named = places.Where(place => place.Town is not null || place.Country is not null).ToList();
        if (named.Count == 0) return string.Empty;

        var countries = named.Where(place => place.Country is not null).GroupBy(place => place.Country!).OrderByDescending(country => country.Count()).ThenBy(country => country.Key, StringComparer.Ordinal).ToList();
        var towns = named.Where(place => place.Town is not null).GroupBy(place => place.Town!).OrderByDescending(town => town.Count()).ThenBy(town => town.Key, StringComparer.Ordinal).Select(town => town.Key);
        if (countries.Count > 1)
        {
            var main = towns.Take(MainPlaces).ToList();

            return string.Join(", ", main.Count > 0 ? main : countries.Take(MainPlaces).Select(country => country.Key));
        }

        return string.Join(", ", new[] { towns.FirstOrDefault(), countries.FirstOrDefault()?.Key }.OfType<string>());
    }
}
