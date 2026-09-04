using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed record ScoredCandidate(
    FmPlayer Player,
    int Score,
    MatchStatus Status,
    IReadOnlyList<MatchFactor> Factors);

public sealed class MatchScorer
{
    public int ExternalIdWeight { get; init; } = 100;
    public int BirthDateWeight { get; init; } = 40;
    public int ExactNameWeight { get; init; } = 30;
    public int FuzzyNameWeight { get; init; } = 20;
    public int NationalityWeight { get; init; } = 10;
    public int ClubWeight { get; init; } = 15;
    public int MinReviewScore { get; init; } = 50;
    public int CloseCandidateDelta { get; init; } = 8;

    public static MatchScorer FromOptions(MatchingOptions options) => new()
    {
        ExternalIdWeight = options.ExternalIdWeight,
        BirthDateWeight = options.BirthDateWeight,
        ExactNameWeight = options.ExactNameWeight,
        FuzzyNameWeight = options.FuzzyNameWeight,
        NationalityWeight = options.NationalityWeight,
        ClubWeight = options.ClubWeight,
        MinReviewScore = options.MinReviewScore,
        CloseCandidateDelta = options.CloseCandidateDelta
    };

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

    public ScoredCandidate ScorePlayer(ExternalPlayer apiPlayer, FmPlayer fm, bool sameClub)
    {
        var factors = new List<MatchFactor>();
        var score = 0;
        var apiNorm = NameNormalizer.Normalize(apiPlayer.Name);
        var fmNorm = NameNormalizer.Normalize(fm.Name);

        if (apiPlayer.BirthDate is { } birth && fm.BirthDate == birth)
        {
            score += BirthDateWeight;
            factors.Add(new MatchFactor("birth", BirthDateWeight, birth.ToString("yyyy-MM-dd")));
        }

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

        var apiNation = NameNormalizer.Normalize(apiPlayer.Nationality);
        var fmNation = NameNormalizer.Normalize(fm.Nationality);
        if (apiNation.Length > 0 && apiNation == fmNation)
        {
            score += NationalityWeight;
            factors.Add(new MatchFactor("nationality", NationalityWeight, apiNation));
        }

        if (sameClub)
        {
            score += ClubWeight;
            factors.Add(new MatchFactor("club", ClubWeight, "clube atual ou do movimento"));
        }

        var status = score >= MinReviewScore
            ? MatchStatus.ReviewRequired
            : MatchStatus.NoMatch;

        return new ScoredCandidate(fm, score, status, factors);
    }

    public PlayerMatchResult Select(ExternalPlayer apiPlayer, IReadOnlyList<ScoredCandidate> scored)
    {
        var eligible = scored
            .Where(x => x.Score >= MinReviewScore)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Player.ShortId)
            .ToList();

        if (eligible.Count == 0)
        {
            var best = scored.Count == 0 ? 0 : scored.Max(x => x.Score);
            var detail = scored.Count == 0
                ? "Sem candidatos no bloco (nascimento, nome exacto ou clube)."
                : $"Melhor score {best} abaixo do mínimo {MinReviewScore}.";
            return new PlayerMatchResult(
                apiPlayer.Source,
                apiPlayer.ExternalId,
                apiPlayer.Name,
                null,
                best,
                MatchStatus.NoMatch,
                [new MatchFactor("block", 0, detail)]);
        }

        var top = eligible[0];
        var close = eligible.Where(x => top.Score - x.Score <= CloseCandidateDelta).ToList();
        var factors = new List<MatchFactor>(top.Factors);
        if (close.Count > 1)
            factors.Add(new MatchFactor("tie", 0, $"{close.Count} candidatos a ≤{CloseCandidateDelta} pontos."));

        return new PlayerMatchResult(
            apiPlayer.Source,
            apiPlayer.ExternalId,
            apiPlayer.Name,
            top.Player.ShortId,
            top.Score,
            MatchStatus.ReviewRequired,
            factors);
    }

    public IReadOnlyList<MatchCandidate> CloseCandidates(IReadOnlyList<ScoredCandidate> scored)
    {
        var eligible = scored
            .Where(x => x.Score >= MinReviewScore)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Player.ShortId)
            .ToList();
        if (eligible.Count == 0)
            return [];

        var top = eligible[0].Score;
        return eligible
            .Where(x => top - x.Score <= CloseCandidateDelta)
            .Select(x => new MatchCandidate(x.Player.ShortId, x.Player.Name, x.Score, x.Factors))
            .ToList();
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
