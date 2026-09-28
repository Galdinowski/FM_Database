using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var process = Process.GetProcessesByName("fm").FirstOrDefault()
    ?? throw new InvalidOperationException("fm.exe is not running.");
string exePath = process.MainModule?.FileName
    ?? throw new InvalidOperationException("The fm.exe path could not be read.");
var version = FileVersionInfo.GetVersionInfo(exePath);
string sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exePath)));
ushort machine = ReadPeMachine(exePath);
string architecture = machine switch
{
    0x8664 => "x64",
    0x014c => "x86",
    _ => $"unknown-0x{machine:X4}",
};

Console.WriteLine($"Process: fm.exe");
Console.WriteLine($"PID: {process.Id}");
Console.WriteLine($"Path: {exePath}");
Console.WriteLine($"Architecture: {architecture}");
Console.WriteLine($"File version: {version.FileVersion}");
Console.WriteLine($"Product version: {version.ProductVersion}");
Console.WriteLine($"SHA-256: {sha256}");

if (architecture != "x64")
    throw new InvalidOperationException("The running fm.exe is not x64.");

using var reader = ProcessReader.Open(process.Id);
var modules = reader.Modules();
var plugin = modules.FirstOrDefault(module => module.Name.Equals("game_plugin.dll", StringComparison.OrdinalIgnoreCase))
    ?? throw new InvalidOperationException("game_plugin.dll is not loaded.");
Console.WriteLine($"game_plugin.dll: 0x{plugin.Base:X} size 0x{plugin.Size:X}");

var regions = reader.Regions();
Console.WriteLine($"Committed readable regions: {regions.Count}");

if (args.Contains("--clubs"))
{
    ClubProbe.Run(reader, modules, plugin, regions, sha256);
    return;
}

if (args.Contains("--competitions"))
{
    CompetitionProbe.Run(reader, modules, plugin, regions, sha256);
    return;
}

var scan = OffsetTableScanner.Find(reader, regions, plugin);
Console.WriteLine($"Offset-table candidates examined: {scan.Examined}");
Console.WriteLine($"Best structural score: {scan.Best.Score} at 0x{scan.Best.Table:X}");
PrintCounts(scan.Best);

if (args.Contains("--tail"))
    return;

if (scan.Best.Table == 0 || scan.Best.PeopleCount < 1000)
{
    Console.WriteLine("Stopped: no database-shaped offset table was found.");
    return;
}

var people = PeopleTable.Read(reader, scan.Best);
Console.WriteLine($"People table: 0x{people.Start:X}..0x{people.End:X} count {people.Pointers.Length}");

var probe = NameProbe.Run(reader, people.Pointers);
Console.WriteLine("Name-field probe (plausible names / samples):");
foreach (var hit in probe.Hits.Take(8))
    Console.WriteLine($"  +0x{hit.Offset:X} {hit.Layout} {hit.Hits}/{probe.SampleCount}");
Console.WriteLine($"UID probe +0x0C nonzero {probe.UidNonZero}/{probe.SampleCount} unique {probe.UidUnique}");
foreach (var sample in probe.Samples)
    Console.WriteLine($"  sample uid={sample.Uid} first=\"{sample.First}\" last=\"{sample.Last}\" common=\"{sample.Common}\"");

if (probe.FirstOffset is null || probe.LastOffset is null || probe.UidNonZero < probe.SampleCount * 3 / 4)
{
    Console.WriteLine("Stopped: person UID/name layout did not validate on the sampled records.");
    WriteEvidence(scan, people, probe, null, plugin, version, sha256, architecture, exePath);
    return;
}

