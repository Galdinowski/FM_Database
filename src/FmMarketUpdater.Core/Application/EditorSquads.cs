using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FmMarketUpdater.Core.Application;

/// <summary>
/// Splits a club's teams into the squads the editor can open:
/// principal, feminino, base, time B and time C.
/// </summary>
public static partial class EditorSquads
{
    public const string Senior = "senior";
    public const string Women = "women";
    public const string Reserve = "reserve";
    public const string Third = "third";
    public const string Youth = "youth";
    public const string Other = "other";

    public readonly record struct Classified(string Kind, string Label, int Order);

    public sealed record Input(uint TeamUid, int Reputation, string ClubName, string Competition, bool Female);

    public sealed record Output(uint TeamUid, string Kind, string Label, int Order, int Reputation);

    static readonly string[] StemSuffixes =
    [
        " feminino", " feminina", " femenino", " femenina", " feminine", " feminin",
        " women", " woman", " ladies", " frauen", " reservas", " reserves", " reserve",
        " sub 23", " sub 21", " sub 20", " sub 19", " sub 18", " sub 17", " sub 16", " sub 15",
        " u23", " u21", " u20", " u19", " u18", " u17", " u16", " u15",
        " iii", " ii", " c", " b", " w", " f"
    ];

    public static bool IsMarked(string clubName) => Classify(clubName, "", false).Kind != Senior;

    public static Classified Classify(string? clubName, string? competition, bool female)
    {
        string club = clubName ?? "";
        string league = competition ?? "";
        int? age = Age(club) ?? Age(league);
        bool women = female || HasWomen(club) || HasWomen(league);
        if (women)
        {
            if (age is int womenAge)
                return new Classified(Women, $"Feminino Sub-{womenAge}", 20 + (23 - womenAge));
            if (HasYouthWord(club) || HasYouthWord(league))
                return new Classified(Women, "Feminino Base", 30);
            return new Classified(Women, "Feminino", 10);
        }

        if (IsThirdClub(club) || IsThirdCompetition(league))
            return new Classified(Third, "Time C", 50);
        if (IsReserveClub(club))
            return new Classified(Reserve, "Time B", 40);
        if (HasReserveWord(club) || HasReserveWord(league))
            return new Classified(Reserve, "Reservas", 41);
        if (age is int youthAge)
            return new Classified(Youth, $"Sub-{youthAge}", 60 + (23 - youthAge));
        if (HasYouthWord(club) || HasYouthWord(league))
            return new Classified(Youth, "Base", 80);
        return new Classified(Senior, "Principal", 0);
    }

    public static IReadOnlyList<Output> Arrange(IReadOnlyList<Input> teams)
    {
        var drafts = new List<Draft>(teams.Count);
        foreach (var team in teams)
        {
            var classified = Classify(team.ClubName, team.Competition, team.Female);
            drafts.Add(new Draft(team.TeamUid, classified.Kind, classified.Label, classified.Order, team.Reputation, team.Competition ?? ""));
        }

        var seniors = drafts.Where(item => item.Kind == Senior).OrderByDescending(item => item.Reputation).ToList();
        if (seniors.Count > 1)
        {
            foreach (var extra in seniors.Skip(1))
            {
                int index = drafts.FindIndex(item => item.TeamUid == extra.TeamUid);
                string label = string.IsNullOrWhiteSpace(extra.Competition) ? "Plantel" : Trim(extra.Competition);
                drafts[index] = extra with { Kind = Other, Label = label, Order = 100 };
            }
        }

        var byReputation = drafts.OrderByDescending(item => item.Reputation).ToList();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < byReputation.Count; index++)
        {
            string label = byReputation[index].Label;
            seen.TryGetValue(label, out int count);
            count++;
            seen[label] = count;
            if (count > 1)
                byReputation[index] = byReputation[index] with { Label = $"{label} {count}" };
        }

        return byReputation
            .OrderBy(item => item.Order)
            .ThenByDescending(item => item.Reputation)
            .Select(item => new Output(item.TeamUid, item.Kind, item.Label, item.Order, item.Reputation))
            .ToList();
    }

    public static string Stem(string? name)
    {
        string folded = Fold(name);
        if (folded.Length == 0)
            return "";
        bool changed;
        do
        {
            changed = false;
            foreach (string suffix in StemSuffixes)
            {
                if (folded.Length <= suffix.Length || folded.Length - suffix.Length < 4)
                    continue;
                if (!folded.EndsWith(suffix, StringComparison.Ordinal))
                    continue;
                folded = folded[..^suffix.Length].TrimEnd();
                changed = true;
                break;
            }
        }
        while (changed);

        return folded.Length >= 4 ? folded : "";
    }

    public static string Fold(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";
        string decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        bool pendingSpace = false;
        foreach (char character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                pendingSpace = false;
                continue;
            }

            if (builder.Length > 0 && !pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = true;
            }
        }

        if (builder.Length > 0 && builder[^1] == ' ')
            builder.Length--;
        return builder.ToString();
    }

    static int? Age(string value)
    {
        var match = AgePattern().Match(Fold(value));
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out int age))
            return null;
        return age is >= 15 and <= 23 ? age : null;
    }

    static bool HasWomen(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        if (WomenPattern().IsMatch(value))
            return true;
        string folded = Fold(value);
        return WomenPattern().IsMatch(folded) || folded.EndsWith(" w", StringComparison.Ordinal);
    }

    static bool HasYouthWord(string value) => YouthWordPattern().IsMatch(Fold(value));

    static bool HasReserveWord(string value) => ReserveWordPattern().IsMatch(Fold(value));

    static bool IsThirdClub(string value) => ThirdEnd().IsMatch(Fold(value));

    static bool IsReserveClub(string value) => ReserveEnd().IsMatch(Fold(value));

    static bool IsThirdCompetition(string value) => ThirdPhrase().IsMatch(Fold(value));

    static string Trim(string value)
    {
        string text = value.Trim();
        if (text.Length <= 36)
            return text;
        return text[..36].TrimEnd() + "…";
    }

    [GeneratedRegex(@"\b(?:u|sub|under)\s?(\d{2})s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AgePattern();

    [GeneratedRegex(@"\b(women|woman|ladies|feminino|feminina|femenino|femenina|feminin\w*|frauen)\b|\(\s*[wf]\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WomenPattern();

    [GeneratedRegex(@"\b(youth|juvenil|juvenis|academy|academia)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex YouthWordPattern();

    [GeneratedRegex(@"\b(reservas|reserves|reserve|b team|team b|ii team|team ii)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReserveWordPattern();

    [GeneratedRegex(@"(^|\s)(iii|c)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ThirdEnd();

    [GeneratedRegex(@"(^|\s)(ii|b)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReserveEnd();

    [GeneratedRegex(@"\b(time c|c team|team c|team iii|iii team)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ThirdPhrase();

    sealed record Draft(uint TeamUid, string Kind, string Label, int Order, int Reputation, string Competition);
}
