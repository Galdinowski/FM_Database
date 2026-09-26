using System.Globalization;
using System.Net;
using System.Text;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Infrastructure.FootballManager;

public static class GenieScoutFileParser
{
    public static readonly IReadOnlyList<string> SupportedExtensions = [".csv", ".txt", ".html", ".htm"];

    public static string DetectFormat(string? fileName, string? contentType, ReadOnlySpan<char> sample)
    {
        var sniff = Sniff(sample);
        if (sniff is not null)
            return sniff;

        var fromType = contentType?.ToLowerInvariant() ?? "";
        if (fromType.Contains("html", StringComparison.Ordinal))
            return "html";
        if (fromType.Contains("csv", StringComparison.Ordinal))
            return "csv";
        if (fromType.Contains("text/plain", StringComparison.Ordinal))
            return "txt";

        var ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        return ext switch
        {
            ".html" or ".htm" => "html",
            ".csv" => "csv",
            ".txt" => "txt",
            _ => throw new InvalidOperationException(
                "Formato de exportação não suportado. Formatos suportados: CSV, TXT, HTML.")
        };
    }

    public static IReadOnlyList<IncomingFmRecord> Parse(
        string text,
        FmEntityType entityType,
        string? fileName,
        string? contentType,
        int maxRecords)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("O ficheiro está vazio.");

        var format = DetectFormat(fileName, contentType, text.AsSpan(0, Math.Min(text.Length, 400)));
        var rows = format == "html" ? ReadHtmlTable(text) : ReadDelimited(text);
        if (rows.Count == 0)
            throw new InvalidOperationException("O ficheiro não contém linhas de dados.");

        var header = rows[0];
        var index = ColumnIndex.FromHeader(header, entityType);
        var records = new List<IncomingFmRecord>();
        for (var i = 1; i < rows.Count; i++)
        {
            if (records.Count >= maxRecords)
                throw new InvalidOperationException($"O ficheiro excede o máximo de {maxRecords} registos.");
            var row = rows[i];
            if (row.All(string.IsNullOrWhiteSpace))
                continue;
            var parsed = index.Read(row, entityType);
            if (parsed is not null)
                records.Add(parsed);
        }