var census = Census.Run(reader, modules, people.Pointers, probe);
Console.WriteLine($"Total person pointers: {census.Stats.TotalPointers}");
Console.WriteLine($"Valid person objects: {census.Stats.ValidPersons}");
Console.WriteLine($"Player objects: {census.Stats.Players}");
Console.WriteLine($"Non-player objects: {census.Stats.NonPlayers}");
Console.WriteLine($"Invalid pointers: {census.Stats.InvalidPointers}");
Console.WriteLine($"Unknown types: {census.Stats.UnknownTypes}");
Console.WriteLine("Unknown-type notes:");
foreach (var note in census.UnknownNotes.Take(8))
    Console.WriteLine($"  {note.Count,8} {note.Note}");
Console.WriteLine("Type histogram:");
foreach (var type in census.Types.OrderByDescending(type => type.Count).Take(20))
    Console.WriteLine($"  {type.Count,8} offset=0x{type.DynamicOffset:X} complete={type.CompleteName}");

Console.WriteLine("Examples:");
Console.WriteLine($"{"UID",-12} {"First",-24} {"Last",-24}");
foreach (var player in census.Players.Where(player => player.IsPlayer && player.FirstName.Length > 0).Take(15))
    Console.WriteLine($"{player.Uid,-12} {player.FirstName,-24} {player.LastName,-24}");

string outDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "out");
Directory.CreateDirectory(outDir);
string jsonPath = Path.Combine(outDir, "players.json");
string csvPath = Path.Combine(outDir, "players.csv");
var exportPlayers = census.Players.Where(player => player.IsPlayer).ToArray();
await File.WriteAllTextAsync(jsonPath, JsonSerializer.Serialize(exportPlayers, JsonOptions()));
await File.WriteAllTextAsync(csvPath, ToCsv(exportPlayers));
WriteEvidence(scan, people, probe, census, plugin, version, sha256, architecture, exePath);
Console.WriteLine($"Wrote {exportPlayers.Length} players");
Console.WriteLine(jsonPath);
Console.WriteLine(csvPath);

static void PrintCounts(TableCandidate candidate)
{
    foreach (var pair in candidate.Counts)
        Console.WriteLine($"  {pair.Key}: {pair.Value}");
}

static void WriteEvidence(
    ScanResult scan,
    PeopleTable? people,
    NameProbeResult probe,
    CensusResult? census,
    ModuleInfo plugin,
    FileVersionInfo version,
    string sha256,
    string architecture,
    string exePath)
{
    string outDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "out");
    Directory.CreateDirectory(outDir);
    var evidence = new
    {
        executable = exePath,
        architecture,
        fileVersion = version.FileVersion,
        productVersion = version.ProductVersion,
        sha256,
        module = new { name = plugin.Name, baseAddress = $"0x{plugin.Base:X}", size = plugin.Size },
        access = "PROCESS_QUERY_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_VM_READ (0x1410)",
        offsetTable = new
        {
            address = $"0x{scan.Best.Table:X}",
            score = scan.Best.Score,
            counts = scan.Best.Counts,
            peopleSlot = "0x150",
            vectorIndirection = "slot+0x80",
        },
        peopleTable = people is null ? null : new
        {
            slot = $"0x{people.Slot:X}",
            vector = $"0x{people.Vector:X}",
            start = $"0x{people.Start:X}",
            end = $"0x{people.End:X}",
            count = people.Pointers.Length,
        },
        nameProbe = new
        {
            firstOffset = probe.FirstOffset,
            lastOffset = probe.LastOffset,
            commonOffset = probe.CommonOffset,
            layout = probe.Layout,
            uidNonZero = probe.UidNonZero,
            uidUnique = probe.UidUnique,
            sampleCount = probe.SampleCount,
        },
        stats = census?.Stats,
        types = census?.Types,
    };
    File.WriteAllText(Path.Combine(outDir, "scan-evidence.json"), JsonSerializer.Serialize(evidence, JsonOptions()));
}

static JsonSerializerOptions JsonOptions() => new() { WriteIndented = true };

