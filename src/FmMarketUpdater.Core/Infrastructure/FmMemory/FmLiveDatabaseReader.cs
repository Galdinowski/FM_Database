using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

/// <summary>
/// Read-only census of the FM26 people vector in game_plugin.dll.
/// Offsets below were measured on file version 6000.0.52.8888375
/// (SHA-256 3653C97F9CCEC2BE28EDC4FAAE67304B5B6C26733F2F07DEA3E7C591D3B9FF73):
/// people slot +0x150, vector +0x80, UID +0x0C, first name +0x50, surname +0x58,
/// common name +0x60 (empty for most people). Current club comes from the team
/// pointer at person-0x158, or the contract team at registration+0x10.
/// Club slot +0x0F8, same vector, UID +0x0C, full name +0xC0, short name +0xC8
/// (single length-prefixed UTF-8). A different executable is accepted only when
/// the same structural score and the name samples succeed.
/// </summary>
public sealed class FmLiveDatabaseReader : IFmLiveDatabase
{
    public const string MeasuredSha256 = "3653C97F9CCEC2BE28EDC4FAAE67304B5B6C26733F2F07DEA3E7C591D3B9FF73";

    public Task<FmLiveDatabaseSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
            throw new InvalidOperationException("A leitura da database do FM só funciona no Windows, com o fm.exe aberto.");
        return Task.Run(() => Read(cancellationToken), cancellationToken);
    }

    private static FmLiveDatabaseSnapshot Read(CancellationToken cancellationToken)
    {
        var process = Process.GetProcessesByName("fm").FirstOrDefault()
            ?? throw new InvalidOperationException("fm.exe não está em execução. Abre o Football Manager com a database carregada.");
        using (process)
        {
            string exePath = process.MainModule?.FileName
                ?? throw new InvalidOperationException("O caminho do fm.exe não pôde ser lido.");
            var version = FileVersionInfo.GetVersionInfo(exePath);
            string sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exePath)));
            using var reader = ProcessReader.Open(process.Id);
            var modules = reader.Modules();
            var plugin = modules.FirstOrDefault(module => module.Name.Equals("game_plugin.dll", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("game_plugin.dll não está carregado. A database ainda não entrou na memória.");
            cancellationToken.ThrowIfCancellationRequested();
            var table = OffsetTableScanner.Find(reader, reader.Regions(), plugin, sha256 == MeasuredSha256, cancellationToken);
            if (table.Score < 35 || table.PeopleCount < 1000)
                throw new InvalidOperationException("A tabela global de pessoas não validou nesta build do FM.");
            var people = PeopleTable.Read(reader, table);
            cancellationToken.ThrowIfCancellationRequested();
            var teams = Census.ReadClubTeams(reader, PeopleTable.ReadSlot(reader, table.Table + (ulong)FmPlayerLayout.TeamSlot, "times"), cancellationToken);
            var players = Census.Read(reader, modules, people, teams.ClubByTeam, cancellationToken);
            if (players.Count(DatabaseMapJoiner.IsNamedActual) < 1000)
                throw new InvalidOperationException("A tabela foi encontrada, mas os nomes dos jogadores não validaram nesta build.");
            var clubs = Census.ReadClubs(reader, modules, PeopleTable.ReadSlot(reader, table.Table + 0x0F8, "clubes"), teams.ByClub, cancellationToken);
            return new FmLiveDatabaseSnapshot(
                version.FileVersion ?? "",
                version.ProductVersion ?? "",
                sha256,
                people.Length,
                players,
                clubs);
        }
    }
}

static class OffsetTableScanner
{
    public static TableCandidate Find(
        ProcessReader reader,
        List<MemoryRegion> regions,
        ModuleInfo plugin,
        bool knownBuild,
        CancellationToken cancellationToken)
    {
        TableCandidate best = new();
        foreach (ulong limit in knownBuild ? [0x0520_0000UL] : new ulong[] { 0x0520_0000, plugin.Size })
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = ScanWindow(reader, regions, plugin, limit, limit == plugin.Size, cancellationToken);
            if (candidate.Score > best.Score)
                best = candidate;
            if (best.Score >= 35)
                break;
        }

