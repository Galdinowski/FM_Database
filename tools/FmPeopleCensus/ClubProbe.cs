using System.Globalization;
using System.Text;
using System.Text.Json;

static class ClubProbe
{
    const string MeasuredSha256 = "3653C97F9CCEC2BE28EDC4FAAE67304B5B6C26733F2F07DEA3E7C591D3B9FF73";
    const ulong MeasuredTableRva = 0x4E49490;
    const long FermatFactor = 4_294_967_297L;
    const int ClubSlot = 0x0F8;

    public static void Run(
        ProcessReader reader,
        List<ModuleInfo> modules,
        ModuleInfo plugin,
        List<MemoryRegion> regions,
        string sha256)
    {
        var catalog = Catalog.Load();
        Console.WriteLine($"club.json short ids: {catalog.ShortIds.Count}");

        ulong[]? pointers = null;
        if (sha256.Equals(MeasuredSha256, StringComparison.OrdinalIgnoreCase))
        {
            ulong table = plugin.Base + MeasuredTableRva;
            pointers = ReadVector(reader, table + ClubSlot);
            if (pointers is { Length: >= 1_000 and <= 200_000 })
                Console.WriteLine($"Club vector via measured RVA 0x{MeasuredTableRva:X} at 0x{table:X}: {pointers.Length} pointers");
            else
            {
                Console.WriteLine($"Measured RVA did not yield a club vector (count {pointers?.Length ?? -1}). Scanning.");
                pointers = null;
            }
        }

        if (pointers is null)
        {
            var scan = OffsetTableScanner.Find(reader, regions, plugin, stopEarly: true);
            Console.WriteLine($"Best structural score: {scan.Best.Score} at 0x{scan.Best.Table:X}");
            foreach (var pair in scan.Best.Counts)
                Console.WriteLine($"  {pair.Key}: {pair.Value}");
            if (scan.Best.Score < 35)
            {
                Console.WriteLine("A database ainda não está na memória. Entra no menu principal com a database carregada e avisa.");
                return;
            }

            pointers = ReadVector(reader, scan.Best.Table + ClubSlot);
            if (pointers is null)
            {
                Console.WriteLine("O slot de clubes não pôde ser lido.");
                return;
            }

            Console.WriteLine($"Club vector: {pointers.Length} pointers");
        }

        var samples = Sample(pointers, 40);
        var types = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ulong pointer in samples)
        {
            string type = ReadTypeName(reader, modules, pointer) ?? "(sem RTTI)";
            types[type] = types.GetValueOrDefault(type) + 1;
        }

        Console.WriteLine("RTTI da amostra:");
        foreach (var pair in types.OrderByDescending(pair => pair.Value))
            Console.WriteLine($"  {pair.Value,4} {pair.Key}");

        Console.WriteLine("UID por offset (amostra de 40: distintos / no club.json):");
        var uidScores = new List<(int Offset, int NonZero, int Unique, int InCatalog)>();
        for (int offset = 0; offset <= 0x40; offset += 4)
        {
            var values = samples.Select(pointer => reader.ReadU32(pointer + (ulong)offset) ?? 0).ToArray();
            int nonzero = values.Count(value => value > 0);
            int unique = values.Where(value => value > 0).Distinct().Count();
            int inCatalog = values.Count(value => value > 0 && catalog.ShortIds.Contains(value));
            uidScores.Add((offset, nonzero, unique, inCatalog));
            if (nonzero > 0)
                Console.WriteLine($"  +0x{offset:X2}  nonzero {nonzero,2}  unique {unique,2}  catalog {inCatalog,2}");
        }

        Console.WriteLine("Nomes por offset (amostra de 40: texto plausível / chave do club.json):");
        var nameScores = new List<(int Offset, string Layout, int Plausible, int InCatalog)>();
        foreach (int offset in Enumerable.Range(0, 0x19).Select(index => index * 8))
        {
            foreach (string layout in new[] { "double-len", "single-len" })
            {
                int plausible = 0;
                int inCatalog = 0;
                foreach (ulong pointer in samples)
                {
                    string? name = ReadClubName(reader, pointer, offset, layout);
                    if (name is null)
                        continue;
                    plausible++;
                    if (catalog.Names.Contains(Normalize(name)))
                        inCatalog++;
                }

                if (plausible == 0)
                    continue;
                nameScores.Add((offset, layout, plausible, inCatalog));
                Console.WriteLine($"  +0x{offset:X2} {layout,-10} plausible {plausible,2}  catalog {inCatalog,2}");
            }
        }

