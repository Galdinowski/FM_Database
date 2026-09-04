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

    private static IClubCatalog LoadClubs()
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