static string ToCsv(IEnumerable<PersonRecord> players)
{
    var builder = new StringBuilder();
    builder.AppendLine("address,uid,first_name,last_name,is_player,type");
    foreach (var player in players)
    {
        builder.Append("0x").Append(player.Address.ToString("X", CultureInfo.InvariantCulture)).Append(',');
        builder.Append(player.Uid.ToString(CultureInfo.InvariantCulture)).Append(',');
        builder.Append(Csv(player.FirstName)).Append(',');
        builder.Append(Csv(player.LastName)).Append(',');
        builder.Append(player.IsPlayer ? "true" : "false").Append(',');
        builder.Append(Csv(player.Type)).AppendLine();
    }
    return builder.ToString();
}

static string Csv(string value)
{
    if (value.Contains('"') || value.Contains(',') || value.Contains('\n'))
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    return value;
}

static ushort ReadPeMachine(string path)
{
    using var stream = File.OpenRead(path);
    Span<byte> dos = stackalloc byte[64];
    stream.ReadExactly(dos);
    int peOffset = BitConverter.ToInt32(dos[0x3C..]);
    stream.Position = peOffset + 4;
    Span<byte> machine = stackalloc byte[2];
    stream.ReadExactly(machine);
    return BitConverter.ToUInt16(machine);
}

static class Native
{
    public const uint ProcessAccess = 0x1410;
    public const uint MemCommit = 0x1000;
    public const uint MemPrivate = 0x20000;
    public const uint PageNoAccess = 0x01;
    public const uint PageGuard = 0x100;
    public const int ListModulesAll = 0x03;
}

sealed record PersonRecord(ulong Address, uint Uid, string FirstName, string LastName, bool IsPlayer, string Type);

sealed class ModuleInfo
{
    public required string Name { get; init; }
    public ulong Base { get; init; }
    public ulong Size { get; init; }
    public bool Contains(ulong address) => address >= Base && address < Base + Size;
}

sealed class MemoryRegion
{
    public ulong Base { get; init; }
    public ulong Size { get; init; }
    public uint Type { get; init; }
    public uint Protect { get; init; }
    public ulong End => Base + Size;
    public bool Contains(ulong address) => address >= Base && address < End;
    public bool Writable
    {
        get
        {
            uint access = Protect & 0xFF;
            return access is 0x04 or 0x08 or 0x40 or 0x80;
        }
    }
}

sealed class ProcessReader : IDisposable
{
    private readonly nint _handle;

    private ProcessReader(nint handle) => _handle = handle;

    public static ProcessReader Open(int pid)
    {
        nint handle = OpenProcess(Native.ProcessAccess, false, pid);
        if (handle == 0)
            throw new InvalidOperationException($"OpenProcess failed with Win32 error {Marshal.GetLastWin32Error()}.");
        return new ProcessReader(handle);
    }

    public byte[]? Read(ulong address, int size)
    {
        if (size <= 0 || address > 0x00007FFFFFFFFFFF)
            return null;
        var buffer = new byte[size];
        if (!ReadProcessMemory(_handle, (nint)address, buffer, size, out int read) || read != size)
            return null;
        return buffer;
    }

    public ulong? ReadU64(ulong address)
    {
        var bytes = Read(address, 8);
        return bytes is null ? null : BitConverter.ToUInt64(bytes);
    }

    public uint? ReadU32(ulong address)
    {
        var bytes = Read(address, 4);
        return bytes is null ? null : BitConverter.ToUInt32(bytes);
    }

    public List<ModuleInfo> Modules()
    {
        var handles = new nint[2048];
        if (!EnumProcessModulesEx(_handle, handles, handles.Length * nint.Size, out int needed, Native.ListModulesAll))
            throw new InvalidOperationException($"EnumProcessModulesEx failed with Win32 error {Marshal.GetLastWin32Error()}.");
        int count = Math.Min(needed / nint.Size, handles.Length);
        var modules = new List<ModuleInfo>();
        foreach (nint module in handles.Take(count))
        {
            var nameBuffer = new char[1024];
            int length = GetModuleBaseNameW(_handle, module, nameBuffer, nameBuffer.Length);
            if (length <= 0)
                continue;
            if (!GetModuleInformation(_handle, module, out ModuleInformation info, Marshal.SizeOf<ModuleInformation>()))
                continue;
            modules.Add(new ModuleInfo
            {
                Name = new string(nameBuffer, 0, length),
                Base = (ulong)info.BaseOfDll,
                Size = info.SizeOfImage,
            });
        }
        return modules;
    }

