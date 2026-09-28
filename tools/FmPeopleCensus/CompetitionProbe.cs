using System.Text;
using System.Text.Json;

static class CompetitionProbe
{
    const string MeasuredSha256 = "3653C97F9CCEC2BE28EDC4FAAE67304B5B6C26733F2F07DEA3E7C591D3B9FF73";
    const ulong MeasuredTableRva = 0x4E49490;
    const int CompetitionSlot = 0x100;
    const int NationSlot = 0x110;
    const int ContinentSlot = 0x108;

    public static void Run(
        ProcessReader reader,
        List<ModuleInfo> modules,
        ModuleInfo plugin,
        List<MemoryRegion> regions,
        string sha256)
    {
        ulong table = LocateTable(reader, modules, plugin, regions, sha256);
        ulong[] competitions = ReadVector(reader, table + CompetitionSlot)
            ?? throw new InvalidOperationException("Competition vector was not readable.");
        ulong[] nations = ReadVector(reader, table + NationSlot) ?? [];
        ulong[] continents = ReadVector(reader, table + ContinentSlot) ?? [];
        Console.WriteLine($"Competitions: {competitions.Length}  Nations: {nations.Length}  Continents: {continents.Length}");

        var nationByPointer = IndexNamed(reader, nations, "nation");
        var continentByPointer = IndexNamed(reader, continents, "continent");
        Console.WriteLine($"Named nations: {nationByPointer.Count}  Named continents: {continentByPointer.Count}");

        var catalog = LoadCatalog();
        var rows = new List<Row>();
        int named = 0;
        int inCatalog = 0;
        var types = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ulong pointer in competitions)
        {
            if (pointer < 0x10000 || (pointer & 7) != 0)
                continue;
            string type = ReadTypeName(reader, modules, pointer) ?? "";
            if (type.Length > 0)
                types[type] = types.GetValueOrDefault(type) + 1;
            uint uid = reader.ReadU32(pointer + 0x0C) ?? 0;
            string full = ReadText(reader, pointer, 0x40) ?? "";
            string shortName = ReadText(reader, pointer, 0x48) ?? "";
            if (full.Length > 0 || shortName.Length > 0)
                named++;
            if (uid > 0 && catalog.Contains(uid))
                inCatalog++;
            byte gender = reader.Read(pointer + 0xF9, 1) is byte[] genderByte ? genderByte[0] : (byte)255;
            var links = Links(reader, pointer, nationByPointer, continentByPointer);
            rows.Add(new Row(pointer, uid, full, shortName, gender, links.Nation, links.Continent, links.NationOffset, links.ContinentOffset));
        }

        Console.WriteLine($"Named competitions: {named}/{rows.Count}  UID in competition.json: {inCatalog}");
        Console.WriteLine("RTTI:");
        foreach (var pair in types.OrderByDescending(pair => pair.Value).Take(8))
            Console.WriteLine($"  {pair.Value,5} {pair.Key}");

        string[] needles = ["premier league", "libertadores", "brasileir", "champions league", "bundesliga", "laliga", "serie a"];
        Console.WriteLine("Anchors:");
        foreach (string needle in needles)
        {
            var hits = rows.Where(row => Contains(row, needle)).Take(6).ToList();
            Console.WriteLine($"  \"{needle}\" {rows.Count(row => Contains(row, needle))}");
            foreach (var hit in hits)
                Console.WriteLine($"    uid={hit.Uid,-10} gender={hit.Gender,-3} nation={hit.Nation ?? "-"} continent={hit.Continent ?? "-"} short=\"{hit.Short}\" full=\"{hit.Full}\"");
        }

