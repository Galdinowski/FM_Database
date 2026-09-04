using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class ChangeSetValidator : IChangeSetValidator
{
    public ChangeSetValidation Validate(IReadOnlyList<PlayerMatch> matches)
    {
        var changes = new List<ClubChange>();
        var issues = new List<ChangeSetIssue>();
        var seenPlayers = new HashSet<long>();

        foreach (var match in matches.OrderByDescending(m => m.TransferDate).ThenBy(m => m.MatchKey, StringComparer.Ordinal))
        {
            if (match.Status != MatchStatus.Confirmed)
            {
                issues.Add(new ChangeSetIssue(match.MatchKey, "Match não confirmado."));
                continue;
            }

            if (match.FmPlayerShortId is null or <= 0)
            {
                issues.Add(new ChangeSetIssue(match.MatchKey, "Sem Unique ID do FM."));
                continue;
            }

            if (match.FromFmShortId is null || match.ToFmShortId is null)
            {
                issues.Add(new ChangeSetIssue(match.MatchKey, "Clubes FM não resolvidos."));
                continue;
            }

            if (match.FromFmShortId == match.ToFmShortId)
            {
                issues.Add(new ChangeSetIssue(match.MatchKey, "Origem e destino são o mesmo clube."));
                continue;
            }

            if (!seenPlayers.Add(match.FmPlayerShortId.Value))
            {
                issues.Add(new ChangeSetIssue(match.MatchKey, $"Jogador {match.FmPlayerShortId} já está no changeset (movimento mais recente ganha)."));
                continue;
            }

            changes.Add(new ClubChange(
                FmId.FromShort(match.FmPlayerShortId.Value),
                FmId.FromShort(match.FromFmShortId.Value),
                FmId.FromShort(match.ToFmShortId.Value)));
        }

        return new ChangeSetValidation(changes, issues);
    }
}