        var bestUid = uidScores.OrderByDescending(score => score.InCatalog).ThenByDescending(score => score.Unique).FirstOrDefault();
        var bestName = nameScores.OrderByDescending(score => score.InCatalog).ThenByDescending(score => score.Plausible).FirstOrDefault();
        Console.WriteLine($"Melhor UID: +0x{bestUid.Offset:X2} catalog {bestUid.InCatalog}/40");
        if (nameScores.Count > 0)
            Console.WriteLine($"Melhor nome: +0x{bestName.Offset:X2} {bestName.Layout} catalog {bestName.InCatalog}/40");

        if (nameScores.Count > 0)
        {
            Console.WriteLine("Amostra de nomes:");
            foreach (ulong pointer in samples.Take(8))
            {
                uint uid = reader.ReadU32(pointer + (ulong)bestUid.Offset) ?? 0;
                string name = ReadClubName(reader, pointer, bestName.Offset, bestName.Layout) ?? "";
                Console.WriteLine($"  uid={uid,-12} \"{name}\"");
            }
        }

        if (bestUid.InCatalog < 20 && (nameScores.Count == 0 || bestName.InCatalog < 20))
        {
            Console.WriteLine("A amostra não fechou. Primeiros 0x80 bytes do primeiro ponteiro:");
            Dump(reader, samples[0]);
            return;
        }

        Console.WriteLine("Âncoras do club.json no vetor inteiro:");
        var index = new Dictionary<uint, ulong>();
        foreach (ulong pointer in pointers)
        {
            if (pointer == 0)
                continue;
            uint uid = reader.ReadU32(pointer + (ulong)bestUid.Offset) ?? 0;
            if (uid > 0)
                index.TryAdd(uid, pointer);
        }

