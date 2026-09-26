using System.Collections.ObjectModel;
using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Infrastructure.Mapping;

public sealed class JsonNameMapCatalog : IClubCatalog, INationCatalog, ICompetitionCatalog
{
    private readonly List<NamedFmEntity> _all = [];
    private readonly List<(NamedFmEntity Entity, string[] Tokens)> _scored = [];
    private readonly Dictionary<string, NamedFmEntity> _byNormalizedName = new(StringComparer.Ordinal);
    private readonly Dictionary<long, NamedFmEntity> _byShortId = [];

    public JsonNameMapCatalog(string kind, string jsonPath)
    {
        Kind = kind;
        if (!File.Exists(jsonPath))
            throw new FileNotFoundException($"FMME mapping file not found for {kind}.", jsonPath);

        using var stream = File.OpenRead(jsonPath);
        var document = JsonDocument.Parse(stream);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!TryReadId(property.Value, out var raw))
                continue;
            var id = FmId.FromRaw(raw);
            var gender = ExtractGender(property.Name);
            var entity = new NamedFmEntity(property.Name, id, gender);
            _all.Add(entity);
            _scored.Add((entity, NameNormalizer.Tokens(property.Name).ToArray()));
            _byShortId.TryAdd(id.ShortId, entity);

            var withoutGender = NameNormalizer.Normalize(StripGender(property.Name));
            if (withoutGender.Length == 0)
                continue;
            AddNameIndex(withoutGender, entity);
            if (gender is "men" or "women")
                _byNormalizedName[withoutGender + " " + gender] = entity;
        }
    }

    public string Kind { get; }
    public IReadOnlyCollection<NamedFmEntity> All => new ReadOnlyCollection<NamedFmEntity>(_all);

    public NamedFmEntity? Resolve(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var normalized = NameNormalizer.Normalize(name);
        if (normalized.Length == 0)
            return null;

        var wantsWomen = name.Contains("women", StringComparison.OrdinalIgnoreCase)
                         || name.Contains("(w)", StringComparison.OrdinalIgnoreCase);
        if (!wantsWomen)
        {
            var men = NameNormalizer.Normalize(name + " men");
            if (_byNormalizedName.TryGetValue(men, out var menHit))
                return menHit;
        }
        else
        {
            var women = NameNormalizer.Normalize(name + " women");
            if (_byNormalizedName.TryGetValue(women, out var womenHit))
                return womenHit;
        }

        if (_byNormalizedName.TryGetValue(normalized, out var exact))
            return exact;

        NamedFmEntity? best = null;
        var bestScore = 0;
        var tokens = NameNormalizer.Tokens(name);
        if (tokens.Count == 0)
            return null;

        foreach (var (candidate, candidateTokens) in _scored)
        {
            var overlap = 0;
            foreach (var token in tokens)
            {
                if (candidateTokens.Contains(token, StringComparer.Ordinal))
                    overlap++;
            }

            if (overlap == 0)
                continue;
            var score = overlap * 10 - Math.Abs(candidateTokens.Length - tokens.Count);
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return bestScore >= 20 ? best : null;
    }

    public NamedFmEntity? ResolveByShortId(long shortId) =>
        _byShortId.TryGetValue(shortId, out var entity) ? entity : null;

    private void AddNameIndex(string key, NamedFmEntity entity)
    {
        if (!_byNormalizedName.TryGetValue(key, out var existing))
        {
            _byNormalizedName[key] = entity;
            return;
        }

        if (existing.GenderTag == "women" && entity.GenderTag == "men")
            _byNormalizedName[key] = entity;
    }

    public static string ResolveMappingDirectory()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "mapping"),
            Path.Combine(AppContext.BaseDirectory, "mapping"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Data", "mapping")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FmMarketUpdater.Core", "Data", "mapping"))
        };

        foreach (var dir in candidates)
        {
            if (File.Exists(Path.Combine(dir, "club.json")))
                return dir;
        }

        throw new DirectoryNotFoundException("Could not locate Data/mapping/club.json (copied from FMME mapping_codes).");
    }

    private static string StripGender(string name)
    {
        return name
            .Replace("(women)", "", StringComparison.OrdinalIgnoreCase)
            .Replace("(men)", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    private static string? ExtractGender(string name)
    {
        if (name.Contains("(women)", StringComparison.OrdinalIgnoreCase))
            return "women";
        if (name.Contains("(men)", StringComparison.OrdinalIgnoreCase))
            return "men";
        return null;
    }

    private static bool TryReadId(JsonElement element, out long value)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                return element.TryGetInt64(out value);
            case JsonValueKind.String:
                return long.TryParse(element.GetString(), out value);
            default:
                value = 0;
                return false;
        }
    }
}
