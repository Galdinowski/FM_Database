using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using FmMarketUpdater.Core.Infrastructure.Mapping;

namespace FmMarketUpdater.Core.Tests;

public class FmIdTests
{
    [Fact]
    public void ManchesterCity_LongId_MatchesKolomuaniXml()
    {
        var id = FmId.FromShort(679);
        id.LongId.Should().Be(2916282794663);
        FmId.FromLong(2916282794663).ShortId.Should().Be(679);
    }

    [Fact]
    public void ParisSaintGermain_LongId_MatchesKolomuaniXml()
    {
        FmId.FromLong(3728031613796).ShortId.Should().Be(868);
    }

    [Fact]
    public void FromRaw_TreatsFermatMultipleAsLongId()
    {
        var id = FmId.FromRaw(2916282794663);
        id.ShortId.Should().Be(679);
        id.LongId.Should().Be(2916282794663);
    }

    [Fact]
    public void FromRaw_TreatsSmallValueAsShortId()
    {
        FmId.FromRaw(679).LongId.Should().Be(2916282794663);
    }

    [Fact]
    public void FromShort_RejectsNegative()
    {
        var act = () => FmId.FromShort(-1);
        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("shortId");
    }

    [Fact]
    public void FromLong_RejectsNonFermatValue()
    {
        var act = () => FmId.FromLong(100);
        act.Should().Throw<ArgumentException>().WithParameterName("longId");
    }

    [Fact]
    public void TryFromRaw_ReturnsFalseForNegative()
    {
        FmId.TryFromRaw(-3, out var id).Should().BeFalse();
        id.ShortId.Should().Be(0);
        id.LongId.Should().Be(0);
    }
}

public class NameNormalizerTests
{
    [Theory]
    [InlineData("Manchester City (men)", "manchester city")]
    [InlineData("João Silva", "joao silva")]
    [InlineData("Paris Saint-Germain", "paris saint germain")]
    [InlineData("Vinícius Júnior", "vinicius junior")]
    [InlineData("Kylian Mbappé", "kylian mbappe")]
    public void Normalize_StripsGenderAccentsAndPunctuation(string input, string expected)
    {
        NameNormalizer.Normalize(input).Should().Be(expected);
    }

    [Fact]
    public void Normalize_EmptyOrNull_IsEmpty()
    {
        NameNormalizer.Normalize(null).Should().BeEmpty();
        NameNormalizer.Normalize("   ").Should().BeEmpty();
    }

    [Fact]
    public void Tokens_SplitsNormalizedName()
    {
        NameNormalizer.Tokens("Paris Saint-Germain").Should().Equal("paris", "saint", "germain");
        NameNormalizer.Tokens(null).Should().BeEmpty();
    }
}

public class ClubCatalogTests
{
    [Fact]
    public void Resolve_ManchesterCity_FromApiFootballName()
    {
        var hit = LoadClubs().Resolve("Manchester City");
        hit.Should().NotBeNull();
        hit!.Id.ShortId.Should().Be(679);
        hit.Id.LongId.Should().Be(2916282794663);
    }

    [Fact]
    public void Resolve_ParisSaintGermain()
    {
        var clubs = LoadClubs();
        var hit = clubs.Resolve("Paris Saint Germain") ?? clubs.Resolve("Paris Saint-Germain");
        hit.Should().NotBeNull();
        hit!.Id.ShortId.Should().Be(868);
    }

    [Fact]
    public void ResolveByShortId_FindsCity()
    {
        LoadClubs().ResolveByShortId(679)!.Name.Should().Contain("Manchester City");
    }

    [Fact]
    public void Resolve_ChelseaWomen_UsesWomenMappingUniqueId()
    {
        var clubs = LoadClubs();
        var women = clubs.Resolve("Chelsea (women)");
        var men = clubs.Resolve("Chelsea");
        women.Should().NotBeNull();
        men.Should().NotBeNull();
        women!.GenderTag.Should().Be("women");
        women.Id.LongId.Should().Be(8590363536678918687);
        men!.GenderTag.Should().Be("men");
        men.Id.LongId.Should().Be(2705829397110);
        men.Id.LongId.Should().NotBe(women.Id.LongId);
    }

    [Fact]
    public void MappingUniqueIds_SurviveShortIdRoundTrip()
    {
        var clubs = LoadClubs();
        foreach (var name in new[]
                 {
                     "Manchester City",
                     "Paris Saint-Germain",
                     "Al-Hilal Saudi Football Club",
                     "Chelsea (women)"
                 })
        {
            var club = clubs.Resolve(name);
            club.Should().NotBeNull(name);
            var rebuilt = FmId.FromShort(club!.Id.ShortId);
            rebuilt.LongId.Should().Be(club.Id.LongId, name);
            FmId.FromRaw(club.Id.LongId).ShortId.Should().Be(club.Id.ShortId, name);
        }
    }

    internal static IClubCatalog LoadClubs()
    {
        var dir = JsonNameMapCatalog.ResolveMappingDirectory();
        return new JsonNameMapCatalog("club", Path.Combine(dir, "club.json"));
    }
}