        foreach (string anchor in new[]
        {
            "Barcelona (men)",
            "R. Madrid (men)",
            "FC Porto (men)",
            "Paris Saint-Germain (men)",
            "Manchester City (men)",
            "Sporting Clube de Portugal (men)"
        })
        {
            if (!catalog.Anchors.TryGetValue(anchor, out uint shortId))
            {
                Console.WriteLine($"  {anchor}: ausente do club.json");
                continue;
            }

            if (!index.TryGetValue(shortId, out ulong pointer))
            {
                Console.WriteLine($"  {anchor}: short {shortId} não está no vetor");
                continue;
            }

            uint other = reader.ReadU32(pointer + 0x10) ?? 0;
            string live = nameScores.Count == 0
                ? ""
                : ReadClubName(reader, pointer, bestName.Offset, bestName.Layout) ?? "";
            Console.WriteLine($"  {anchor}: short {shortId} +0x10={other} live \"{live}\"");
            SweepStrings(reader, pointer);
        }
    }

    private static void SweepStrings(ProcessReader reader, ulong objectAddress)
    {
        Console.WriteLine("Ponteiros com texto (0x00..0x180):");
        byte[]? block = reader.Read(objectAddress, 0x180);
        if (block is null)
            return;
        for (int offset = 0; offset <= block.Length - 8; offset += 8)
        {
            ulong pointer = BitConverter.ToUInt64(block, offset);
            if (pointer < 0x10000 || pointer > 0x00007FFFFFFFFFFF)
                continue;
            string? single = ReadClubName(reader, objectAddress, offset, "single-len");
            string? doubled = ReadClubName(reader, objectAddress, offset, "double-len");
            string? cstring = ReadLooseText(reader, pointer);
            if (single is null && doubled is null && cstring is null)
                continue;
            Console.WriteLine($"  +0x{offset:X2} single=\"{single}\" double=\"{doubled}\" cstring=\"{cstring}\"");
        }
    }

    private static string? ReadLooseText(ProcessReader reader, ulong address)
    {
        byte[]? bytes = reader.Read(address, 64);
        if (bytes is null)
            return null;
        int end = Array.IndexOf(bytes, (byte)0);
        if (end is < 2 or > 60)
            return null;
        string value;
        try
        {
            value = Encoding.UTF8.GetString(bytes, 0, end);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        if (value.Any(char.IsControl) || value.Count(char.IsLetter) < 2)
            return null;
        return value;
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
        if (count is < 1 or > 2_000_000)
            return null;
        var pointers = new ulong[count];
        const int chunkSlots = 100_000;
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

    private static List<ulong> Sample(ulong[] pointers, int count)
    {
        var chosen = new List<ulong>();
        for (int index = 0; index < count; index++)
        {
            int position = (int)((long)index * pointers.Length / count);
            ulong pointer = pointers[position];
            if (pointer != 0 && (pointer & 7) == 0)
                chosen.Add(pointer);
        }

        return chosen;
    }

    private static string? ReadTypeName(ProcessReader reader, List<ModuleInfo> modules, ulong objectAddress)
    {
        ulong? vtable = reader.ReadU64(objectAddress);
        if (vtable is null or 0)
            return null;
        return TryReadCol(reader, modules, vtable.Value)?.Name;
    }

    private static CompleteObjectLocator? TryReadCol(ProcessReader reader, List<ModuleInfo> modules, ulong vtable)
    {
        ulong? colAddress = reader.ReadU64(vtable - 8);
        if (colAddress is null)
            return null;
        var module = modules.FirstOrDefault(item => item.Contains(colAddress.Value) && item.Contains(vtable));
        if (module is null)
            return null;
        byte[]? col = reader.Read(colAddress.Value, 24);
        if (col is null)
            return null;
        uint signature = BitConverter.ToUInt32(col, 0);
        int offset = BitConverter.ToInt32(col, 4);
        uint typeRva = BitConverter.ToUInt32(col, 12);
        uint selfRva = BitConverter.ToUInt32(col, 20);
        if (signature != 1 || offset is < 0 or > 0x2000)
            return null;
        if (module.Base + selfRva != colAddress.Value)
            return null;
        if (typeRva >= module.Size)
            return null;
        string name = ReadCString(reader, module.Base + typeRva + 16) ?? "";
        if (!name.StartsWith(".?A", StringComparison.Ordinal))
            return null;
        return new CompleteObjectLocator(name, offset);
    }

    private static string? ReadCString(ProcessReader reader, ulong address)
    {
        byte[]? bytes = reader.Read(address, 160);
        if (bytes is null)
            return null;
        int end = Array.IndexOf(bytes, (byte)0);
        if (end <= 0)
            return null;
        return Encoding.ASCII.GetString(bytes, 0, end);
    }

    private static string? ReadClubName(ProcessReader reader, ulong objectAddress, int offset, string layout)
    {
        ulong? first = reader.ReadU64(objectAddress + (ulong)offset);
        if (first is null or 0)
            return null;
        ulong text = first.Value;
        if (layout == "double-len")
        {
            ulong? second = reader.ReadU64(first.Value);
            if (second is null or 0)
                return null;
            text = second.Value;
        }

        uint? length = reader.ReadU32(text);
        if (length is null or < 2 or > 96)
            return null;
        byte[]? bytes = reader.Read(text + 4, (int)length.Value);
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

    private static void Dump(ProcessReader reader, ulong address)
    {
        byte[]? bytes = reader.Read(address, 0x80);
        if (bytes is null)
        {
            Console.WriteLine("  leitura falhou");
            return;
        }

        for (int offset = 0; offset < bytes.Length; offset += 16)
        {
            Console.Write($"  +0x{offset:X2}  ");
            Console.WriteLine(Convert.ToHexString(bytes.AsSpan(offset, Math.Min(16, bytes.Length - offset))));
        }
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            builder.Append(ch);
        }

        string folded = builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        folded = folded.Replace("(women)", " ", StringComparison.Ordinal).Replace("(men)", " ", StringComparison.Ordinal);
        builder.Clear();
        bool previousSpace = false;
        foreach (char ch in folded)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                previousSpace = false;
            }
            else if (!previousSpace)
            {
                builder.Append(' ');
                previousSpace = true;
            }
        }

        return builder.ToString().Trim();
    }

    private readonly record struct CompleteObjectLocator(string Name, int Offset);

    private sealed class Catalog
    {
        public required HashSet<uint> ShortIds { get; init; }
        public required HashSet<string> Names { get; init; }
        public required Dictionary<string, uint> Anchors { get; init; }

        public static Catalog Load()
        {
            string path = FindClubJson();
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var shortIds = new HashSet<uint>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            var anchors = new Dictionary<string, uint>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!TryReadId(property.Value, out long raw))
                    continue;
                long shortId = raw >= FermatFactor && raw % FermatFactor == 0 ? raw / FermatFactor : raw;
                if (shortId is > 0 and <= uint.MaxValue)
                    shortIds.Add((uint)shortId);
                names.Add(Normalize(property.Name));
                if (shortId is > 0 and <= uint.MaxValue)
                    anchors.TryAdd(property.Name, (uint)shortId);
            }

            return new Catalog { ShortIds = shortIds, Names = names, Anchors = anchors };
        }

        private static string FindClubJson()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                string candidate = Path.Combine(dir.FullName, "src", "FmMarketUpdater.Core", "Data", "mapping", "club.json");
                if (File.Exists(candidate))
                    return candidate;
                dir = dir.Parent;
            }

            throw new FileNotFoundException("club.json was not found from the probe output directory.");
        }

        private static bool TryReadId(JsonElement element, out long value)
        {
            if (element.ValueKind == JsonValueKind.Number)
                return element.TryGetInt64(out value);
            if (element.ValueKind == JsonValueKind.String && long.TryParse(element.GetString(), out value))
                return true;
            value = 0;
            return false;
        }
    }
}
