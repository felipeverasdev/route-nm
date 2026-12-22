using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using RouteNm.Core.Models;

namespace RouteNm.Core.Services;

public interface IAirportCatalog
{
    int Count { get; }
    IReadOnlyList<Airport> Search(string query, int maxResults = 25);
    Airport? FindByCode(string code);
}

/// <summary>
/// Fast offline airport catalog backed by an embedded gzipped OurAirports TSV dataset.
/// </summary>
public sealed class AirportCatalog : IAirportCatalog
{
    private const string EmbeddedResourceName = "RouteNm.Core.Data.airports.tsv.gz";

    private sealed record IndexedAirport(
        Airport Airport,
        int TypeRank,
        string NormCode,
        string NormIcao,
        string NormIata,
        string NormName,
        string NormMunicipality,
        string NormCountry,
        string CombinedSearchText);

    private readonly List<IndexedAirport> _entries;
    private readonly Dictionary<string, Airport> _byExactCode;
    private readonly Dictionary<string, Airport> _byIata;

    private AirportCatalog(List<IndexedAirport> entries)
    {
        _entries = entries;
        _byExactCode = new Dictionary<string, Airport>(entries.Count, StringComparer.OrdinalIgnoreCase);
        _byIata = new Dictionary<string, Airport>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            _byExactCode.TryAdd(entry.Airport.Code, entry.Airport);

            if (!string.IsNullOrWhiteSpace(entry.Airport.IcaoCode))
            {
                _byExactCode.TryAdd(entry.Airport.IcaoCode, entry.Airport);
            }

            if (!string.IsNullOrWhiteSpace(entry.Airport.IataCode))
            {
                // Entries are pre-sorted by TypeRank (large_airport first), so TryAdd keeps the largest airport.
                _byIata.TryAdd(entry.Airport.IataCode, entry.Airport);
            }
        }
    }

    public int Count => _entries.Count;

    public static AirportCatalog LoadEmbedded()
    {
        var assembly = typeof(AirportCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException($"Embedded airport dataset '{EmbeddedResourceName}' was not found.");
        return LoadFromStream(stream, isGzipped: true);
    }

    public static AirportCatalog LoadFromStream(Stream stream, bool isGzipped = false)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Stream dataStream = isGzipped
            ? new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true)
            : stream;

        try
        {
            using var reader = new StreamReader(dataStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: !isGzipped);
            var entries = new List<IndexedAirport>(65536);

            // Skip header line
            var header = reader.ReadLine();
            if (header is null)
            {
                return new AirportCatalog(entries);
            }

            var inv = CultureInfo.InvariantCulture;
            while (reader.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var cols = line.Split('\t');
                if (cols.Length < 10)
                {
                    continue;
                }

                if (!double.TryParse(cols[7], NumberStyles.Float, inv, out var lat) ||
                    !double.TryParse(cols[8], NumberStyles.Float, inv, out var lon))
                {
                    continue;
                }

                int? elev = int.TryParse(cols[9], NumberStyles.Integer, inv, out var elevVal)
                    ? elevVal
                    : null;

                var airport = new Airport(
                    Code: cols[0],
                    IcaoCode: cols[1],
                    IataCode: cols[2],
                    Name: cols[3],
                    Municipality: cols[4],
                    CountryCode: cols[5],
                    Type: cols[6],
                    LatitudeDeg: lat,
                    LongitudeDeg: lon,
                    ElevationFt: elev);

                var normCode = TextNormalizer.NormalizeForSearch(airport.Code);
                var normIcao = TextNormalizer.NormalizeForSearch(airport.IcaoCode);
                var normIata = TextNormalizer.NormalizeForSearch(airport.IataCode);
                var normName = TextNormalizer.NormalizeForSearch(airport.Name);
                var normMuni = TextNormalizer.NormalizeForSearch(airport.Municipality);
                var normCountry = TextNormalizer.NormalizeForSearch(airport.CountryCode);
                var combined = $"{normCode} {normIcao} {normIata} {normName} {normMuni} {normCountry}";

                entries.Add(new IndexedAirport(
                    Airport: airport,
                    TypeRank: GetTypeRank(airport.Type),
                    NormCode: normCode,
                    NormIcao: normIcao,
                    NormIata: normIata,
                    NormName: normName,
                    NormMunicipality: normMuni,
                    NormCountry: normCountry,
                    CombinedSearchText: combined));
            }

            entries.Sort(static (a, b) =>
            {
                var rankCmp = a.TypeRank.CompareTo(b.TypeRank);
                return rankCmp != 0
                    ? rankCmp
                    : string.Compare(a.Airport.Code, b.Airport.Code, StringComparison.OrdinalIgnoreCase);
            });

            return new AirportCatalog(entries);
        }
        finally
        {
            if (isGzipped)
            {
                dataStream.Dispose();
            }
        }
    }

    public Airport? FindByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var trimmed = code.Trim();
        if (_byExactCode.TryGetValue(trimmed, out var exact))
        {
            return exact;
        }

        return _byIata.TryGetValue(trimmed, out var byIata) ? byIata : null;
    }

    public IReadOnlyList<Airport> Search(string query, int maxResults = 25)
    {
        if (string.IsNullOrWhiteSpace(query) || maxResults <= 0)
        {
            return Array.Empty<Airport>();
        }

        var normalizedQuery = TextNormalizer.NormalizeForSearch(query);
        if (string.IsNullOrEmpty(normalizedQuery))
        {
            return Array.Empty<Airport>();
        }

        var tokens = normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return Array.Empty<Airport>();
        }

        var matches = new List<(int MatchRank, IndexedAirport Entry)>();

        foreach (var entry in _entries)
        {
            var allMatch = true;
            for (var i = 0; i < tokens.Length; i++)
            {
                if (!entry.CombinedSearchText.Contains(tokens[i], StringComparison.Ordinal))
                {
                    allMatch = false;
                    break;
                }
            }

            if (!allMatch)
            {
                continue;
            }

            var matchRank = ComputeMatchRank(entry, normalizedQuery);
            matches.Add((matchRank, entry));
        }

        matches.Sort(static (a, b) =>
        {
            var matchCmp = a.MatchRank.CompareTo(b.MatchRank);
            if (matchCmp != 0) return matchCmp;

            var typeCmp = a.Entry.TypeRank.CompareTo(b.Entry.TypeRank);
            if (typeCmp != 0) return typeCmp;

            return string.Compare(a.Entry.Airport.Code, b.Entry.Airport.Code, StringComparison.OrdinalIgnoreCase);
        });

        var take = Math.Min(maxResults, matches.Count);
        var results = new List<Airport>(take);
        for (var i = 0; i < take; i++)
        {
            results.Add(matches[i].Entry.Airport);
        }

        return results;
    }

    private static int ComputeMatchRank(IndexedAirport entry, string fullQuery)
    {
        if (entry.NormCode == fullQuery || entry.NormIcao == fullQuery)
        {
            return 0;
        }

        if (!string.IsNullOrEmpty(entry.NormIata) && entry.NormIata == fullQuery)
        {
            return 1;
        }

        if (entry.NormCode.StartsWith(fullQuery, StringComparison.Ordinal) ||
            entry.NormIcao.StartsWith(fullQuery, StringComparison.Ordinal))
        {
            return 2;
        }

        if (!string.IsNullOrEmpty(entry.NormIata) && entry.NormIata.StartsWith(fullQuery, StringComparison.Ordinal))
        {
            return 3;
        }

        if (entry.NormMunicipality.StartsWith(fullQuery, StringComparison.Ordinal) ||
            entry.NormName.StartsWith(fullQuery, StringComparison.Ordinal))
        {
            return 4;
        }

        return 5;
    }

    private static int GetTypeRank(string type) => type switch
    {
        "large_airport" => 0,
        "medium_airport" => 1,
        "small_airport" => 2,
        "seaplane_base" => 3,
        "heliport" => 4,
        _ => 5
    };
}