        return best;
    }

    private static TableCandidate ScanWindow(
        ProcessReader reader,
        List<MemoryRegion> regions,
        ModuleInfo plugin,
        ulong window,
        bool writableOnly,
        CancellationToken cancellationToken)
    {
        TableCandidate best = new();
        ulong windowEnd = plugin.Base + window;
        foreach (var region in regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
                    var candidate = Score(reader, cursor + (ulong)offset);
                    if (candidate.Score > best.Score)
                        best = candidate;
                }

                cursor += (ulong)size;
            }
        }

        return best;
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

static class PeopleTable
{
    public static ulong[] Read(ProcessReader reader, TableCandidate table) =>
        ReadSlot(reader, table.Table + 0x150, "pessoas");

    public static ulong[] ReadSlot(ProcessReader reader, ulong slotAddress, string label)
    {
        ulong slot = reader.ReadU64(slotAddress) ?? throw new InvalidOperationException($"O slot de {label} não pôde ser lido.");
        ulong vector = reader.ReadU64(slot + 0x80) ?? throw new InvalidOperationException($"O vetor de {label} não pôde ser lido.");
        ulong start = reader.ReadU64(vector) ?? throw new InvalidOperationException($"O início da tabela de {label} não pôde ser lido.");
        ulong end = reader.ReadU64(vector + 8) ?? throw new InvalidOperationException($"O fim da tabela de {label} não pôde ser lido.");
        long count = (long)((end - start) / 8);
        if (count is < 1 or > 2_000_000)
            throw new InvalidOperationException($"A tabela de {label} tem {count} ponteiros, fora do limite de segurança.");
        var pointers = new ulong[count];
        const int chunkSlots = 100_000;
        for (long index = 0; index < count; index += chunkSlots)
        {
            int slots = (int)Math.Min(chunkSlots, count - index);
            byte[] bytes = reader.Read(start + (ulong)index * 8, slots * 8)
                ?? throw new InvalidOperationException($"A tabela de {label} não pôde ser lida.");
            for (int slotIndex = 0; slotIndex < slots; slotIndex++)
                pointers[index + slotIndex] = BitConverter.ToUInt64(bytes, slotIndex * 8);
        }

        return pointers;
    }
}