public class EditorXmlExporterTests
{
    [Fact]
    public void Export_KolomuaniShape_ContainsPlayerAndClubs()
    {
        var xml = new EditorXmlExporter().ExportClubChanges(
            [
                new ClubChange(
                    FmId.FromShort(48043873),
                    FmId.FromShort(868),
                    FmId.FromShort(679))
            ],
            new DateTimeOffset(2026, 9, 1, 21, 30, 0, TimeSpan.FromHours(-3)));

        xml.Should().Contain("206346863356221281")
            .And.Contain("2916282794663")
            .And.Contain("value=\"679\"")
            .And.Contain("3728031613796")
            .And.Contain("1348695145")
            .And.Contain("orvs\" value=\"2620\"")
            .And.NotContain("db_changes\"/>");

        xml.Should().Contain("""
			<record id="new_value">
				<large id="Ttea" value="2916282794663"/>
				<integer id="DBID" value="679"/>
			</record>
""");
        xml.Should().Contain("""
			<record id="odvl">
				<large id="Ttea" value="3728031613796"/>
			</record>
""");
        xml.Should().NotContain("<integer id=\"DBID\" value=\"868\"/>");
        xml.Should().NotContain("1348691320");
        xml.Should().NotContain("1348695911");
    }

    [Fact]
    public void Export_WritesContractExpiryAndWeeklyWageWhenPresent()
    {
        var xml = new EditorXmlExporter().ExportClubChanges(
            [
                new ClubChange(
                    FmId.FromShort(48043873),
                    FmId.FromShort(868),
                    FmId.FromShort(679),
                    new DateOnly(2028, 6, 30),
                    194700)
            ],
            new DateTimeOffset(2026, 9, 1, 21, 30, 0, TimeSpan.FromHours(-3)));

        xml.Should().Contain("1348695145");
        xml.Should().Contain("1348691320");
        xml.Should().Contain("<date id=\"new_value\" day=\"30\" month=\"6\" year=\"2028\"/>");
        xml.Should().Contain("<date id=\"odvl\" day=\"1\" month=\"1\" year=\"1900\" time=\"0\"/>");
        xml.Should().Contain("1348695911");
        xml.Should().Contain("<string id=\"new_value\" value=\"194700\"/>");
    }

    [Fact]
    public void Export_TteaIsClubJsonUniqueId_DbIdIsShort()
    {
        var clubs = ClubCatalogTests.LoadClubs();
        var from = clubs.Resolve("Paris Saint-Germain") ?? clubs.Resolve("Paris Saint Germain");
        var to = clubs.Resolve("Al-Hilal Saudi Football Club");
        var women = clubs.Resolve("Chelsea (women)");
        from.Should().NotBeNull();
        to.Should().NotBeNull();
        women.Should().NotBeNull();

        to!.Id.LongId.Should().Be(441745976431044);
        women!.Id.LongId.Should().Be(8590363536678918687);

        var xml = new EditorXmlExporter().ExportClubChanges(
            [
                new ClubChange(FmId.FromShort(48043873), from!.Id, to.Id),
                new ClubChange(FmId.FromShort(11), from.Id, women.Id)
            ],
            new DateTimeOffset(2026, 9, 1, 21, 30, 0, TimeSpan.FromHours(-3)));

        xml.Should().Contain("<large id=\"Ttea\" value=\"441745976431044\"/>")
            .And.Contain($"<integer id=\"DBID\" value=\"{to.Id.ShortId}\"/>")
            .And.Contain("<large id=\"Ttea\" value=\"8590363536678918687\"/>")
            .And.Contain($"<integer id=\"DBID\" value=\"{women.Id.ShortId}\"/>")
            .And.Contain("<large id=\"Ttea\" value=\"3728031613796\"/>");
    }

    [Fact]
    public void Export_ConfirmedMatch_UsesMappingUniqueIdNotStoredShort()
    {
        var clubs = ClubCatalogTests.LoadClubs();
        var from = clubs.Resolve("Paris Saint-Germain") ?? clubs.Resolve("Paris Saint Germain");
        var to = clubs.Resolve("Manchester City");
        var match = new PlayerMatch(
            "k",
            FootballSources.Bzzoiro,
            "1",
            "P",
            new DateOnly(2026, 9, 1),
            "Transfer",
            "1",
            from!.Name,
            "2",
            to!.Name,
            from.Id.ShortId,
            from.Name,
            to.Id.ShortId,
            to.Name,
            48043873,
            "P",
            100,
            MatchStatus.Confirmed,
            [],
            [],
            null,
            null,
            "team",
            "50",
            DateTimeOffset.UtcNow);

        var xml = new ChangeSetValidator().Validate([match]).Changes;
        xml.Should().ContainSingle();
        xml[0].FromClub.LongId.Should().Be(from.Id.LongId);
        xml[0].ToClub.LongId.Should().Be(to.Id.LongId);

        var document = new EditorXmlExporter().ExportClubChanges(xml, DateTimeOffset.Now);
        document.Should().Contain($"<large id=\"Ttea\" value=\"{to.Id.LongId}\"/>")
            .And.Contain($"<integer id=\"DBID\" value=\"{to.Id.ShortId}\"/>")
            .And.Contain($"<large id=\"Ttea\" value=\"{from.Id.LongId}\"/>");
    }

    [Fact]
    public void Export_EmptyList_Throws()
    {
        var act = () => new EditorXmlExporter().ExportClubChanges([], DateTimeOffset.UtcNow);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Export_SameClub_Throws()
    {
        var act = () => new EditorXmlExporter().ExportClubChanges(
            [new ClubChange(FmId.FromShort(1), FmId.FromShort(679), FmId.FromShort(679))],
            DateTimeOffset.UtcNow);
        act.Should().Throw<InvalidOperationException>().WithMessage("*same*");
    }
}
