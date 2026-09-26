using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Core.Tests;

public class EditorSquadTests
{
    [Fact]
    public void Senior_team_is_the_principal_squad()
    {
        var squad = EditorSquads.Classify("São Paulo", "Brasileirão Série A", false);
        squad.Kind.Should().Be(EditorSquads.Senior);
        squad.Label.Should().Be("Principal");
    }

    [Theory]
    [InlineData("Arsenal Women", "", false, "Feminino")]
    [InlineData("São Paulo", "FA Women's Super League", false, "Feminino")]
    [InlineData("São Paulo (W)", "", false, "Feminino")]
    [InlineData("Corinthians", "", true, "Feminino")]
    public void Women_marker_opens_a_feminine_squad(string club, string competition, bool female, string label)
    {
        EditorSquads.Classify(club, competition, female).Should().Be(new EditorSquads.Classified(EditorSquads.Women, label, 10));
    }

    [Fact]
    public void Women_youth_keeps_the_age_in_the_label()
    {
        var squad = EditorSquads.Classify("Arsenal Women", "Women's U19 League", false);
        squad.Kind.Should().Be(EditorSquads.Women);
        squad.Label.Should().Be("Feminino Sub-19");
    }

    [Theory]
    [InlineData("São Paulo", "Brasileirão Sub-20", "Sub-20")]
    [InlineData("São Paulo", "U18 Premier League", "Sub-18")]
    [InlineData("São Paulo", "Under 19s", "Sub-19")]
    [InlineData("São Paulo", "Youth Alliance", "Base")]
    public void Youth_competitions_become_base_squads(string club, string competition, string label)
    {
        var squad = EditorSquads.Classify(club, competition, false);
        squad.Kind.Should().Be(EditorSquads.Youth);
        squad.Label.Should().Be(label);
    }

    [Theory]
    [InlineData("Barcelona B", "", "Time B", EditorSquads.Reserve)]
    [InlineData("Barcelona", "Reserve League", "Reservas", EditorSquads.Reserve)]
    [InlineData("Barcelona C", "", "Time C", EditorSquads.Third)]
    [InlineData("Barcelona", "Time C", "Time C", EditorSquads.Third)]
    public void Reserve_and_c_teams_stay_separate(string club, string competition, string label, string kind)
    {
        var squad = EditorSquads.Classify(club, competition, false);
        squad.Kind.Should().Be(kind);
        squad.Label.Should().Be(label);
    }

    [Fact]
    public void Serie_c_is_a_senior_league_not_a_c_team()
    {
        EditorSquads.Classify("Náutico", "Série C", false).Kind.Should().Be(EditorSquads.Senior);
    }

    [Fact]
    public void Extra_senior_teams_keep_their_competition_name()
    {
        var squads = EditorSquads.Arrange(
        [
            new EditorSquads.Input(1, 8000, "Arsenal", "Premier League", false),
            new EditorSquads.Input(2, 4000, "Arsenal", "Premier League 2", false)
        ]);

        squads.Select(item => item.Label).Should().Equal("Principal", "Premier League 2");
        squads[0].Kind.Should().Be(EditorSquads.Senior);
        squads[1].Kind.Should().Be(EditorSquads.Other);
    }

    [Fact]
    public void Same_label_gets_a_number_on_the_lower_reputation_team()
    {
        var squads = EditorSquads.Arrange(
        [
            new EditorSquads.Input(1, 3000, "São Paulo", "Sub-20 A", false),
            new EditorSquads.Input(2, 2000, "São Paulo", "Sub-20 B", false)
        ]);

        squads.Select(item => item.Label).Should().Equal("Sub-20", "Sub-20 2");
    }

    [Fact]
    public void Women_reserve_and_youth_share_the_club_stem()
    {
        EditorSquads.Stem("São Paulo").Should().Be("sao paulo");
        EditorSquads.Stem("São Paulo Feminino").Should().Be("sao paulo");
        EditorSquads.Stem("São Paulo (W)").Should().Be("sao paulo");
        EditorSquads.Stem("Barcelona B").Should().Be("barcelona");
        EditorSquads.Stem("Barcelona C").Should().Be("barcelona");
        EditorSquads.Stem("Barcelona U19").Should().Be("barcelona");
        EditorSquads.Stem("Sporting CP").Should().Be("sporting cp");
    }
}