static class Census
{
    public static List<FmMappedPlayer> Read(
        ProcessReader reader,
        List<ModuleInfo> modules,
        ulong[] pointers,
        IReadOnlyDictionary<ulong, uint> clubByTeam,
        CancellationToken cancellationToken)
    {
        var cache = new Dictionary<ulong, Classification>();
        var players = new List<FmMappedPlayer>();
        for (int index = 0; index < pointers.Length; index++)
        {
            if ((index & 8191) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            ulong person = pointers[index];
            if (person == 0 || (person & 7) != 0)
                continue;
            ulong? vtable = reader.ReadU64(person);
            if (vtable is null or 0)
                continue;
            if (!cache.TryGetValue(vtable.Value, out var classification))
            {
                classification = Classify(reader, modules, person, vtable.Value);
                cache[vtable.Value] = classification;
            }

            if (!classification.IsPlayer)
                continue;
            uint uid = reader.ReadU32(person + 0x0C) ?? 0;
            if (uid == 0)
                continue;
            players.Add(new FmMappedPlayer(
                uid,
                ReadName(reader, person, 0x50) ?? "",
                ReadName(reader, person, 0x58) ?? "",
                classification.Name,
                ReadCommon(reader, person) ?? "",
                CurrentClub(reader, person, clubByTeam)));
        }

        return players;
    }

    public readonly record struct TeamCensus(Dictionary<uint, ClubTeams> ByClub, Dictionary<ulong, uint> ClubByTeam);

    public static TeamCensus ReadClubTeams(ProcessReader reader, ulong[] teams, CancellationToken cancellationToken)
    {
        var femaleByCompetition = new Dictionary<ulong, bool>();
        var byClub = new Dictionary<uint, (int Reputation, int Teams, int Female)>();
        var clubByTeam = new Dictionary<ulong, uint>();
        int teamCount = 0;
        int femaleCount = 0;
        for (int index = 0; index < teams.Length; index++)
        {
            if ((index & 8191) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            ulong team = teams[index];
            if (team < 0x10000 || (team & 7) != 0)
                continue;
            ulong? club = reader.ReadU64(team + FmPlayerLayout.TeamClub);
            if (club is null or < 0x10000 || (club.Value & 7) != 0)
                continue;
            uint clubUid = reader.ReadU32(club.Value + 0x0C) ?? 0;
            if (clubUid == 0)
                continue;
            clubByTeam[team] = clubUid;
            int reputation = reader.ReadU16(team + FmPlayerLayout.TeamReputation) ?? 0;
            bool female = false;
            ulong? competition = reader.ReadU64(team + FmPlayerLayout.TeamCompetition);
            if (competition is >= 0x10000 && (competition.Value & 7) == 0)
            {
                if (!femaleByCompetition.TryGetValue(competition.Value, out female))
                {
                    female = reader.ReadU8(competition.Value + FmPlayerLayout.CompetitionGender) == 1;
                    femaleByCompetition[competition.Value] = female;
                }
            }

            teamCount++;
            if (female)
                femaleCount++;
            byClub.TryGetValue(clubUid, out var entry);
            byClub[clubUid] = (Math.Max(entry.Reputation, reputation), entry.Teams + 1, entry.Female + (female ? 1 : 0));
        }

        bool trustGender = femaleCount * 5 <= teamCount * 2;
        var byClubId = byClub.ToDictionary(
            pair => pair.Key,
            pair => new ClubTeams(pair.Value.Reputation, trustGender && pair.Value.Female > 0 && pair.Value.Female == pair.Value.Teams));
        return new TeamCensus(byClubId, clubByTeam);
    }

    public static List<FmMappedClub> ReadClubs(
        ProcessReader reader,
        List<ModuleInfo> modules,
        ulong[] pointers,
        IReadOnlyDictionary<uint, ClubTeams> teams,
        CancellationToken cancellationToken)
    {
        if (pointers.Length is < 1_000 or > 200_000)
            throw new InvalidOperationException($"A tabela de clubes tem {pointers.Length} ponteiros, fora da faixa medida.");

        var cache = new Dictionary<ulong, bool>();
        int sampleClubs = 0;
        int sampleSeen = 0;
        for (int index = 0; index < 40; index++)
        {
            ulong pointer = pointers[(int)((long)index * pointers.Length / 40)];
            if (pointer == 0 || (pointer & 7) != 0)
                continue;
            sampleSeen++;
            if (IsClub(reader, modules, pointer, cache))
                sampleClubs++;
        }

        if (sampleSeen < 30 || sampleClubs < 30)
            throw new InvalidOperationException("A tabela de clubes não validou o tipo CLUB nesta build do FM.");

        var clubs = new List<FmMappedClub>();
        for (int index = 0; index < pointers.Length; index++)
        {
            if ((index & 8191) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            ulong club = pointers[index];
            if (club == 0 || (club & 7) != 0)
                continue;
            if (!IsClub(reader, modules, club, cache))
                continue;
            uint uid = reader.ReadU32(club + 0x0C) ?? 0;
            if (uid == 0)
                continue;
            string full = ReadLengthPrefixed(reader, club, 0xC0) ?? "";
            string shortName = ReadLengthPrefixed(reader, club, 0xC8) ?? "";
            if (!full.Any(char.IsLetter) && !shortName.Any(char.IsLetter))
                continue;
            teams.TryGetValue(uid, out var squad);
            clubs.Add(new FmMappedClub(uid, full, shortName, squad.Reputation, squad.Women));
        }

        if (clubs.Count < 1000)
            throw new InvalidOperationException("A tabela de clubes foi encontrada, mas os nomes não validaram nesta build.");
        return clubs;
    }

    private static bool IsClub(ProcessReader reader, List<ModuleInfo> modules, ulong club, Dictionary<ulong, bool> cache)
    {
        ulong? vtable = reader.ReadU64(club);
        if (vtable is null or 0)
            return false;
        if (!cache.TryGetValue(vtable.Value, out var isClub))
        {
            var type = TryReadCol(reader, modules, vtable.Value);
            isClub = type?.Name.Contains("CLUB@db@@", StringComparison.Ordinal) == true;
            cache[vtable.Value] = isClub;
        }

        return isClub;
    }

    private static string? ReadLengthPrefixed(ProcessReader reader, ulong club, int offset)
    {
        ulong? text = reader.ReadU64(club + (ulong)offset);
        if (text is null or 0)
            return null;
        uint? length = reader.ReadU32(text.Value);
        if (length is null or 0 or > 96)
            return null;
        byte[]? bytes = reader.Read(text.Value + 4, (int)length.Value);
        if (bytes is null)
            return null;
        string value = Encoding.UTF8.GetString(bytes);
        if (value.Any(char.IsControl) || !value.Any(char.IsLetter))
            return null;
        return value;
    }

    private static Classification Classify(ProcessReader reader, List<ModuleInfo> modules, ulong person, ulong vtable)
    {
        if (TryReadCol(reader, modules, vtable) is not CompleteObjectLocator subobject)
            return Classification.None;
        ulong completeAddress = subobject.Offset == 0 ? person : person - (ulong)subobject.Offset;
        ulong? completeVtable = reader.ReadU64(completeAddress);
        if (completeVtable is not null &&
            TryReadCol(reader, modules, completeVtable.Value) is CompleteObjectLocator complete &&
            complete.Offset == 0)
            return new Classification(complete.Name, IsPlayerName(complete.Name));
        if (!subobject.Name.Contains("@db@@", StringComparison.Ordinal))
            return Classification.None;
        return new Classification(subobject.Name, IsPlayerName(subobject.Name));
    }

    private static bool IsPlayerName(string name) =>
        name.Contains("ACTUAL_PLAYER", StringComparison.Ordinal)
        || name.Contains("VIRTUAL_PLAYER", StringComparison.Ordinal);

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

    private static string? ReadName(ProcessReader reader, ulong person, int offset)
    {
        ulong? entry = reader.ReadU64(person + (ulong)offset);
        if (entry is null or 0)
            return null;
        ulong? text = reader.ReadU64(entry.Value);
        if (text is null or 0)
            return null;
        uint? length = reader.ReadU32(text.Value);
        if (length is null or 0 or > 96)
            return null;
        byte[]? bytes = reader.Read(text.Value + 4, (int)length.Value);
        if (bytes is null)
            return null;
        string value = Encoding.UTF8.GetString(bytes);
        if (value.Any(char.IsControl) || !value.Any(char.IsLetter))
            return null;
        return value;
    }

    private static string? ReadCommon(ProcessReader reader, ulong person)
    {
        string? value = ReadName(reader, person, 0x60);
        if (value is null || value.Length > 40 || value.Any(char.IsDigit))
            return null;
        int words = NameNormalizer.Tokens(value).Count;
        return words is 0 or > 4 ? null : value;
    }

    private static long CurrentClub(ProcessReader reader, ulong person, IReadOnlyDictionary<ulong, uint> clubByTeam)
    {
        if (clubByTeam.Count == 0 || person <= 0x158)
            return 0;
        ulong playing = reader.ReadU64(person - 0x158) ?? 0;
        if (clubByTeam.TryGetValue(playing, out uint playingClub))
            return playingClub;
        ulong? registration = reader.ReadU64(person + (ulong)FmPlayerLayout.Registration);
        if (registration is null or < 0x10000 || (registration.Value & 7) != 0)
            return 0;
        ulong team = reader.ReadU64(registration.Value + 0x10) ?? 0;
        return clubByTeam.TryGetValue(team, out uint contracted) ? contracted : 0;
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

    public readonly record struct ClubTeams(int Reputation, bool Women);
    private readonly record struct CompleteObjectLocator(string Name, int Offset);
    private readonly record struct Classification(string Name, bool IsPlayer)
    {
        public static Classification None => new("", false);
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

    public static ProcessReader Open(int pid) => Open(pid, write: false);

    public static ProcessReader Open(int pid, bool write)
    {
        uint access = write ? Native.ProcessAccess | Native.ProcessWrite : Native.ProcessAccess;
        nint handle = OpenProcess(access, false, pid);
        if (handle == 0)
        {
            string mode = write ? "para gravar" : "só para leitura";
            throw new InvalidOperationException($"Não foi possível abrir o fm.exe {mode} (erro {Marshal.GetLastWin32Error()}). A API precisa da mesma permissão do jogo.");
        }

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

    public int? ReadI32(ulong address)
    {
        var bytes = Read(address, 4);
        return bytes is null ? null : BitConverter.ToInt32(bytes);
    }

    public ushort? ReadU16(ulong address)
    {
        var bytes = Read(address, 2);
        return bytes is null ? null : BitConverter.ToUInt16(bytes);
    }

    public short? ReadI16(ulong address)
    {
        var bytes = Read(address, 2);
        return bytes is null ? null : BitConverter.ToInt16(bytes);
    }

    public byte? ReadU8(ulong address)
    {
        var bytes = Read(address, 1);
        return bytes is null ? null : bytes[0];
    }

    public void Write(ulong address, ReadOnlySpan<byte> data)
    {
        if (data.Length == 0 || address > 0x00007FFFFFFFFFFF)
            throw new InvalidOperationException("Endereço de gravação inválido.");
        var buffer = data.ToArray();
        if (!WriteProcessMemory(_handle, (nint)address, buffer, buffer.Length, out int written) || written != buffer.Length)
            throw new InvalidOperationException($"Não foi possível gravar no fm.exe (erro {Marshal.GetLastWin32Error()}). A API precisa da mesma permissão do jogo.");
    }

    public List<ModuleInfo> Modules()
    {
        var handles = new nint[2048];
        if (!EnumProcessModulesEx(_handle, handles, handles.Length * nint.Size, out int needed, Native.ListModulesAll))
            throw new InvalidOperationException($"Não foi possível enumerar os módulos do fm.exe (erro {Marshal.GetLastWin32Error()}).");
        int count = Math.Min(needed / nint.Size, handles.Length);
        var modules = new List<ModuleInfo>();
        foreach (nint module in handles.Take(count))
        {
            var nameBuffer = new char[1024];
            int length = GetModuleBaseNameW(_handle, module, nameBuffer, nameBuffer.Length);
            if (length <= 0 || !GetModuleInformation(_handle, module, out ModuleInformation info, Marshal.SizeOf<ModuleInformation>()))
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
            if (VirtualQueryEx(_handle, (nint)address, out MemoryBasicInformation info, Marshal.SizeOf<MemoryBasicInformation>()) == 0)
                break;
            ulong size = (ulong)info.RegionSize;
            if (size == 0)
                break;
            if (info.State == Native.MemCommit && (info.Protect & (Native.PageNoAccess | Native.PageGuard)) == 0)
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
    private static extern bool WriteProcessMemory(nint process, nint address, byte[] buffer, int size, out int written);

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

static class Native
{
    public const uint ProcessAccess = 0x1410;
    public const uint ProcessWrite = 0x0028;
    public const uint MemCommit = 0x1000;
    public const uint MemPrivate = 0x20000;
    public const uint PageNoAccess = 0x01;
    public const uint PageGuard = 0x100;
    public const int ListModulesAll = 0x03;
}