        string[] wanted =
        [
            "Premier League",
            "Championship",
            "League One",
            "League Two",
            "Bundesliga",
            "2. Bundesliga",
            "Brasileirão - Série A",
            "Brasileirão - Série B",
            "Copa Libertadores",
            "Taça Libertadores",
            "UEFA Champions League",
            "FA Cup",
            "Copa do Brasil",
            "LaLiga",
            "LALIGA EA SPORTS",
            "Serie A",
        ];
        var chosen = wanted
            .Select(name => rows.FirstOrDefault(row => row.Short.Equals(name, StringComparison.OrdinalIgnoreCase) && row.Gender == 0))
            .Where(row => row is not null)
            .Cast<Row>()
            .ToList();
        foreach (uint uid in new uint[] { 12, 13, 14, 67, 13109924 })
        {
            var extra = rows.FirstOrDefault(row => row.Uid == uid);
            if (extra is not null)
                chosen.Add(extra);
        }
        Profile(reader, chosen, nationByPointer);
        Rank(reader, chosen);

        var interesting = rows.Where(row => needles.Any(needle => Contains(row, needle))).ToList();
        string outPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "out", "competitions-anchors.json");
        outPath = Path.GetFullPath(outPath);
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        File.WriteAllText(outPath, JsonSerializer.Serialize(interesting, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Wrote {interesting.Count} anchors to {outPath}");
    }

    private static ulong LocateTable(
        ProcessReader reader,
        List<ModuleInfo> modules,
        ModuleInfo plugin,
        List<MemoryRegion> regions,
        string sha256)
    {
        if (sha256.Equals(MeasuredSha256, StringComparison.OrdinalIgnoreCase))
        {
            ulong table = plugin.Base + MeasuredTableRva;
            ulong[]? pointers = ReadVector(reader, table + CompetitionSlot);
            if (pointers is { Length: >= 100 and <= 80_000 })
            {
                Console.WriteLine($"Competition vector via measured RVA 0x{MeasuredTableRva:X}: {pointers.Length}");
                return table;
            }

            Console.WriteLine($"Measured RVA did not yield a competition vector (count {pointers?.Length ?? -1}). Scanning.");
        }
        else
        {
            Console.WriteLine("SHA does not match the measured build. Scanning.");
        }

        var scan = OffsetTableScanner.Find(reader, regions, plugin, stopEarly: true);
        Console.WriteLine($"Best structural score: {scan.Best.Score} at 0x{scan.Best.Table:X}");
        foreach (var pair in scan.Best.Counts)
            Console.WriteLine($"  {pair.Key}: {pair.Value}");
        if (scan.Best.Score < 35 || scan.Best.Table == 0)
            throw new InvalidOperationException("A database ainda não está na memória.");
        return scan.Best.Table;
    }

    private static void Profile(ProcessReader reader, List<Row> rows, Dictionary<ulong, string> nations)
    {
        Console.WriteLine("uid | gender | domestic | tier | kind | games | nation | continent | short | full");
        foreach (var row in rows)
        {
            byte[]? block = reader.Read(row.Address, 0x110);
            if (block is null)
                continue;
            string nation = "-";
            ulong nationPointer = BitConverter.ToUInt64(block, 0x60);
            if (nations.TryGetValue(nationPointer, out string? code))
            {
                string? full = ReadText(reader, nationPointer, 0x18);
                nation = full is null ? code : $"{full} ({code})";
            }

            Console.WriteLine(
                $"{row.Uid,-10} g={block[0xF9],-2} domestic={block[0x30],-2} +32={block[0x32],-3} kind={block[0xF8],-3} games={block[0xFA],-3} {nation,-22} {row.Continent ?? "-",-16} \"{row.Short}\" / \"{row.Full}\"");
        }
    }

    private static void Rank(ProcessReader reader, List<Row> rows)
    {
        var blocks = rows
            .Select(row => (row, block: reader.Read(row.Address, 0x140)))
            .Where(item => item.block is not null)
            .Select(item => (item.row, block: item.block!))
            .ToList();
        if (blocks.Count < 4)
            return;
        Console.WriteLine("u16 offsets ordered like reputation (UCL >= PL >= Libertadores >= Série A >= Ghana):");
        Row? ucl = rows.FirstOrDefault(row => row.Uid == 1301394);
        Row? premier = rows.FirstOrDefault(row => row.Uid == 11);
        Row? libertadores = rows.FirstOrDefault(row => row.Uid == 102415);
        Row? brazil = rows.FirstOrDefault(row => row.Uid == 102423);
        Row? ghana = rows.FirstOrDefault(row => row.Uid == 13109924);
        if (ucl is null || premier is null || libertadores is null || brazil is null || ghana is null)
            return;
        byte[] U(uint uid) => blocks.First(item => item.row.Uid == uid).block;
        for (int offset = 0; offset <= 0x130; offset += 2)
        {
            if (LooksLikePointer(U(11), offset) || LooksLikePointer(U(102415), offset))
                continue;
            int A(uint uid) => BitConverter.ToUInt16(U(uid), offset);
            int champions = A(1301394);
            int league = A(11);
            int copa = A(102415);
            int serie = A(102423);
            int minor = A(13109924);
            if (champions is < 20 or > 20_000 || league is < 10 or > 20_000 || minor is < 1 or > 20_000)
                continue;
            if (champions >= league && league >= copa && copa >= serie && serie > minor)
                Console.WriteLine($"  +0x{offset:X2} UCL={champions} PL={league} Lib={copa} BRA={serie} GHA={minor}");
        }
    }

    private static bool LooksLikePointer(byte[] block, int offset)
    {
        if (offset + 8 > block.Length)
            return false;
        ulong value = BitConverter.ToUInt64(block, offset);
        return value > 0x10000 && value < 0x00007FFFFFFFFFFF && (value & 7) == 0;
    }

    private static (string? Nation, string? Continent, int NationOffset, int ContinentOffset) Links(
        ProcessReader reader,
        ulong competition,
        Dictionary<ulong, string> nations,
        Dictionary<ulong, string> continents)
    {
        byte[]? block = reader.Read(competition, 0x180);
        if (block is null)
            return (null, null, -1, -1);
        string? nation = null;
        string? continent = null;
        int nationOffset = -1;
        int continentOffset = -1;
        for (int offset = 0; offset <= block.Length - 8; offset += 8)
        {
            ulong pointer = BitConverter.ToUInt64(block, offset);
            if (nation is null && nations.TryGetValue(pointer, out string? nationName))
            {
                nation = nationName;
                nationOffset = offset;
            }

            if (continent is null && continents.TryGetValue(pointer, out string? continentName))
            {
                continent = continentName;
                continentOffset = offset;
            }
        }

        return (nation, continent, nationOffset, continentOffset);
    }

    private static Dictionary<ulong, string> IndexNamed(ProcessReader reader, ulong[] pointers, string kind)
    {
        var index = new Dictionary<ulong, string>();
        int[] offsets = [0x28, 0x30, 0x38, 0x40, 0x48, 0x50, 0x58, 0x60, 0xC0, 0xC8];
        foreach (ulong pointer in pointers)
        {
            if (pointer < 0x10000 || (pointer & 7) != 0)
                continue;
            foreach (int offset in offsets)
            {
                string? name = ReadText(reader, pointer, offset);
                if (name is null || name.Length < 3)
                    continue;
                index[pointer] = name;
                break;
            }
        }

        if (index.Count > 0)
        {
            Console.WriteLine($"{kind} sample:");
            foreach (var pair in index.Take(6))
                Console.WriteLine($"  {pair.Value}");
        }

        return index;
    }

    private static HashSet<uint> LoadCatalog()
    {
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "FmMarketUpdater.Core", "Data", "mapping", "competition.json"));
        var ids = new HashSet<uint>();
        if (!File.Exists(path))
        {
            Console.WriteLine($"competition.json not found at {path}");
            return ids;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.TryGetUInt32(out uint id))
                ids.Add(id);
        }

        Console.WriteLine($"competition.json ids: {ids.Count}");
        return ids;
    }

    private static bool Contains(Row row, string needle)
    {
        return row.Full.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || row.Short.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }

    private static ulong[]? ReadVector(ProcessReader reader, ulong slotAddress)
    {
        ulong? slot = reader.ReadU64(slotAddress);
        if (slot is null or 0)
            return null;
        ulong? vector = reader.ReadU64(slot.Value + 0x80);
        if (vector is null or 0)
            return null;
        ulong? start = reader.ReadU64(vector.Value);
        ulong? end = reader.ReadU64(vector.Value + 8);
        if (start is null || end is null || end <= start || ((end - start) & 7) != 0)
            return null;
        long count = (long)((end.Value - start.Value) / 8);
        if (count is < 1 or > 80_000)
            return null;
        var pointers = new ulong[count];
        const int chunkSlots = 20_000;
        for (long index = 0; index < count; index += chunkSlots)
        {
            int slots = (int)Math.Min(chunkSlots, count - index);
            byte[]? bytes = reader.Read(start.Value + (ulong)index * 8, slots * 8);
            if (bytes is null)
                return null;
            for (int slotIndex = 0; slotIndex < slots; slotIndex++)
                pointers[index + slotIndex] = BitConverter.ToUInt64(bytes, slotIndex * 8);
        }

        return pointers;
    }

    private static string? ReadText(ProcessReader reader, ulong objectAddress, int offset)
    {
        ulong? pointer = reader.ReadU64(objectAddress + (ulong)offset);
        if (pointer is null or 0)
            return null;
        return ReadLength(reader, pointer.Value)
            ?? (reader.ReadU64(pointer.Value) is ulong inner ? ReadLength(reader, inner) : null);
    }

    private static string? ReadLength(ProcessReader reader, ulong address)
    {
        uint? length = reader.ReadU32(address);
        if (length is null or < 2 or > 120)
            return null;
        byte[]? bytes = reader.Read(address + 4, (int)length.Value);
        if (bytes is null)
            return null;
        string value;
        try
        {
            value = Encoding.UTF8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        if (value.Any(char.IsControl) || !value.Any(char.IsLetter))
            return null;
        return value;
    }

    private static string? ReadTypeName(ProcessReader reader, List<ModuleInfo> modules, ulong objectAddress)
    {
        ulong? vtable = reader.ReadU64(objectAddress);
        if (vtable is null or 0)
            return null;
        ulong? colAddress = reader.ReadU64(vtable.Value - 8);
        if (colAddress is null)
            return null;
        var module = modules.FirstOrDefault(item => item.Contains(colAddress.Value) && item.Contains(vtable.Value));
        if (module is null)
            return null;
        byte[]? col = reader.Read(colAddress.Value, 24);
        if (col is null)
            return null;
        uint signature = BitConverter.ToUInt32(col, 0);
        int offset = BitConverter.ToInt32(col, 4);
        uint typeRva = BitConverter.ToUInt32(col, 12);
        uint selfRva = BitConverter.ToUInt32(col, 20);
        if (signature != 1 || offset is < 0 or > 0x2000 || module.Base + selfRva != colAddress.Value || typeRva >= module.Size)
            return null;
        byte[]? nameBytes = reader.Read(module.Base + typeRva + 16, 160);
        if (nameBytes is null)
            return null;
        int end = Array.IndexOf(nameBytes, (byte)0);
        if (end <= 0)
            return null;
        string name = Encoding.ASCII.GetString(nameBytes, 0, end);
        return name.StartsWith(".?A", StringComparison.Ordinal) ? name : null;
    }

    private sealed record Row(
        ulong Address,
        uint Uid,
        string Full,
        string Short,
        byte Gender,
        string? Nation,
        string? Continent,
        int NationOffset,
        int ContinentOffset);
}
