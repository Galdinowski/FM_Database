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
        Assert.Equal(2916282794663, id.LongId);
        Assert.Equal(679, FmId.FromLong(2916282794663).ShortId);
    }

    [Fact]
    public void ParisSaintGermain_LongId_MatchesKolomuaniXml()
    {
        Assert.Equal(868, FmId.FromLong(3728031613796).ShortId);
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
        Assert.Equal(expected, NameNormalizer.Normalize(input));
    }
}

public class ClubCatalogTests
{
    [Fact]
    public void Resolve_ManchesterCity_FromApiFootballName()
    {
        var clubs = LoadClubs();
        var hit = clubs.Resolve("Manchester City");
        Assert.NotNull(hit);
        Assert.Equal(679, hit.Id.ShortId);
        Assert.Equal(2916282794663, hit.Id.LongId);
    }

    [Fact]
    public void Resolve_ParisSaintGermain()
    {
        var clubs = LoadClubs();
        var hit = clubs.Resolve("Paris Saint Germain") ?? clubs.Resolve("Paris Saint-Germain");
        Assert.NotNull(hit);
        Assert.Equal(868, hit.Id.ShortId);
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
        var exporter = new EditorXmlExporter();
        var xml = exporter.ExportClubChanges(
            [
                new ClubChange(
                    FmId.FromShort(48043873),
                    FmId.FromShort(868),
                    FmId.FromShort(679))
            ],
            new DateTimeOffset(2026, 9, 1, 21, 30, 0, TimeSpan.FromHours(-3)));

        Assert.Contains("206346863356221281", xml);
        Assert.Contains("2916282794663", xml);
        Assert.Contains("value=\"679\"", xml);
        Assert.Contains("3728031613796", xml);
        Assert.Contains("1348695145", xml);
        Assert.Contains("orvs\" value=\"2620\"", xml);
        Assert.DoesNotContain("db_changes\"/>", xml);
    }
}