        if (records.Count == 0)
            throw new InvalidOperationException("Nenhum registo com Unique ID do FM válido foi encontrado.");
        return records;
    }

    private static string? Sniff(ReadOnlySpan<char> sample)
    {
        var trimmed = sample.TrimStart();
        if (trimmed.StartsWith("<", StringComparison.Ordinal) &&
            (trimmed.Contains("<table", StringComparison.OrdinalIgnoreCase) ||
             trimmed.Contains("<html", StringComparison.OrdinalIgnoreCase)))
            return "html";
        return null;
    }

    private static IReadOnlyList<IReadOnlyList<string>> ReadDelimited(string text)
    {
        using var reader = new StringReader(text);
        var first = reader.ReadLine();
        while (first is not null && string.IsNullOrWhiteSpace(first))
            first = reader.ReadLine();
        if (first is null)
            return [];

        var delimiter = DetectDelimiter(first);
        var rows = new List<IReadOnlyList<string>> { SplitDelimited(first, delimiter) };
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            rows.Add(SplitDelimited(line, delimiter));
        }

        return rows;
    }

    private static char DetectDelimiter(string header)
    {
        var tabs = header.Count(ch => ch == '\t');
        var semis = header.Count(ch => ch == ';');
        var commas = header.Count(ch => ch == ',');
        if (tabs >= semis && tabs >= commas && tabs > 0)
            return '\t';
        if (semis > commas)
            return ';';
        return ',';
    }

    private static IReadOnlyList<string> SplitDelimited(string line, char delimiter)
    {
        var cells = new List<string>();
        var builder = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    builder.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (ch == delimiter && !quoted)
            {
                cells.Add(builder.ToString().Trim());
                builder.Clear();
            }
            else
            {
                builder.Append(ch);
            }
        }

        cells.Add(builder.ToString().Trim());
        return cells;
    }

    private static IReadOnlyList<IReadOnlyList<string>> ReadHtmlTable(string html)
    {
        var rows = new List<IReadOnlyList<string>>();
        var remaining = html.AsSpan();
        while (TryTakeTag(ref remaining, "tr", out var rowHtml))
        {
            var cells = new List<string>();
            ReadOnlySpan<char> row = rowHtml;
            while (TryTakeTag(ref row, "th", out var header) || TryTakeTag(ref row, "td", out header))
                cells.Add(StripTags(header).Trim());
            if (cells.Count > 0)
                rows.Add(cells);
        }

        return rows;
    }

    private static bool TryTakeTag(ref ReadOnlySpan<char> html, string tag, out string inner)
    {
        inner = "";
        var open = $"<{tag}";
        var close = $"</{tag}>";
        var start = IndexOfIgnoreCase(html, open);
        if (start < 0)
            return false;
        var afterOpen = html[(start + open.Length)..];
        var gt = afterOpen.IndexOf('>');
        if (gt < 0)
            return false;
        var content = afterOpen[(gt + 1)..];
        var end = IndexOfIgnoreCase(content, close);
        if (end < 0)
            return false;
        inner = content[..end].ToString();
        var consumed = start + open.Length + gt + 1 + end + close.Length;
        html = html[consumed..];
        return true;
    }

    private static int IndexOfIgnoreCase(ReadOnlySpan<char> haystack, string needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.Slice(i, needle.Length).Equals(needle, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private static string StripTags(string html)
    {
        var builder = new StringBuilder(html.Length);
        var inside = false;
        foreach (var ch in html)
        {
            if (ch == '<')
                inside = true;
            else if (ch == '>')
                inside = false;
            else if (!inside)
                builder.Append(ch);
        }

        return WebUtility.HtmlDecode(builder.ToString()).Replace('\u00a0', ' ').Trim();
    }

    private sealed class ColumnIndex
    {
        private readonly int _uid;
        private readonly int _name;
        private readonly int _dob;
        private readonly int _nation;
        private readonly int _position;
        private readonly int _club;
        private readonly int _clubUid;
        private readonly int _country;
        private readonly int _city;

        private ColumnIndex(
            int uid, int name, int dob, int nation, int position, int club, int clubUid, int country, int city)
        {
            _uid = uid;
            _name = name;
            _dob = dob;
            _nation = nation;
            _position = position;
            _club = club;
            _clubUid = clubUid;
            _country = country;
            _city = city;
        }

        public static ColumnIndex FromHeader(IReadOnlyList<string> header, FmEntityType entityType)
        {
            var uid = Find(header, "unique id", "uniqueid", "uid", "fm uid", "fmuid", "id");
            if (uid < 0)
            {
                throw new InvalidOperationException(
                    entityType == FmEntityType.Player
                        ? "Coluna Unique ID do jogador ausente. O Genie Scout precisa exportar Unique ID."
                        : "Coluna Unique ID do clube ausente. O Genie Scout precisa exportar Unique ID.");
            }

            var name = Find(header, "name", "player", "club", "nome");
            if (name < 0)
                throw new InvalidOperationException("Coluna Name ausente no ficheiro.");

            return new ColumnIndex(
                uid,
                name,
                Find(header, "date of birth", "dateofbirth", "dob", "born", "nascimento"),
                Find(header, "nation", "nationality", "nat", "nacionalidade"),
                Find(header, "position", "pos", "best pos", "posição", "posicao"),
                Find(header, "club", "club name", "clube"),
                Find(header, "club id", "clubid", "club unique id", "club uid"),
                Find(header, "country", "nation", "país", "pais"),
                Find(header, "city", "cidade"));
        }

        public IncomingFmRecord? Read(IReadOnlyList<string> row, FmEntityType entityType)
        {
            if (!FmUidParser.TryParse(Cell(row, _uid), out var fmUid))
                return null;
            var name = Cell(row, _name);
            if (string.IsNullOrWhiteSpace(name))
                return null;

            if (entityType == FmEntityType.Club)
            {
                return new IncomingFmRecord(
                    FmEntityType.Club,
                    fmUid,
                    name,
                    Country: Cell(row, _country) ?? Cell(row, _nation),
                    City: Cell(row, _city));
            }

            long? clubUid = null;
            if (FmUidParser.TryParse(Cell(row, _clubUid), out var parsedClub))
                clubUid = parsedClub;

            return new IncomingFmRecord(
                FmEntityType.Player,
                fmUid,
                name,
                DateOfBirth: ParseGenieDate(Cell(row, _dob)),
                Nationality: Cell(row, _nation),
                Position: Cell(row, _position),
                ClubName: Cell(row, _club),
                ClubFmUid: clubUid);
        }

        private static int Find(IReadOnlyList<string> header, params string[] names)
        {
            for (var i = 0; i < header.Count; i++)
            {
                var normalized = NameNormalizer.Normalize(header[i]);
                foreach (var name in names)
                {
                    if (normalized == name)
                        return i;
                }
            }

            return -1;
        }

        private static string? Cell(IReadOnlyList<string> row, int index)
        {
            if (index < 0 || index >= row.Count)
                return null;
            var value = row[index].Trim();
            return value.Length == 0 ? null : value;
        }
    }

    private static DateOnly? ParseGenieDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var trimmed = raw.Trim();
        var formats = new[] { "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" };
        if (DateOnly.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return exact;
        return FootballJson.ParseDate(trimmed);
    }
}

public sealed class GenieScoutFileImporter : IFootballManagerDataImporter
{
    private readonly FootballManagerImportOptions _options;

    public GenieScoutFileImporter(IOptions<FootballManagerImportOptions> options)
    {
        _options = options.Value;
    }

    public string Source => FootballSources.GenieScout26;

    public bool Supports(ImportRequest request) =>
        request.File is not null &&
        (string.IsNullOrWhiteSpace(request.Source) ||
         request.Source.Equals(Source, StringComparison.OrdinalIgnoreCase) ||
         request.Source.Equals("GenieScout", StringComparison.OrdinalIgnoreCase));

    public async Task<IReadOnlyList<IncomingFmRecord>> ReadAsync(
        ImportRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File is null)
            throw new InvalidOperationException("Envie um ficheiro exportado pelo Genie Scout 26.");
        if (request.File.CanSeek && request.File.Length == 0)
            throw new InvalidOperationException("O ficheiro está vazio.");
        if (request.File.CanSeek && request.File.Length > _options.MaxFileBytes)
            throw new InvalidOperationException($"O ficheiro excede o tamanho máximo de {_options.MaxFileBytes} bytes.");

        using var reader = new StreamReader(request.File, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var text = await reader.ReadToEndAsync(cancellationToken);
        if (Encoding.UTF8.GetByteCount(text) > _options.MaxFileBytes)
            throw new InvalidOperationException($"O ficheiro excede o tamanho máximo de {_options.MaxFileBytes} bytes.");
        return GenieScoutFileParser.Parse(text, request.EntityType, request.FileName, request.ContentType, _options.MaxRecords);
    }
}
