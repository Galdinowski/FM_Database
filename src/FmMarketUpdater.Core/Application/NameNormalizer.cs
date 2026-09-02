using System.Globalization;
using System.Text;

namespace FmMarketUpdater.Core.Application;

public static class NameNormalizer
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var trimmed = value.Trim();
        var decomposed = trimmed.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
                continue;
            builder.Append(ch);
        }

        var noMarks = builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        noMarks = noMarks
            .Replace("(women)", " ", StringComparison.Ordinal)
            .Replace("(men)", " ", StringComparison.Ordinal)
            .Replace("(w)", " ", StringComparison.Ordinal);

        builder.Clear();
        var previousSpace = false;
        foreach (var ch in noMarks)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                previousSpace = false;
            }
            else if (!previousSpace)
            {
                builder.Append(' ');
                previousSpace = true;
            }
        }

        return builder.ToString().Trim();
    }

    public static IReadOnlyList<string> Tokens(string? value)
    {
        var normalized = Normalize(value);
        if (normalized.Length == 0)
            return Array.Empty<string>();
        return normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
