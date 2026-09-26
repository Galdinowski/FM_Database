using System.Globalization;
using System.Text.Json;

namespace FmMarketUpdater.Core.Infrastructure.Http;

internal static class FootballJson
{
    public static bool TryGet(JsonElement parent, string name, out JsonElement value)
    {
        if (parent.ValueKind != JsonValueKind.Object)
        {
            value = default;
            return false;
        }

        if (parent.TryGetProperty(name, out value))
            return value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined;

        foreach (var property in parent.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            value = property.Value;
            return value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined;
        }

        value = default;
        return false;
    }

    public static bool TryGet(JsonElement parent, out JsonElement value, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGet(parent, name, out value))
                return true;
        }

        value = default;
        return false;
    }

    public static string? GetString(JsonElement parent, params string[] names)
    {
        if (!TryGet(parent, out var value, names))
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    public static string? GetId(JsonElement parent, params string[] names)
    {
        var raw = GetString(parent, names);
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
    }

    public static int? GetInt(JsonElement parent, params string[] names)
    {
        if (!TryGet(parent, out var value, names))
            return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            return number;
        if (int.TryParse(GetString(parent, names), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return null;
    }

    public static long? GetInt64(JsonElement parent, params string[] names)
    {
        if (!TryGet(parent, out var value, names))
            return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
            return number;
        if (long.TryParse(GetString(parent, names), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return null;
    }

    public static DateOnly? GetDate(JsonElement parent, params string[] names)
    {
        return ParseDate(GetString(parent, names));
    }

    public static DateOnly? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw is "0")
            return null;

        if (DateOnly.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso))
            return iso;
        if (DateOnly.TryParse(raw, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out var en))
            return en;
        if (DateOnly.TryParse(raw, CultureInfo.GetCultureInfo("de-DE"), DateTimeStyles.None, out var de))
            return de;
        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix) && unix > 10_000)
        {
            var utc = DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
            return DateOnly.FromDateTime(utc);
        }

        return null;
    }

    public static DateOnly? FromUnixSeconds(JsonElement parent, params string[] names)
    {
        if (!TryGet(parent, out var value, names))
            return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var seconds) && seconds > 10_000)
            return DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime);
        return ParseDate(GetString(parent, names));
    }

    public static IEnumerable<JsonElement> EnumerateArray(JsonElement parent, params string[] names)
    {
        if (TryGet(parent, out var value, names) && value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                yield return item;
            yield break;
        }

        if (parent.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in parent.EnumerateArray())
                yield return item;
        }
    }

    public static string PathWithoutQuery(string relative)
    {
        var q = relative.IndexOf('?', StringComparison.Ordinal);
        return q < 0 ? relative : relative[..q];
    }

    public static string CacheKey(string relative)
    {
        var q = relative.IndexOf('?', StringComparison.Ordinal);
        if (q < 0)
            return relative;

        var path = relative[..q];
        var query = relative[(q + 1)..];
        var kept = new List<string>();
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var name = eq < 0 ? part : part[..eq];
            if (IsSecretQueryName(name))
                continue;
            kept.Add(part);
        }

        kept.Sort(StringComparer.OrdinalIgnoreCase);
        return kept.Count == 0 ? path : $"{path}?{string.Join('&', kept)}";
    }

    private static bool IsSecretQueryName(string name) =>
        name.Equals("api_key", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("api_token", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("apikey", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("token", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("key", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("x-apisports-key", StringComparison.OrdinalIgnoreCase);
}
