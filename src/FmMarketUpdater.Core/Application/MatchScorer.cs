using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class MatchScorer
{
    public int ExternalIdWeight { get; init; } = 100;
    public int BirthDateWeight { get; init; } = 40;
    public int ExactNameWeight { get; init; } = 30;
    public int FuzzyNameWeight { get; init; } = 20;
    public int NationalityWeight { get; init; } = 10;
    public int ClubWeight { get; init; } = 15;
    public int ReviewThreshold { get; init; } = 70;

    public PlayerMatchResult ScoreKnownIdentity(ExternalPlayer apiPlayer, PlayerIdentity identity)
    {
        var factors = new List<MatchFactor>
        {
            new("external_id", ExternalIdWeight, $"{apiPlayer.Source} {apiPlayer.ExternalId} → FM {identity.FmPlayerShortId}")
        };
        return new PlayerMatchResult(
            apiPlayer.Source,
            apiPlayer.ExternalId,
            apiPlayer.Name,
            identity.FmPlayerShortId,
            ExternalIdWeight,
            MatchStatus.ReviewRequired,
            factors);
    }

    public PlayerMatchResult ScoreNames(string source, string apiName, string? fmName, long? fmId, bool sameClub, bool sameNationality)
    {
        var factors = new List<MatchFactor>();
        var score = 0;
        var apiNorm = NameNormalizer.Normalize(apiName);
        var fmNorm = NameNormalizer.Normalize(fmName);

        if (apiNorm.Length > 0 && apiNorm == fmNorm)
        {
            score += ExactNameWeight;
            factors.Add(new MatchFactor("name_exact", ExactNameWeight, apiNorm));
        }
        else if (SharesSurname(apiNorm, fmNorm))
        {
            score += FuzzyNameWeight;
            factors.Add(new MatchFactor("name_fuzzy", FuzzyNameWeight, $"{apiNorm} ~ {fmNorm}"));
        }

        if (sameNationality)
        {
            score += NationalityWeight;
            factors.Add(new MatchFactor("nationality", NationalityWeight, "match"));
        }

        if (sameClub)
        {
            score += ClubWeight;
            factors.Add(new MatchFactor("club", ClubWeight, "match"));
        }

        var status = score >= ReviewThreshold && fmId is not null
            ? MatchStatus.ReviewRequired
            : MatchStatus.NoMatch;

        return new PlayerMatchResult(source, "", apiName, fmId, score, status, factors);
    }

    private static bool SharesSurname(string left, string right)
    {
        var leftTokens = left.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rightTokens = right.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (leftTokens.Length == 0 || rightTokens.Length == 0)
            return false;
        return string.Equals(leftTokens[^1], rightTokens[^1], StringComparison.Ordinal);
    }
}
