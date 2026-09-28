using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Infrastructure.FmXml;

/// <summary>
/// Writes PGE import XML in the shape produced by FM26 Editor (exemploKolomuani.xml)
/// and documented by FMME template_fm_export.xml + person.yaml club property.
/// </summary>
public sealed class EditorXmlExporter : IEditorXmlExporter
{
    public string ExportClubChanges(IReadOnlyList<ClubChange> changes, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0)
            throw new ArgumentException("No club changes to export.", nameof(changes));

        var local = generatedAt.ToLocalTime();
        var time = local.ToString("HHmm", CultureInfo.InvariantCulture);
        var xml = new StringBuilder(512 * changes.Count);
        xml.AppendLine("<record>");
        xml.AppendLine("\t<list id=\"verf\"/>");
        xml.AppendLine("\t<list id=\"db_changes\">");
        foreach (var change in changes)
        {
            if (!change.ReleaseContract && change.FromClub.ShortId == change.ToClub.ShortId)
                throw new InvalidOperationException($"Player {change.Player.ShortId} from/to club are the same ({change.ToClub.ShortId}).");

            xml.AppendLine("\t\t<record>");
            xml.AppendLine($"\t\t\t<integer id=\"database_table_type\" value=\"{FmEditorConstants.PersonTableType}\"/>");
            xml.AppendLine($"\t\t\t<large id=\"db_unique_id\" value=\"{change.Player.LongId}\"/>");
            xml.AppendLine($"\t\t\t<unsigned id=\"property\" value=\"{FmEditorConstants.ClubPropertyId}\"/>");
            xml.AppendLine("\t\t\t<record id=\"new_value\">");
            if (change.ReleaseContract)
                xml.AppendLine("\t\t\t\t<integer id=\"DBID\" value=\"-1\"/>"); // None: rescinde o contrato e deixa o jogador sem clube
            else
            {
                xml.AppendLine($"\t\t\t\t<large id=\"Ttea\" value=\"{change.ToClub.LongId}\"/>");
                xml.AppendLine($"\t\t\t\t<integer id=\"DBID\" value=\"{change.ToClub.ShortId}\"/>");
            }

            xml.AppendLine("\t\t\t</record>");
            xml.AppendLine($"\t\t\t<integer id=\"version\" value=\"{FmEditorConstants.XmlVersion}\"/>");
            xml.AppendLine($"\t\t\t<integer id=\"db_random_id\" value=\"{DeterministicRandomId(change, local)}\"/>");
            xml.AppendLine("\t\t\t<record id=\"odvl\">");
            xml.AppendLine($"\t\t\t\t<large id=\"Ttea\" value=\"{change.FromClub.LongId}\"/>");
            xml.AppendLine("\t\t\t</record>");
            xml.AppendLine("\t\t</record>");
            if (change.ReleaseContract)
                continue;
            AppendContract(xml, change, local);
            AppendWage(xml, change, local);
        }

        xml.AppendLine("\t</list>");
        xml.AppendLine("\t<integer id=\"EDvb\" value=\"1\"/>");
        xml.AppendLine("\t<string id=\"EDfb\" value=\"\"/>");
        xml.AppendLine("\t<integer id=\"XSvC\" value=\"1\"/>");
        xml.AppendLine($"\t<string id=\"EdBr\" value=\"{FmEditorConstants.EditorBranch}\"/>");
        xml.AppendLine($"\t<date id=\"EdDt\" day=\"{local.Day}\" month=\"{local.Month}\" year=\"{local.Year}\" time=\"{time}\"/>");
        xml.AppendLine($"\t<integer id=\"version\" value=\"{FmEditorConstants.XmlVersion}\"/>");
        xml.AppendLine($"\t<integer id=\"rule_group_version\" value=\"{FmEditorConstants.RuleGroupVersion}\"/>");
        xml.AppendLine("\t<boolean id=\"beta\" value=\"false\"/>");
        xml.AppendLine($"\t<string id=\"orvs\" value=\"{FmEditorConstants.Orvs}\"/>");
        xml.AppendLine($"\t<string id=\"svvs\" value=\"{FmEditorConstants.Svvs}\"/>");
        xml.AppendLine("</record>");
        return xml.ToString();
    }

    private static void AppendContract(StringBuilder xml, ClubChange change, DateTimeOffset local)
    {
        if (change.ContractExpires is not { } expires)
            return;

        AppendScalarStart(xml, change, FmEditorConstants.ContractExpiresPropertyId);
        xml.AppendLine($"\t\t\t<date id=\"new_value\" day=\"{expires.Day}\" month=\"{expires.Month}\" year=\"{expires.Year}\"/>");
        AppendScalarEnd(xml, change, local, FmEditorConstants.ContractExpiresPropertyId, "\t\t\t<date id=\"odvl\" day=\"1\" month=\"1\" year=\"1900\" time=\"0\"/>");
    }

    private static void AppendWage(StringBuilder xml, ClubChange change, DateTimeOffset local)
    {
        if (change.WeeklyWage is not > 0)
            return;

        AppendScalarStart(xml, change, FmEditorConstants.WagePropertyId);
        xml.AppendLine($"\t\t\t<string id=\"new_value\" value=\"{change.WeeklyWage.Value.ToString(CultureInfo.InvariantCulture)}\"/>");
        AppendScalarEnd(xml, change, local, FmEditorConstants.WagePropertyId, odvl: null);
    }

    private static void AppendScalarStart(StringBuilder xml, ClubChange change, uint property)
    {
        xml.AppendLine("\t\t<record>");
        xml.AppendLine($"\t\t\t<integer id=\"database_table_type\" value=\"{FmEditorConstants.PersonTableType}\"/>");
        xml.AppendLine($"\t\t\t<large id=\"db_unique_id\" value=\"{change.Player.LongId}\"/>");
        xml.AppendLine($"\t\t\t<unsigned id=\"property\" value=\"{property}\"/>");
    }

    private static void AppendScalarEnd(StringBuilder xml, ClubChange change, DateTimeOffset local, uint property, string? odvl)
    {
        xml.AppendLine($"\t\t\t<integer id=\"version\" value=\"{FmEditorConstants.XmlVersion}\"/>");
        xml.AppendLine($"\t\t\t<integer id=\"db_random_id\" value=\"{DeterministicRandomId(change, local, property)}\"/>");
        if (odvl is not null)
            xml.AppendLine(odvl);
        xml.AppendLine("\t\t</record>");
    }

    internal static int DeterministicRandomId(ClubChange change, DateTimeOffset generatedAt) =>
        DeterministicRandomId(change, generatedAt, FmEditorConstants.ClubPropertyId);

    internal static int DeterministicRandomId(ClubChange change, DateTimeOffset generatedAt, uint property)
    {
        var material = property == FmEditorConstants.ClubPropertyId
            ? $"{change.Player.LongId}:{change.FromClub.LongId}:{(change.ReleaseContract ? "release" : change.ToClub.LongId)}:{generatedAt:yyyyMMdd}"
            : $"{change.Player.LongId}:{property}:{generatedAt:yyyyMMdd}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        var value = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(0, 4)) & 0x7fffffff;
        return value == 0 ? 1 : value;
    }
}
