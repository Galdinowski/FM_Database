using System.Text.Json;

namespace FmMarketUpdater.Api.Contracts;

internal static class RequestValues
{
    public static string? FirstText(string? preferred, string? fallback) =>
        string.IsNullOrWhiteSpace(preferred) ? fallback : preferred;

    public static string? ReadId(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => string.IsNullOrWhiteSpace(el.GetString()) ? null : el.GetString(),
        JsonValueKind.Number => el.GetRawText(),
        _ => null
    };
}