    public List<MemoryRegion> Regions()
    {
        var regions = new List<MemoryRegion>();
        ulong address = 0;
        while (address < 0x0000800000000000)
        {
            int queried = VirtualQueryEx(_handle, (nint)address, out MemoryBasicInformation info, Marshal.SizeOf<MemoryBasicInformation>());
            if (queried == 0)
                break;
            ulong size = (ulong)info.RegionSize;
            if (size == 0)
                break;
            bool readable = info.State == Native.MemCommit && (info.Protect & (Native.PageNoAccess | Native.PageGuard)) == 0;
            if (readable)
            {
                regions.Add(new MemoryRegion
                {
                    Base = (ulong)info.BaseAddress,
                    Size = size,
                    Type = info.Type,
                    Protect = info.Protect,
                });
            }
            ulong next = (ulong)info.BaseAddress + size;
            if (next <= address)
                break;
            address = next;
        }
        return regions;
    }

    public void Dispose() => CloseHandle(_handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(nint process, nint address, byte[] buffer, int size, out int read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int VirtualQueryEx(nint process, nint address, out MemoryBasicInformation info, int length);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EnumProcessModulesEx(nint process, nint[] modules, int size, out int needed, int filter);

    [DllImport("psapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetModuleBaseNameW(nint process, nint module, char[] name, int size);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetModuleInformation(nint process, nint module, out ModuleInformation info, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct ModuleInformation
    {
        public nint BaseOfDll;
        public uint SizeOfImage;
        public nint EntryPoint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public ushort Alignment;
        public nint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }
}

static class Slots
{
    public static readonly (string Name, int Offset)[] All =
    [
        ("City", 0x0F0),
        ("Club", 0x0F8),
        ("Competition", 0x100),
        ("Continent", 0x108),
        ("Nation", 0x110),
        ("Currency", 0x118),
        ("People", 0x150),
        ("Region", 0x160),
        ("Stadium", 0x168),
        ("Team", 0x180),
        ("Agreement", 0x1A0),
    ];
}

sealed class TableCandidate
{
    public ulong Table { get; init; }
    public int Score { get; init; }
    public Dictionary<string, long> Counts { get; init; } = [];
    public long PeopleCount => Counts.GetValueOrDefault("People");
}

sealed class ScanResult
{
    public required TableCandidate Best { get; init; }
    public int Examined { get; init; }
}

static class OffsetTableScanner
{
    public static ScanResult Find(ProcessReader reader, List<MemoryRegion> regions, ModuleInfo plugin, bool stopEarly = false)
    {
        TableCandidate best = new();
        int examined = 0;
        foreach (ulong limit in new ulong[] { 0x0520_0000, plugin.Size })
        {
            var (candidate, count) = ScanWindow(reader, regions, plugin, limit, limit == plugin.Size);
            examined += count;
            if (candidate.Score > best.Score)
                best = candidate;
            if (stopEarly && best.Score >= 35)
                break;
        }
        return new ScanResult { Best = best, Examined = examined };
    }

    private static (TableCandidate Best, int Examined) ScanWindow(
        ProcessReader reader,
        List<MemoryRegion> regions,
        ModuleInfo plugin,
        ulong window,
        bool writableOnly)
    {
        TableCandidate best = new();
        int examined = 0;
        ulong windowEnd = plugin.Base + window;
        foreach (var region in regions)
        {
            if (region.End <= plugin.Base || region.Base >= windowEnd)
                continue;
            if (region.Base < plugin.Base || region.Base >= plugin.Base + plugin.Size)
                continue;
            if (writableOnly && !region.Writable)
                continue;
            ulong start = Math.Max(region.Base, plugin.Base);
            ulong end = Math.Min(region.End, windowEnd);
            if (end <= start)
                continue;
            Console.WriteLine($"Scanning 0x{start:X}..0x{end:X} ({(end - start) / (1024 * 1024)} MiB, writable={region.Writable})");
            for (ulong cursor = start; cursor < end;)
            {
                int size = (int)Math.Min(16 * 1024 * 1024, end - cursor);
                byte[]? data = reader.Read(cursor, size);
                if (data is null)
                {
                    cursor += (ulong)size;
                    continue;
                }
                int last = data.Length - 0x1A8;
                for (int offset = 0; offset <= last; offset += 8)
                {
                    if (!LocalPointer(data, offset + 0x108, out ulong continent)
                        || !LocalPointer(data, offset + 0x150, out ulong people)
                        || !LocalPointer(data, offset + 0x160, out ulong regionPointer))
                        continue;
                    if (!InPrivate(regions, continent) || !InPrivate(regions, people) || !InPrivate(regions, regionPointer))
                        continue;
                    if (!TryCount(reader, cursor + (ulong)offset + 0x150, out long peopleCount) || peopleCount is < 20_000 or > 1_500_000)
                        continue;
                    examined++;
                    var candidate = Score(reader, cursor + (ulong)offset);
                    Console.WriteLine($"Candidate 0x{candidate.Table:X} score {candidate.Score} people {candidate.PeopleCount}");
                    if (candidate.Score > best.Score)
                        best = candidate;
                }
                cursor += (ulong)size;
            }
        }
        return (best, examined);
    }

    private static bool LocalPointer(byte[] data, int offset, out ulong value)
    {
        value = BitConverter.ToUInt64(data, offset);
        return value > 0x10000 && value < 0x00007FFFFFFFFFFF && (value & 7) == 0;
    }

    private static bool InPrivate(List<MemoryRegion> regions, ulong address)
    {
        int low = 0;
        int high = regions.Count - 1;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            var region = regions[mid];
            if (address < region.Base)
                high = mid - 1;
            else if (address >= region.End)
                low = mid + 1;
            else
                return region.Type == Native.MemPrivate;
        }
        return false;
    }

    private static TableCandidate Score(ProcessReader reader, ulong table)
    {
        var counts = new Dictionary<string, long>();
        foreach (var (name, offset) in Slots.All)
        {
            if (!TryCount(reader, table + (ulong)offset, out long count))
                return new TableCandidate { Table = table, Score = 0, Counts = counts };
            counts[name] = count;
        }
        int score = 0;
        score += counts["Continent"] is >= 5 and <= 12 ? 10 : 0;
        score += counts["Region"] is >= 20 and <= 40 ? 10 : 0;
        score += counts["People"] is >= 20_000 and <= 1_500_000 ? 5 : 0;
        score += counts["Team"] is >= 5_000 and <= 400_000 ? 4 : 0;
        score += counts["Club"] is >= 1_000 and <= 200_000 ? 4 : 0;
        score += counts["Competition"] is >= 100 and <= 80_000 ? 3 : 0;
        score += counts["Nation"] is >= 100 and <= 500 ? 3 : 0;
        score += counts["Currency"] is >= 20 and <= 400 ? 2 : 0;
        score += counts["City"] is >= 1_000 and <= 500_000 ? 3 : 0;
        score += counts["Stadium"] is >= 1_000 and <= 300_000 ? 2 : 0;
        score += counts["Agreement"] is >= 0 and <= 5_000 ? 1 : 0;
        return new TableCandidate { Table = table, Score = score, Counts = counts };
    }

    private static bool TryCount(ProcessReader reader, ulong slotAddress, out long count)
    {
        count = -1;
        ulong? slot = reader.ReadU64(slotAddress);
        if (slot is null or 0)
            return false;
        ulong? vector = reader.ReadU64(slot.Value + 0x80);
        if (vector is null or 0)
            return false;
        ulong? start = reader.ReadU64(vector.Value);
        ulong? end = reader.ReadU64(vector.Value + 8);
        if (start is null || end is null || end <= start || ((end - start) & 7) != 0)
            return false;
        count = (long)((end.Value - start.Value) / 8);
        return count is >= 0 and <= 2_000_000;
    }
}

sealed class PeopleTable
{
    public ulong Slot { get; init; }
    public ulong Vector { get; init; }
    public ulong Start { get; init; }
    public ulong End { get; init; }
    public required ulong[] Pointers { get; init; }

    public static PeopleTable Read(ProcessReader reader, TableCandidate table)
    {
        ulong slot = reader.ReadU64(table.Table + 0x150) ?? throw new InvalidOperationException("People slot was not readable.");
        ulong vector = reader.ReadU64(slot + 0x80) ?? throw new InvalidOperationException("People vector was not readable.");
        ulong start = reader.ReadU64(vector) ?? throw new InvalidOperationException("People start was not readable.");
        ulong end = reader.ReadU64(vector + 8) ?? throw new InvalidOperationException("People end was not readable.");
        long count = (long)((end - start) / 8);
        if (count is < 1 or > 2_000_000)
            throw new InvalidOperationException($"People table count {count} is outside the safety cap.");
        var pointers = new ulong[count];
        const int chunkSlots = 100_000;
        for (long index = 0; index < count; index += chunkSlots)
        {
            int slots = (int)Math.Min(chunkSlots, count - index);
            byte[]? bytes = reader.Read(start + (ulong)index * 8, slots * 8)
                ?? throw new InvalidOperationException("The people pointer table could not be read.");
            for (int slotIndex = 0; slotIndex < slots; slotIndex++)
                pointers[index + slotIndex] = BitConverter.ToUInt64(bytes, slotIndex * 8);
        }
        return new PeopleTable { Slot = slot, Vector = vector, Start = start, End = end, Pointers = pointers };
    }
}

sealed class NameHit
{
    public int Offset { get; init; }
    public string Layout { get; init; } = "";
    public int Hits { get; init; }
}

sealed class NameSample
{
    public uint Uid { get; init; }
    public string First { get; init; } = "";
    public string Last { get; init; } = "";
    public string Common { get; init; } = "";
}

sealed class NameProbeResult
{
    public int? FirstOffset { get; init; }
    public int? LastOffset { get; init; }
    public int? CommonOffset { get; init; }
    public string Layout { get; init; } = "";
    public int UidNonZero { get; init; }
    public int UidUnique { get; init; }
    public int SampleCount { get; init; }
    public required List<NameHit> Hits { get; init; }
    public required List<NameSample> Samples { get; init; }
}

static class NameProbe
{
    public static NameProbeResult Run(ProcessReader reader, ulong[] pointers)
    {
        var samples = Sample(pointers, 40);
        var hits = new List<NameHit>();
        foreach (int offset in new[] { 0x40, 0x48, 0x50, 0x58, 0x60, 0x68, 0x70, 0x78 })
        {
            foreach (string layout in new[] { "double-len", "single-len" })
            {
                int found = samples.Count(pointer => Plausible(ReadName(reader, pointer, offset, layout)));
                if (found > 0)
                    hits.Add(new NameHit { Offset = offset, Layout = layout, Hits = found });
            }
        }
        hits.Sort((left, right) => right.Hits.CompareTo(left.Hits));
        var uids = samples.Select(pointer => reader.ReadU32(pointer + 0x0C) ?? 0).ToArray();
        int nonzero = uids.Count(uid => uid > 0);
        int unique = uids.Where(uid => uid > 0).Distinct().Count();
        var bestLayout = hits.FirstOrDefault()?.Layout ?? "";
        int? first = OffsetAt(hits, bestLayout, 0x50);
        int? last = OffsetAt(hits, bestLayout, 0x58);
        int? common = OffsetAt(hits, bestLayout, 0x60);
        var shown = new List<NameSample>();
        if (first is not null && last is not null)
        {
            foreach (ulong pointer in samples.Take(8))
            {
                shown.Add(new NameSample
                {
                    Uid = reader.ReadU32(pointer + 0x0C) ?? 0,
                    First = ReadName(reader, pointer, first.Value, bestLayout) ?? "",
                    Last = ReadName(reader, pointer, last.Value, bestLayout) ?? "",
                    Common = common is null ? "" : ReadName(reader, pointer, common.Value, bestLayout) ?? "",
                });
            }
        }
        return new NameProbeResult
        {
            FirstOffset = first,
            LastOffset = last,
            CommonOffset = common,
            Layout = bestLayout,
            UidNonZero = nonzero,
            UidUnique = unique,
            SampleCount = samples.Count,
            Hits = hits,
            Samples = shown,
        };
    }

    private static int? OffsetAt(List<NameHit> hits, string layout, int offset)
    {
        var hit = hits.FirstOrDefault(item => item.Layout == layout && item.Offset == offset);
        return hit is { Hits: >= 20 } ? offset : null;
    }

    public static string? ReadName(ProcessReader reader, ulong person, int offset, string layout)
    {
        ulong? first = reader.ReadU64(person + (ulong)offset);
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
        if (length is null or 0 or > 96)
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
        return Plausible(value) ? value : null;
    }

    private static bool Plausible(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length is < 1 or > 40)
            return false;
        if (value.Any(char.IsControl))
            return false;
        int letters = value.Count(char.IsLetter);
        return letters >= 1 && letters * 2 >= value.Length;
    }

    private static List<ulong> Sample(ulong[] pointers, int count)
    {
        var chosen = new List<ulong>();
        if (pointers.Length == 0)
            return chosen;
        for (int index = 0; index < count; index++)
        {
            int position = (int)((long)index * pointers.Length / count);
            ulong pointer = pointers[position];
            if (pointer != 0)
                chosen.Add(pointer);
        }
        return chosen;
    }
}

sealed class TypeCount
{
    public string CompleteName { get; init; } = "";
    public int DynamicOffset { get; init; }
    public int Count { get; init; }
    public bool Player { get; init; }
}

sealed class CensusStats
{
    public int TotalPointers { get; init; }
    public int ValidPersons { get; init; }
    public int Players { get; init; }
    public int NonPlayers { get; init; }
    public int InvalidPointers { get; init; }
    public int UnknownTypes { get; init; }
}

sealed class CensusResult
{
    public required CensusStats Stats { get; init; }
    public required List<TypeCount> Types { get; init; }
    public required List<PersonRecord> Players { get; init; }
    public required List<UnknownNote> UnknownNotes { get; init; }
}

sealed class UnknownNote
{
    public string Note { get; init; } = "";
    public int Count { get; init; }
}

static class Census
{
    public static CensusResult Run(ProcessReader reader, List<ModuleInfo> modules, ulong[] pointers, NameProbeResult probe)
    {
        var cache = new Dictionary<ulong, Classification>();
        var unknownNotes = new Dictionary<string, int>();
        var records = new List<PersonRecord>();
        int invalid = 0;
        int unknown = 0;
        int valid = 0;
        int players = 0;
        int nonPlayers = 0;
        var typeCounts = new Dictionary<(string Name, int Offset, bool Player), int>();
        string layout = probe.Layout;
        int first = probe.FirstOffset ?? 0;
        int last = probe.LastOffset ?? 0;

        for (int index = 0; index < pointers.Length; index++)
        {
            if (index > 0 && index % 50000 == 0)
                Console.WriteLine($"  classified {index}/{pointers.Length}");
            ulong person = pointers[index];
            if (person == 0 || (person & 7) != 0)
            {
                invalid++;
                continue;
            }
            ulong? vtable = reader.ReadU64(person);
            if (vtable is null or 0)
            {
                invalid++;
                continue;
            }
            if (!cache.TryGetValue(vtable.Value, out var classification))
            {
                classification = Classify(reader, modules, person, vtable.Value);
                cache[vtable.Value] = classification;
            }
            if (!classification.Known)
            {
                unknown++;
                unknownNotes[classification.Note] = unknownNotes.GetValueOrDefault(classification.Note) + 1;
                continue;
            }
            valid++;
            typeCounts[(classification.CompleteName, classification.DynamicOffset, classification.IsPlayer)] =
                typeCounts.GetValueOrDefault((classification.CompleteName, classification.DynamicOffset, classification.IsPlayer)) + 1;
            if (!classification.IsPlayer)
            {
                nonPlayers++;
                continue;
            }
            players++;
            uint uid = reader.ReadU32(person + 0x0C) ?? 0;
            if (uid == 0)
            {
                invalid++;
                players--;
                valid--;
                continue;
            }
            records.Add(new PersonRecord(
                person,
                uid,
                NameProbe.ReadName(reader, person, first, layout) ?? "",
                NameProbe.ReadName(reader, person, last, layout) ?? "",
                true,
                classification.CompleteName));
        }

        return new CensusResult
        {
            Stats = new CensusStats
            {
                TotalPointers = pointers.Length,
                ValidPersons = valid,
                Players = records.Count,
                NonPlayers = nonPlayers,
                InvalidPointers = invalid,
                UnknownTypes = unknown,
            },
            Types = typeCounts
                .Select(pair => new TypeCount
                {
                    CompleteName = pair.Key.Name,
                    DynamicOffset = pair.Key.Offset,
                    Player = pair.Key.Player,
                    Count = pair.Value,
                })
                .ToList(),
            Players = records,
            UnknownNotes = unknownNotes
                .Select(pair => new UnknownNote { Note = pair.Key, Count = pair.Value })
                .OrderByDescending(note => note.Count)
                .ToList(),
        };
    }

    private static Classification Classify(ProcessReader reader, List<ModuleInfo> modules, ulong person, ulong vtable)
    {
        if (TryReadCol(reader, modules, vtable) is not CompleteObjectLocator subobject)
            return new Classification(false, "", 0, false, "subobject RTTI rejected");
        ulong completeAddress = subobject.Offset == 0 ? person : person - (ulong)subobject.Offset;
        ulong? completeVtable = reader.ReadU64(completeAddress);
        if (completeVtable is null)
            return new Classification(false, subobject.Name, subobject.Offset, false, "complete object unreadable");
        if (TryReadCol(reader, modules, completeVtable.Value) is not CompleteObjectLocator complete)
            return ClassifyFromSubobject(subobject, "complete RTTI rejected");
        if (complete.Offset != 0)
            return ClassifyFromSubobject(subobject, $"complete offset 0x{complete.Offset:X}");
        bool player = IsPlayerName(complete.Name);
        return new Classification(true, complete.Name, subobject.Offset, player, "");
    }

    private static Classification ClassifyFromSubobject(CompleteObjectLocator subobject, string note)
    {
        if (!subobject.Name.Contains("@db@@", StringComparison.Ordinal))
            return new Classification(false, subobject.Name, subobject.Offset, false, note);
        return new Classification(true, subobject.Name, subobject.Offset, IsPlayerName(subobject.Name), note);
    }

    private static bool IsPlayerName(string name)
    {
        return name.Contains("ACTUAL_PLAYER", StringComparison.Ordinal)
            || name.Contains("VIRTUAL_PLAYER", StringComparison.Ordinal);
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
        byte[]? bytes = reader.Read(address, 128);
        if (bytes is null)
            return null;
        int end = Array.IndexOf(bytes, (byte)0);
        if (end <= 0)
            return null;
        return Encoding.ASCII.GetString(bytes, 0, end);
    }

    private readonly record struct CompleteObjectLocator(string Name, int Offset);

    private readonly record struct Classification(bool Known, string CompleteName, int DynamicOffset, bool IsPlayer, string Note);
}
