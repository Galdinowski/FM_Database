using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Tests;

public class TransferPortraitTests
{
    private static readonly DateOnly From = new(2026, 8, 1);
    private static readonly DateOnly To = new(2026, 9, 11);

    [Fact]
    public void Confirmed_move_inside_the_period_is_the_club_line()
    {
        var transfer = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "wolves", "Wolverhampton", "sp", "São Paulo", "Empréstimo");
        var match = Confirmed(transfer, player: 42, from: 300, to: 337);

        var portrait = TransferPortrait.Build(From, To, [transfer], [match]);

        portrait.Changes.Should().ContainSingle();
        portrait.Changes[0].ToClub.ShortId.Should().Be(337);
        portrait.Lines.Should().ContainSingle(line => line.InXml && line.Status == PortraitStatus.InXml);
    }

    [Fact]
    public void Stored_confirm_missing_from_the_response_still_enters_when_its_date_is_inside()
    {
        var older = Transfer("10", "Pedro Lima", new DateOnly(2026, 8, 2), "a", "A", "wolves", "Wolverhampton");
        var newer = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "wolves", "Wolverhampton", "sp", "São Paulo");
        var matches = new[]
        {
            Confirmed(older, player: 42, from: 1, to: 300),
            Confirmed(newer, player: 42, from: 300, to: 337)
        };

        var portrait = TransferPortrait.Build(From, To, [older], matches);

        portrait.Changes.Should().ContainSingle();
        portrait.Changes[0].ToClub.ShortId.Should().Be(337);
        portrait.Lines.Should().Contain(line => line.Transfer.Date == older.Date && line.Status == PortraitStatus.Older);
    }

    [Fact]
    public void Newer_pending_inside_the_period_omits_the_player()
    {
        var sale = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "wolves", "Wolverhampton", "sp", "São Paulo");
        var loan = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 10), "sp", "São Paulo", "gv", "Gil Vicente", "Empréstimo");

        var portrait = TransferPortrait.Build(From, To, [sale, loan],
        [
            Confirmed(sale, player: 42, from: 300, to: 337),
            Review(loan)
        ]);

        portrait.Changes.Should().BeEmpty();
        portrait.Lines.Should().Contain(line => line.Transfer.Date == sale.Date && line.Status == PortraitStatus.Omitted);
        portrait.Lines.Should().Contain(line => line.Transfer.Date == loan.Date && line.Status == PortraitStatus.Review);
    }

    [Fact]
    public void Pending_outside_the_period_does_not_remove_the_player()
    {
        var sale = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "wolves", "Wolverhampton", "sp", "São Paulo");
        var later = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 20), "sp", "São Paulo", "gv", "Gil Vicente");

        var portrait = TransferPortrait.Build(From, To, [sale],
        [
            Confirmed(sale, player: 42, from: 300, to: 337),
            Review(later)
        ]);

        portrait.Changes.Should().ContainSingle();
        portrait.Lines.Should().ContainSingle();
    }

    [Fact]
    public void Rejected_newer_move_does_not_remove_the_confirmed_club()
    {
        var sale = Transfer("10", "Pedro Lima", new DateOnly(2026, 8, 2), "a", "A", "b", "B");
        var rejected = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "b", "B", "c", "C");

        var portrait = TransferPortrait.Build(From, To, [sale, rejected],
        [
            Confirmed(sale, player: 42, from: 1, to: 2),
            Review(rejected) with { Status = MatchStatus.Rejected }
        ]);

        portrait.Changes.Should().ContainSingle();
        portrait.Changes[0].ToClub.ShortId.Should().Be(2);
    }

    [Fact]
    public void Latest_confirmed_club_inside_the_period_wins()
    {
        var first = Transfer("10", "Pedro Lima", new DateOnly(2026, 8, 2), "a", "A", "b", "B");
        var second = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "b", "B", "c", "C", "Empréstimo");

        var portrait = TransferPortrait.Build(From, To, [first, second],
        [
            Confirmed(first, player: 42, from: 1, to: 2),
            Confirmed(second, player: 42, from: 2, to: 3)
        ]);

        portrait.Changes.Should().ContainSingle();
        portrait.Changes[0].ToClub.ShortId.Should().Be(3);
        portrait.Changes[0].FromClub.ShortId.Should().Be(2);
    }

    [Fact]
    public void Same_club_and_missing_uid_stay_on_the_list_and_out_of_the_file()
    {
        var same = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "sp", "São Paulo", "sp", "São Paulo");
        var noUid = Transfer("11", "Luan", new DateOnly(2026, 9, 2), "sp", "São Paulo", "x", "Santos");
        var sameMatch = Confirmed(same, player: 42, from: 337, to: 337);
        var uidMatch = Confirmed(noUid, player: 0, from: 337, to: 80);

        var portrait = TransferPortrait.Build(From, To, [same, noUid], [sameMatch, uidMatch]);

        portrait.Changes.Should().BeEmpty();
        portrait.Lines.Should().Contain(line => line.Status == PortraitStatus.SameClub);
        portrait.Lines.Should().Contain(line => line.Status == PortraitStatus.NoUid);
    }

    [Fact]
    public void Period_longer_than_one_year_is_rejected()
    {
        var act = () => TransferPortrait.EnsurePeriod(new DateOnly(2025, 1, 1), new DateOnly(2026, 1, 2));
        act.Should().Throw<InvalidOperationException>().WithMessage("*365*");
    }

    private static ExternalTransfer Transfer(
        string playerId,
        string name,
        DateOnly date,
        string fromId,
        string fromName,
        string toId,
        string toName,
        string? type = "Venda") =>
        new(
            FootballSources.Bzzoiro,
            playerId,
            name,
            date,
            type,
            new ExternalClub(FootballSources.Bzzoiro, fromId, fromName),
            new ExternalClub(FootballSources.Bzzoiro, toId, toName),
            LeagueName: "Brasileirão");

    private static PlayerMatch Confirmed(ExternalTransfer transfer, long player, long from, long to) =>
        Match(transfer, MatchStatus.Confirmed, player, from, to);

    private static PlayerMatch Review(ExternalTransfer transfer) =>
        Match(transfer, MatchStatus.ReviewRequired, null, null, null);

    private static PlayerMatch Match(
        ExternalTransfer transfer,
        MatchStatus status,
        long? player,
        long? from,
        long? to) =>
        new(
            PlayerMatchKey.Create(transfer.Source, transfer.PlayerExternalId, transfer.Date, transfer.From?.ExternalId, transfer.To?.ExternalId),
            transfer.Source,
            transfer.PlayerExternalId,
            transfer.PlayerName,
            transfer.Date,
            transfer.Type,
            transfer.From?.ExternalId,
            transfer.From?.Name,
            transfer.To?.ExternalId,
            transfer.To?.Name,
            from,
            transfer.From?.Name,
            to,
            transfer.To?.Name,
            player,
            transfer.PlayerName,
            0,
            status,
            [],
            [],
            null,
            null,
            "window",
            "2026-08-01:2026-09-11",
            DateTimeOffset.UtcNow);
}
