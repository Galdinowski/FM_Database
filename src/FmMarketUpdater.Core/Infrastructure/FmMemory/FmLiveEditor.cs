using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

public sealed class FmLiveEditor : IFmLiveEditor
{
    readonly SemaphoreSlim _gate = new(1, 1);
    RosterCache? _cache;

    public Task<FmEditorRoster> LoadRosterAsync(bool refresh, CancellationToken cancellationToken) =>
        Task.Run(() => LoadRoster(refresh, cancellationToken), cancellationToken);

    public Task<FmPlayerSheet> ReadAsync(uint uid, CancellationToken cancellationToken) =>
        Task.Run(() => WithGame(write: false, game =>
        {
            var cache = RequireCache(game);
            if (!cache.ByUid.TryGetValue(uid, out ulong person))
                throw new InvalidOperationException("Esse jogador não está no elenco lido. Leia o elenco de novo.");
            if ((game.Reader.ReadU32(person + 0x0C) ?? 0) != uid)
            {
                _cache = null;
                throw new InvalidOperationException("O jogador mudou de endereço. Leia o elenco de novo.");
            }

            return ReadSheet(game.Reader, uid, person, cache);
        }, cancellationToken), cancellationToken);

    public Task<FmPlayerSheet> WriteAsync(uint uid, FmPlayerWrite write, CancellationToken cancellationToken) =>
        Task.Run(() => WithGame(write: true, game =>
        {
            var cache = RequireCache(game);
            if (!cache.ByUid.TryGetValue(uid, out ulong person))
                throw new InvalidOperationException("Esse jogador não está no elenco lido. Leia o elenco de novo.");
            if ((game.Reader.ReadU32(person + 0x0C) ?? 0) != uid)
            {
                _cache = null;
                throw new InvalidOperationException("O jogador mudou de endereço. Leia o elenco de novo.");
            }

            Apply(game.Reader, uid, person, write, cache);
            return ReadSheet(game.Reader, uid, person, cache);
        }, cancellationToken), cancellationToken);

    public Task<FmClubSheet> ReadClubAsync(uint uid, CancellationToken cancellationToken) =>
        Task.Run(() => WithGame(write: false, game =>
        {
            var cache = RequireCache(game);
            var (club, team) = LocateClub(game.Reader, cache, uid);
            return FmClubMemory.Read(game.Reader, uid, club, team);
        }, cancellationToken), cancellationToken);

    public Task<FmClubSheet> WriteClubAsync(uint uid, FmClubWrite write, CancellationToken cancellationToken) =>
        Task.Run(() => WithGame(write: true, game =>
        {
            var cache = RequireCache(game);
            var (club, team) = LocateClub(game.Reader, cache, uid);
            FmClubMemory.Apply(game.Reader, club, team, write);
            return FmClubMemory.Read(game.Reader, uid, club, team);
        }, cancellationToken), cancellationToken);

    static (ulong Club, ulong Team) LocateClub(ProcessReader reader, RosterCache cache, uint uid)
    {
        if (!cache.SeniorByClub.TryGetValue(uid, out uint teamUid) || !cache.ByTeam.TryGetValue(teamUid, out var target))
            throw new InvalidOperationException("Esse clube não está no elenco lido. Leia o elenco de novo.");
        ulong club = reader.ReadU64(FmPlayerLayout.At(target.Address, FmPlayerLayout.TeamClub)) ?? 0;
        if (club < 0x10000 || (club & 7) != 0 || (reader.ReadU32(club + 0x0C) ?? 0) != uid)
            throw new InvalidOperationException("O clube mudou de endereço. Leia o elenco de novo.");
        return (club, target.Address);
    }

    FmEditorRoster LoadRoster(bool refresh, CancellationToken cancellationToken)
    {
        _gate.Wait(cancellationToken);
        try
        {
            using var game = GameSession.Open(write: false);
            if (!refresh && _cache is { } hit && hit.Pid == game.Pid && SamePeople(game.Reader, hit))
                return hit.Roster;
            cancellationToken.ThrowIfCancellationRequested();
            _cache = Build(game, cancellationToken);
            return _cache.Roster;
        }
        finally
        {
            _gate.Release();
        }
    }

    T WithGame<T>(bool write, Func<GameSession, T> action, CancellationToken cancellationToken)
    {
        _gate.Wait(cancellationToken);
        try
        {
            using var game = GameSession.Open(write);
            return action(game);
        }
        finally
        {
            _gate.Release();
        }
    }

    RosterCache RequireCache(GameSession game)
    {
        if (_cache is not { } cache || cache.Pid != game.Pid || !SamePeople(game.Reader, cache))
        {
            _cache = null;
            throw new InvalidOperationException("O elenco do FM mudou. Leia o elenco de novo.");
        }

        return cache;
    }

    static bool SamePeople(ProcessReader reader, RosterCache cache)
    {
        try
        {
            return PeopleStart(reader, cache.Table) == cache.PeopleStart;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    RosterCache Build(GameSession game, CancellationToken cancellationToken)
    {
        string exePath = game.Process.MainModule?.FileName
            ?? throw new InvalidOperationException("O caminho do fm.exe não pôde ser lido.");
        var version = FileVersionInfo.GetVersionInfo(exePath);
        string sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exePath)));
        var plugin = game.Reader.Modules().FirstOrDefault(module => module.Name.Equals("game_plugin.dll", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("game_plugin.dll não está carregado. Abre um save com a database na memória.");
        var (table, people) = ReadPeople(game.Reader, plugin, sha256, cancellationToken);
        var squads = IndexSquads(game.Reader, table, cancellationToken);
        var vtables = new Dictionary<ulong, int?>();
        var byUid = new Dictionary<uint, ulong>();
        var indexed = new List<(ulong Person, int Dynamic, int CurrentAbility)>();
        var players = new List<FmEditorPlayer>();
        for (int index = 0; index < people.Pointers.Length; index++)
        {
            if ((index & 8191) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            ulong person = people.Pointers[index];
            if (person < 0x10000 || (person & 7) != 0)
                continue;
            int? dynamic = DynamicOffset(game.Reader, person, vtables);
            if (dynamic is not (FmPlayerLayout.PlayerDynamic or FmPlayerLayout.PlayerStaffDynamic))
                continue;
            short? ca = game.Reader.ReadI16(FmPlayerLayout.AbilityAddress(person, dynamic.Value, potential: false));
            short? pa = game.Reader.ReadI16(FmPlayerLayout.AbilityAddress(person, dynamic.Value, potential: true));
            if (ca is null or < 1 or > 200 || pa is null or < 1 or > 200)
                continue;
            uint uid = game.Reader.ReadU32(person + 0x0C) ?? 0;
            string name = ReadPersonName(game.Reader, person);
            if (uid == 0 || !name.Any(char.IsLetter) || !byUid.TryAdd(uid, person))
                continue;
            ulong playing = game.Reader.ReadU64(FmPlayerLayout.At(person, -0x158)) ?? 0;
            ulong team = playing != 0 && squads.ByAddress.ContainsKey(playing)
                ? playing
                : ContractTeam(game.Reader, person);
            uint clubUid = 0;
            uint teamUid = 0;
            if (team != 0 && squads.ByAddress.TryGetValue(team, out var membership))
            {
                clubUid = membership.ClubUid;
                teamUid = membership.TeamUid;
            }

            players.Add(new FmEditorPlayer(uid, name, ca.Value, pa.Value, clubUid, teamUid));
            indexed.Add((person, dynamic.Value, ca.Value));
        }

        if (players.Count < 1000)
            throw new InvalidOperationException("A tabela foi encontrada, mas os jogadores não validaram nesta build.");
        players.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        var profile = FmProfileMemory.Calibrate(game.Reader, indexed, cancellationToken);
        var loans = FmLoanIndex.Find(game.Reader, plugin, cancellationToken);
        var roster = new FmEditorRoster(version.FileVersion ?? "", players.Count, players, squads.Clubs);
        var clubOfTeam = new Dictionary<ulong, uint>(squads.ByAddress.Count);
        foreach (var (address, membership) in squads.ByAddress)
            clubOfTeam[address] = membership.ClubUid;
        return new RosterCache(game.Pid, table, people.Start, roster, byUid, squads.ByTeam, squads.SeniorByClub, squads.Labels, clubOfTeam, profile, loans);
    }

    static (ulong Table, EditorPeople People) ReadPeople(ProcessReader reader, ModuleInfo plugin, string sha256, CancellationToken cancellationToken)
    {
        if (sha256.Equals(FmLiveDatabaseReader.MeasuredSha256, StringComparison.OrdinalIgnoreCase))
        {
            ulong knownTable = plugin.Base + FmPlayerLayout.MeasuredTableRva;
            try
            {
                var pointers = PeopleTable.Read(reader, new TableCandidate { Table = knownTable });
                if (pointers.Length is >= 20_000 and <= 1_500_000)
                    return (knownTable, new EditorPeople(PeopleStart(reader, knownTable), pointers));
            }
            catch (InvalidOperationException)
            {
            }
        }

        var regions = reader.Regions();
        bool knownBuild = sha256.Equals(FmLiveDatabaseReader.MeasuredSha256, StringComparison.OrdinalIgnoreCase);
        var found = OffsetTableScanner.Find(reader, regions, plugin, knownBuild, cancellationToken);
        if (found.Score < 35 || found.PeopleCount < 1000)
            throw new InvalidOperationException("A tabela global de pessoas não validou nesta build do FM.");
        return (found.Table, new EditorPeople(PeopleStart(reader, found.Table), PeopleTable.Read(reader, found)));
    }

    readonly record struct EditorPeople(ulong Start, ulong[] Pointers);

    static ulong PeopleStart(ProcessReader reader, ulong table)
    {
        ulong slot = reader.ReadU64(table + 0x150) ?? throw new InvalidOperationException("O slot de pessoas não pôde ser lido.");
        ulong vector = reader.ReadU64(slot + 0x80) ?? throw new InvalidOperationException("O vetor de pessoas não pôde ser lido.");
        return reader.ReadU64(vector) ?? throw new InvalidOperationException("O início da tabela de pessoas não pôde ser lido.");
    }

    static void Apply(ProcessReader reader, uint uid, ulong person, FmPlayerWrite write, RosterCache cache)
    {
        var current = ReadSheet(reader, uid, person, cache);
        if (FmLoanLayout.IsLoan(write.Deal) || write.LoanEnd is not null || write.LoanWeeklyWage is not null || write.LoanPlayingTime is not null)
            WriteLoan(reader, person, write, cache);
        else if (write.TeamUid is uint teamUid and > 0 && teamUid != current.TeamUid)
            WriteTeam(reader, person, teamUid, cache);
        else if (write.ClubUid is uint clubUid && clubUid != current.ClubUid)
            WriteTeam(reader, person, SeniorTeam(cache, clubUid), cache);
        current = ReadSheet(reader, uid, person, cache);
        int dynamic = RequireDynamic(reader, person);
        var pendingFields = new List<(FmPlayerLayout.Field Field, int Value)>();
        if (write.Fields is { Count: > 0 } fields)
        {
            if (fields.Count > FmPlayerLayout.Fields.Count)
                throw new ArgumentException("Há atributos a mais no pedido.");
            var shown = current.Fields.ToDictionary(field => field.Id, field => field.Value, StringComparer.Ordinal);
            foreach (var (id, value) in fields)
            {
                if (!FmPlayerLayout.TryGetField(id, out var field))
                    throw new ArgumentException($"Atributo desconhecido: {id}.");
                if (value < field.Min || value > field.Max)
                    throw new ArgumentOutOfRangeException(id, $"{field.Label} tem de ficar entre {field.Min} e {field.Max}.");
                if (!shown.TryGetValue(id, out int currentValue) || currentValue == value)
                    continue;
                pendingFields.Add((field, value));
            }
        }

        int? ability = write.CurrentAbility;
        if (ability is int ca)
            WriteAbility(reader, person, dynamic, potential: false, ca, current.CurrentAbility, "Habilidade atual");
        if (write.PotentialAbility is int pa)
            WriteAbility(reader, person, dynamic, potential: true, pa, current.PotentialAbility, "Potencial");
        foreach (var (field, value) in pendingFields)
            WriteField(reader, person, dynamic, field, value);
        if (pendingFields.Count > 0)
        {
            Thread.Sleep(250);
            foreach (var (field, value) in pendingFields)
                WriteField(reader, person, dynamic, field, value);
        }

        if (write.WeeklyWage is uint || write.ContractEnd is DateOnly)
            WriteContract(reader, person, current, write);
        FmProfileMemory.Apply(reader, person, dynamic, cache.Profile, write);
    }

    static void WriteField(ProcessReader reader, ulong person, int dynamic, FmPlayerLayout.Field field, int value)
    {
        byte stored = field.Kind == FmPlayerLayout.ValueKind.Scaled
            ? FmPlayerLayout.StoreScaled(value)
            : (byte)value;
        reader.Write(FmPlayerLayout.Address(person, dynamic, field), [stored]);
    }

    static void WriteAbility(ProcessReader reader, ulong person, int dynamic, bool potential, int value, int current, string label)
    {
        if (value is < 1 or > 200)
            throw new ArgumentOutOfRangeException(label, $"{label} tem de ficar entre 1 e 200.");
        if (value == current)
            return;
        ulong abilityAddress = FmPlayerLayout.AbilityAddress(person, dynamic, potential);
        ulong currentAbilityAddress = FmPlayerLayout.AbilityAddress(person, dynamic, potential: false);
        int mirror = potential ? FmPlayerLayout.PotentialAbilityMirror : FmPlayerLayout.CurrentAbilityMirror;
        byte? mirrored = reader.ReadU8(FmPlayerLayout.At(currentAbilityAddress, mirror));
        reader.Write(abilityAddress, BitConverter.GetBytes((short)value));
        if (mirrored == (byte)current)
            reader.Write(FmPlayerLayout.At(currentAbilityAddress, mirror), [(byte)value]);
    }

    static void WriteContract(ProcessReader reader, ulong person, FmPlayerSheet current, FmPlayerWrite write)
    {
        if (!current.CanEditContract)
            throw new InvalidOperationException("Este jogador não tem contrato na memória.");
        ulong? registration = reader.ReadU64(FmPlayerLayout.At(person, FmPlayerLayout.Registration));
        if (registration is null or < 0x10000 || (registration.Value & 7) != 0)
            throw new InvalidOperationException("O contrato não pôde ser lido.");
        if (write.WeeklyWage is uint wage && wage != current.WeeklyWage)
        {
            if (wage > FmPlayerLayout.MaxWeeklyWage)
                throw new ArgumentOutOfRangeException(nameof(write), "O salário semanal passa do limite de segurança.");
            reader.Write(FmPlayerLayout.At(registration.Value, FmPlayerLayout.WeeklyWage), BitConverter.GetBytes(wage));
        }

        if (write.ContractEnd is DateOnly end && end != current.ContractEnd)
        {
            ulong dayAddress = FmPlayerLayout.At(registration.Value, FmPlayerLayout.ContractDay);
            ushort existing = reader.ReadU16(dayAddress) ?? 0;
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, FmPlayerLayout.EncodeDay(existing, end));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)end.Year);
            reader.Write(dayAddress, bytes);
        }
    }

    static FmPlayerSheet ReadSheet(ProcessReader reader, uint uid, ulong person, RosterCache cache)
    {
        uint liveUid = reader.ReadU32(person + 0x0C) ?? 0;
        if (liveUid != uid)
            throw new InvalidOperationException("O jogador mudou de endereço. Leia o elenco de novo.");
        int dynamic = RequireDynamic(reader, person);
        short ca = reader.ReadI16(FmPlayerLayout.AbilityAddress(person, dynamic, potential: false))
            ?? throw new InvalidOperationException("A habilidade atual não pôde ser lida.");
        short pa = reader.ReadI16(FmPlayerLayout.AbilityAddress(person, dynamic, potential: true))
            ?? throw new InvalidOperationException("O potencial não pôde ser lido.");
        if (ca is < 1 or > 200 || pa is < 1 or > 200)
            throw new InvalidOperationException("O bloco de habilidade deste jogador não validou.");

        var fields = new List<FmEditorField>(FmPlayerLayout.Fields.Count);
        int plausible = 0;
        foreach (var field in FmPlayerLayout.Fields)
        {
            int raw = reader.ReadU8(FmPlayerLayout.Address(person, dynamic, field))
                ?? throw new InvalidOperationException($"Não foi possível ler {field.Label}.");
            if (field.Kind == FmPlayerLayout.ValueKind.Scaled && raw is >= 1 and <= 100)
                plausible++;
            fields.Add(new FmEditorField(field.Id, field.Label, field.Group, Show(field, raw), field.Min, field.Max));
        }

        if (plausible < 25)
            throw new InvalidOperationException("Os atributos deste jogador não validaram nesta build.");

        ulong? registration = reader.ReadU64(FmPlayerLayout.At(person, FmPlayerLayout.Registration));
        bool canEdit = registration is > 0x10000 && (registration.Value & 7) == 0;
        uint? weekly = null;
        DateOnly? contractEnd = null;
        if (canEdit)
        {
            weekly = reader.ReadU32(FmPlayerLayout.At(registration!.Value, FmPlayerLayout.WeeklyWage));
            ushort day = reader.ReadU16(FmPlayerLayout.At(registration.Value, FmPlayerLayout.ContractDay)) ?? 0;
            ushort year = reader.ReadU16(FmPlayerLayout.At(registration.Value, FmPlayerLayout.ContractDay + 2)) ?? 0;
            contractEnd = FmPlayerLayout.DecodeContract(day, year);
            if (weekly is null)
                canEdit = false;
        }

        var club = ReadCurrentClub(reader, person, cache);
        cache.Labels.TryGetValue(club.TeamUid, out string? squadLabel);
        var profile = FmProfileMemory.Read(reader, person, dynamic, cache.Profile);
        var parent = ReadParentClub(reader, person, cache);
        var loan = ReadLoan(reader, person, cache);
        return new FmPlayerSheet(
            uid,
            ReadPersonName(reader, person),
            ca,
            pa,
            canEdit ? weekly : null,
            canEdit && weekly is uint wage ? FmPlayerLayout.AnnualWage(wage) : null,
            contractEnd,
            canEdit,
            fields,
            club.Uid == 0 ? null : club.Uid,
            club.Name,
            club.Team != 0,
            club.TeamUid == 0 ? null : club.TeamUid,
            squadLabel ?? "",
            profile.PreferredFoot,
            profile.PreferredFeet,
            profile.PlayingTime,
            profile.PlayingTimes,
            profile.SquadNumber,
            profile.CanEditSquadNumber,
            profile.ContractType,
            profile.ContractTypes,
            profile.Traits,
            profile.TraitCatalog,
            profile.CanAddTraits,
            profile.Injuries,
            profile.CanClearInjuries,
            parent.Name,
            parent.TeamUid == 0 ? null : parent.TeamUid,
            loan is not null,
            loan?.ClubName ?? "",
            loan?.TeamUid,
            loan?.End,
            loan?.Wage,
            loan?.PlayingTime);
    }

    static int Show(FmPlayerLayout.Field field, int raw) => field.Kind == FmPlayerLayout.ValueKind.Scaled
        ? FmPlayerLayout.ShowScaled(raw)
        : Math.Clamp(raw, field.Min, field.Max);

    static SquadIndex IndexSquads(ProcessReader reader, ulong table, CancellationToken cancellationToken)
    {
        ulong[] teams = ReadVector(reader, table, FmPlayerLayout.TeamSlot);
        var raw = new List<RawTeam>();
        var seen = new HashSet<uint>();
        int duplicates = 0;
        int femaleCount = 0;
        int namedCount = 0;
        for (int index = 0; index < teams.Length; index++)
        {
            if ((index & 8191) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            ulong team = teams[index];
            if (team < 0x10000 || (team & 7) != 0)
                continue;
            ulong? club = reader.ReadU64(FmPlayerLayout.At(team, FmPlayerLayout.TeamClub));
            if (club is null or < 0x10000 || (club.Value & 7) != 0)
                continue;
            uint clubUid = reader.ReadU32(club.Value + 0x0C) ?? 0;
            uint teamUid = reader.ReadU32(team + 0x0C) ?? 0;
            int reputation = reader.ReadU16(FmPlayerLayout.At(team, FmPlayerLayout.TeamReputation)) ?? 0;
            if (clubUid == 0 || teamUid == 0)
                continue;
            string name = ReadClubName(reader, club.Value);
            if (!name.Any(char.IsLetter))
                continue;
            if (reputation == 0 && !EditorSquads.IsMarked(name))
                continue;
            if (!seen.Add(teamUid))
            {
                duplicates++;
                continue;
            }

            var (competition, female) = ReadCompetition(reader, team);
            if (female)
                femaleCount++;
            if (competition.Length > 0)
                namedCount++;
            raw.Add(new RawTeam(team, teamUid, clubUid, name, ReadAbbreviation(reader, club.Value, name), reputation, competition, female));
        }

        if (raw.Count < 100)
            throw new InvalidOperationException("Os clubes não validaram nesta build do FM.");
        if (duplicates > raw.Count / 5)
            throw new InvalidOperationException("Os identificadores de time não validaram nesta build.");
        return FinishSquads(raw, femaleCount, namedCount);
    }

    static SquadIndex FinishSquads(List<RawTeam> raw, int femaleCount, int namedCount)
    {
        bool trustGender = femaleCount * 5 <= raw.Count * 2;
        bool trustNames = namedCount * 5 >= raw.Count;
        var groups = new Dictionary<uint, List<RawTeam>>();
        foreach (var team in raw)
        {
            if (!groups.TryGetValue(team.ClubUid, out var list))
            {
                list = [];
                groups[team.ClubUid] = list;
            }

            list.Add(team);
        }

        if (groups.Count < 100)
            throw new InvalidOperationException("Os clubes não validaram nesta build do FM.");

        var clubs = new List<FmEditorClub>(groups.Count);
        var byAddress = new Dictionary<ulong, Membership>(raw.Count);
        var byTeam = new Dictionary<uint, TeamTarget>(raw.Count);
        var seniorByClub = new Dictionary<uint, uint>(groups.Count);
        var labels = new Dictionary<uint, string>(raw.Count);
        foreach (var (clubUid, group) in groups)
        {
            var arranged = EditorSquads.Arrange(group
                .Select(team => new EditorSquads.Input(
                    team.TeamUid,
                    team.Reputation,
                    team.ClubName,
                    trustNames ? team.Competition : "",
                    trustGender && team.Female))
                .ToList());
            var sourceByUid = group.ToDictionary(team => team.TeamUid);
            var squads = new List<FmEditorSquad>(arranged.Count);
            uint seniorUid = 0;
            int seniorReputation = 0;
            foreach (var squad in arranged)
            {
                var source = sourceByUid[squad.TeamUid];
                squads.Add(new FmEditorSquad(squad.TeamUid, squad.Label, squad.Kind, squad.Reputation));
                byAddress[source.Address] = new Membership(clubUid, squad.TeamUid);
                byTeam[squad.TeamUid] = new TeamTarget(source.Address, clubUid);
                labels[squad.TeamUid] = squad.Label;
                if (seniorUid == 0 && squad.Kind == EditorSquads.Senior)
                {
                    seniorUid = squad.TeamUid;
                    seniorReputation = squad.Reputation;
                }
            }

            if (seniorUid == 0)
            {
                var fallback = arranged.OrderByDescending(item => item.Reputation).First();
                seniorUid = fallback.TeamUid;
                seniorReputation = fallback.Reputation;
            }

            seniorByClub[clubUid] = seniorUid;
            var head = group[0];
            clubs.Add(new FmEditorClub(clubUid, head.ClubName, head.Abbreviation, seniorReputation, EditorSquads.Stem(head.ClubName), squads));
        }

        clubs.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        return new SquadIndex(clubs, byAddress, byTeam, seniorByClub, labels);
    }

    static uint SeniorTeam(RosterCache cache, uint clubUid)
    {
        if (!cache.SeniorByClub.TryGetValue(clubUid, out uint teamUid))
            throw new ArgumentException("Esse clube não está na lista lida. Leia o elenco de novo.");
        return teamUid;
    }

    static void WriteTeam(ProcessReader reader, ulong person, uint teamUid, RosterCache cache)
    {
        if (!cache.ByTeam.TryGetValue(teamUid, out var target))
            throw new ArgumentException("Esse time não está na lista lida. Leia o elenco de novo.");
        var current = ReadCurrentClub(reader, person, cache);
        if (current.Team == 0)
            throw new InvalidOperationException("Este jogador não tem time de contrato na memória.");
        if (current.Team == target.Address)
            return;
        if ((reader.ReadU32(target.Address + 0x0C) ?? 0) != teamUid)
            throw new InvalidOperationException("O time não validou. Leia o elenco de novo.");
        ulong? targetClub = reader.ReadU64(FmPlayerLayout.At(target.Address, FmPlayerLayout.TeamClub));
        if (targetClub is null || (reader.ReadU32(targetClub.Value + 0x0C) ?? 0) != target.ClubUid)
            throw new InvalidOperationException("O time desse clube não validou. Leia o elenco de novo.");

        ulong parentTeam = ContractTeam(reader, person);
        uint parentClub = parentTeam >= 0x10000 && cache.ClubOfTeam.TryGetValue(parentTeam, out uint owned) ? owned : 0;
        ulong? registration = reader.ReadU64(FmPlayerLayout.At(person, FmPlayerLayout.Registration));
        int replaced = 0;
        foreach (var slot in FmPlayerLayout.TeamSlots)
        {
            if (slot.OnRegistration && registration is null or < 0x10000)
                continue;
            ulong address = slot.OnRegistration
                ? FmPlayerLayout.At(registration!.Value, slot.Offset)
                : FmPlayerLayout.At(person, slot.Offset);
            ulong pointer = reader.ReadU64(address) ?? 0;
            bool sameClub = current.Uid != 0
                && cache.ClubOfTeam.TryGetValue(pointer, out uint pointerClub)
                && pointerClub == current.Uid;
            bool parentSlot = FmLoanLayout.RetargetOnTransfer(pointer, 0, parentTeam)
                || (parentClub != 0 && cache.ClubOfTeam.TryGetValue(pointer, out uint ownedClub) && ownedClub == parentClub);
            if (pointer != current.Team && !sameClub && !parentSlot)
                continue;
            reader.Write(address, BitConverter.GetBytes(target.Address));
            replaced++;
        }

        if (replaced == 0)
            throw new InvalidOperationException("O ponteiro do time não pôde ser trocado.");
        var after = ReadCurrentClub(reader, person, cache);
        if (after.Team != target.Address)
            throw new InvalidOperationException("O time não permaneceu gravado.");
        if (parentTeam >= 0x10000 && ContractTeam(reader, person) != target.Address && parentTeam != target.Address)
            throw new InvalidOperationException("O contrato não permaneceu no clube novo.");
    }

    static void WriteLoan(ProcessReader reader, ulong person, FmPlayerWrite write, RosterCache cache)
    {
        if (!cache.Loans.TryGetValue(person, out ulong loan) || (reader.ReadU64(loan + FmLoanLayout.Person) ?? 0) != person)
            throw new InvalidOperationException("Este jogador não tem um contrato de empréstimo na memória. A duração só pode ser gravada num empréstimo que o jogo já criou.");

        ulong playing = reader.ReadU64(FmPlayerLayout.At(person, -0x158)) ?? 0;
        if (write.TeamUid is uint teamUid and > 0)
        {
            if (!cache.ByTeam.TryGetValue(teamUid, out var target))
                throw new ArgumentException("Esse time não está na lista lida. Leia o elenco de novo.");
            if ((reader.ReadU32(target.Address + 0x0C) ?? 0) != teamUid)
                throw new InvalidOperationException("O time não validou. Leia o elenco de novo.");
            ulong loanTeam = reader.ReadU64(loan + FmLoanLayout.Team) ?? 0;
            if (target.Address != loanTeam || target.Address != playing)
            {
                if (write.LoanEnd is null)
                    throw new ArgumentException("Informe até quando o empréstimo dura.");
                reader.Write(FmPlayerLayout.At(person, -0x158), BitConverter.GetBytes(target.Address));
                ulong other = FmPlayerLayout.At(person, -0x150);
                if ((reader.ReadU64(other) ?? 0) == playing && playing >= 0x10000)
                    reader.Write(other, BitConverter.GetBytes(target.Address));
                reader.Write(loan + FmLoanLayout.Team, BitConverter.GetBytes(target.Address));
                reader.Write(loan + FmLoanLayout.TeamCopy, BitConverter.GetBytes(target.Address));
                if ((reader.ReadU64(FmPlayerLayout.At(person, -0x158)) ?? 0) != target.Address)
                    throw new InvalidOperationException("O time do empréstimo não permaneceu gravado.");
            }
        }

        if (write.LoanWeeklyWage is uint wage)
        {
            if (wage > FmPlayerLayout.MaxWeeklyWage)
                throw new ArgumentOutOfRangeException(nameof(write), "O salário do empréstimo passa do limite de segurança.");
            reader.Write(loan + FmLoanLayout.WeeklyWage, BitConverter.GetBytes(wage));
        }

        if (write.LoanEnd is DateOnly end)
        {
            ulong dayAddress = loan + FmLoanLayout.EndDay;
            ushort existing = reader.ReadU16(dayAddress) ?? 0;
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, FmPlayerLayout.EncodeDay(existing, end));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)end.Year);
            reader.Write(dayAddress, bytes);
        }

        if (write.LoanPlayingTime is int playingTime)
        {
            if (!FmProfileLayout.PlayingTimeLabels.ContainsKey(playingTime))
                throw new ArgumentException("Escolha o tempo de jogo do empréstimo.");
            ulong address = loan + FmLoanLayout.PlayingTime;
            byte previous = reader.ReadU8(address) ?? 0;
            reader.Write(address, [(byte)playingTime]);
            ulong mirror = loan + FmLoanLayout.PlayingTime + 2;
            if ((reader.ReadU8(mirror) ?? 0) == previous)
                reader.Write(mirror, [(byte)playingTime]);
        }
    }

    static ClubView ReadParentClub(ProcessReader reader, ulong person, RosterCache cache)
    {
        ulong team = ContractTeam(reader, person);
        if (team < 0x10000 || !cache.ClubOfTeam.ContainsKey(team))
            return new ClubView(0, 0, 0, "");
        uint teamUid = reader.ReadU32(team + 0x0C) ?? 0;
        ulong club = reader.ReadU64(FmPlayerLayout.At(team, FmPlayerLayout.TeamClub)) ?? 0;
        if (club < 0x10000)
            return new ClubView(team, teamUid, 0, "");
        return new ClubView(team, teamUid, reader.ReadU32(club + 0x0C) ?? 0, ReadClubName(reader, club));
    }

    static LoanView? ReadLoan(ProcessReader reader, ulong person, RosterCache cache)
    {
        if (!cache.Loans.TryGetValue(person, out ulong loan) || (reader.ReadU64(loan + FmLoanLayout.Person) ?? 0) != person)
            return null;
        ulong team = reader.ReadU64(loan + FmLoanLayout.Team) ?? 0;
        if (team < 0x10000 || !cache.ClubOfTeam.ContainsKey(team))
            return null;
        ulong club = reader.ReadU64(FmPlayerLayout.At(team, FmPlayerLayout.TeamClub)) ?? 0;
        string name = club >= 0x10000 ? ReadClubName(reader, club) : "";
        ushort day = reader.ReadU16(loan + FmLoanLayout.EndDay) ?? 0;
        ushort year = reader.ReadU16(loan + FmLoanLayout.EndDay + 2) ?? 0;
        int playing = reader.ReadU8(loan + FmLoanLayout.PlayingTime) ?? 0;
        return new LoanView(
            reader.ReadU32(team + 0x0C) ?? 0,
            name,
            FmPlayerLayout.DecodeContract(day, year),
            reader.ReadU32(loan + FmLoanLayout.WeeklyWage),
            playing);
    }

    static ulong ContractTeam(ProcessReader reader, ulong person)
    {
        ulong? registration = reader.ReadU64(FmPlayerLayout.At(person, FmPlayerLayout.Registration));
        ulong team = 0;
        if (registration is > 0x10000 && (registration.Value & 7) == 0)
            team = reader.ReadU64(FmPlayerLayout.At(registration.Value, 0x10)) ?? 0;
        if (team < 0x10000)
            team = reader.ReadU64(FmPlayerLayout.At(person, -0x158)) ?? 0;
        return team < 0x10000 ? 0 : team;
    }

    static ClubView ReadCurrentClub(ProcessReader reader, ulong person, RosterCache cache)
    {
        ulong playing = reader.ReadU64(FmPlayerLayout.At(person, -0x158)) ?? 0;
        ulong team = playing >= 0x10000 && cache.ClubOfTeam.ContainsKey(playing)
            ? playing
            : ContractTeam(reader, person);
        if (team == 0)
            return new ClubView(0, 0, 0, "");
        uint teamUid = reader.ReadU32(team + 0x0C) ?? 0;
        ulong? club = reader.ReadU64(FmPlayerLayout.At(team, FmPlayerLayout.TeamClub));
        if (club is null or < 0x10000)
            return new ClubView(team, teamUid, 0, "");
        uint uid = reader.ReadU32(club.Value + 0x0C) ?? 0;
        return new ClubView(team, teamUid, uid, ReadClubName(reader, club.Value));
    }

    static (string Name, bool Female) ReadCompetition(ProcessReader reader, ulong team)
    {
        ulong? competition = reader.ReadU64(FmPlayerLayout.At(team, FmPlayerLayout.TeamCompetition));
        if (competition is null or < 0x10000 || (competition.Value & 7) != 0)
            return ("", false);
        string name = ReadClubText(reader, competition.Value, FmPlayerLayout.CompetitionShortName)
            ?? ReadClubText(reader, competition.Value, FmPlayerLayout.CompetitionFullName)
            ?? "";
        bool female = reader.ReadU8(FmPlayerLayout.At(competition.Value, FmPlayerLayout.CompetitionGender)) == 1;
        return (name, female);
    }

    static ulong[] ReadVector(ProcessReader reader, ulong table, int slot)
    {
        ulong container = reader.ReadU64(table + (ulong)slot) ?? throw new InvalidOperationException("O slot de times não pôde ser lido.");
        ulong vector = reader.ReadU64(container + 0x80) ?? throw new InvalidOperationException("O vetor de times não pôde ser lido.");
        ulong start = reader.ReadU64(vector) ?? throw new InvalidOperationException("O início da tabela de times não pôde ser lido.");
        ulong end = reader.ReadU64(vector + 8) ?? throw new InvalidOperationException("O fim da tabela de times não pôde ser lido.");
        long count = (long)((end - start) / 8);
        if (count is < 1 or > 400_000 || ((end - start) & 7) != 0)
            throw new InvalidOperationException($"A tabela de times tem {count} ponteiros, fora do limite de segurança.");
        var pointers = new ulong[count];
        const int chunkSlots = 100_000;
        for (long index = 0; index < count; index += chunkSlots)
        {
            int slots = (int)Math.Min(chunkSlots, count - index);
            byte[] bytes = reader.Read(start + (ulong)index * 8, slots * 8)
                ?? throw new InvalidOperationException("A tabela de times não pôde ser lida.");
            for (int slotIndex = 0; slotIndex < slots; slotIndex++)
                pointers[index + slotIndex] = BitConverter.ToUInt64(bytes, slotIndex * 8);
        }

        return pointers;
    }

    static string ReadClubName(ProcessReader reader, ulong club)
    {
        return ReadClubText(reader, club, 0xC8) ?? ReadClubText(reader, club, 0xC0) ?? "";
    }

    static string ReadAbbreviation(ProcessReader reader, ulong club, string name)
    {
        string code = ReadClubText(reader, club, 0x100)?.Trim() ?? "";
        if (code.Length == 0 || code.Equals(name, StringComparison.OrdinalIgnoreCase))
            return "";
        return code;
    }

    static string? ReadClubText(ProcessReader reader, ulong club, int offset)
    {
        ulong? pointer = reader.ReadU64(club + (ulong)offset);
        if (pointer is null or 0)
            return null;
        return ReadLengthString(reader, pointer.Value) ?? (
            reader.ReadU64(pointer.Value) is ulong inner ? ReadLengthString(reader, inner) : null);
    }

    static string? ReadLengthString(ProcessReader reader, ulong address)
    {
        int size = reader.Read(address, 4) is byte[] head ? BitConverter.ToInt32(head) : -1;
        if (size is < 2 or > 96)
            return null;
        byte[]? bytes = reader.Read(address + 4, size);
        if (bytes is null || bytes.Any(value => value < 32 && value is not 9))
            return null;
        string text = Encoding.UTF8.GetString(bytes);
        return text.Any(char.IsLetter) ? text : null;
    }

    readonly record struct RawTeam(
        ulong Address,
        uint TeamUid,
        uint ClubUid,
        string ClubName,
        string Abbreviation,
        int Reputation,
        string Competition,
        bool Female);
    readonly record struct Membership(uint ClubUid, uint TeamUid);
    readonly record struct TeamTarget(ulong Address, uint ClubUid);
    readonly record struct ClubView(ulong Team, uint TeamUid, uint Uid, string Name);
    readonly record struct LoanView(uint TeamUid, string ClubName, DateOnly? End, uint? Wage, int PlayingTime);

    sealed class SquadIndex(
        List<FmEditorClub> clubs,
        Dictionary<ulong, Membership> byAddress,
        Dictionary<uint, TeamTarget> byTeam,
        Dictionary<uint, uint> seniorByClub,
        Dictionary<uint, string> labels)
    {
        public List<FmEditorClub> Clubs { get; } = clubs;
        public Dictionary<ulong, Membership> ByAddress { get; } = byAddress;
        public Dictionary<uint, TeamTarget> ByTeam { get; } = byTeam;
        public Dictionary<uint, uint> SeniorByClub { get; } = seniorByClub;
        public Dictionary<uint, string> Labels { get; } = labels;
    }

    static int RequireDynamic(ProcessReader reader, ulong person)
    {
        int? dynamic = DynamicOffset(reader, person, cache: null);
        if (dynamic is not (FmPlayerLayout.PlayerDynamic or FmPlayerLayout.PlayerStaffDynamic))
            throw new InvalidOperationException("Este registo não é um jogador.");
        return dynamic.Value;
    }

    static int? DynamicOffset(ProcessReader reader, ulong person, Dictionary<ulong, int?>? cache)
    {
        ulong? vtable = reader.ReadU64(person);
        if (vtable is null or 0)
            return null;
        if (cache is not null && cache.TryGetValue(vtable.Value, out int? cached))
            return cached;
        ulong columnAddress = unchecked(vtable.Value + (ulong)(-8));
        ulong? column = columnAddress < 0x10000 ? null : reader.ReadU64(columnAddress);
        int? offset = column is null || reader.Read(column.Value + 4, 4) is not byte[] bytes
            ? null
            : BitConverter.ToInt32(bytes);
        cache?.Add(vtable.Value, offset);
        return offset;
    }

    static string ReadPersonName(ProcessReader reader, ulong person)
    {
        string first = ReadText(reader, person, 0x50) ?? "";
        string last = ReadText(reader, person, 0x58) ?? "";
        return string.Join(' ', new[] { first, last }.Where(part => part.Length > 0));
    }

    static string? ReadText(ProcessReader reader, ulong person, int offset)
    {
        ulong? entry = reader.ReadU64(FmPlayerLayout.At(person, offset));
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

    sealed class RosterCache(
        int pid,
        ulong table,
        ulong peopleStart,
        FmEditorRoster roster,
        Dictionary<uint, ulong> byUid,
        Dictionary<uint, TeamTarget> byTeam,
        Dictionary<uint, uint> seniorByClub,
        Dictionary<uint, string> labels,
        Dictionary<ulong, uint> clubOfTeam,
        FmProfileMemory.Locks profile,
        Dictionary<ulong, ulong> loans)
    {
        public int Pid { get; } = pid;
        public ulong Table { get; } = table;
        public ulong PeopleStart { get; } = peopleStart;
        public FmEditorRoster Roster { get; } = roster;
        public Dictionary<uint, ulong> ByUid { get; } = byUid;
        public Dictionary<uint, TeamTarget> ByTeam { get; } = byTeam;
        public Dictionary<uint, uint> SeniorByClub { get; } = seniorByClub;
        public Dictionary<uint, string> Labels { get; } = labels;
        public Dictionary<ulong, uint> ClubOfTeam { get; } = clubOfTeam;
        public FmProfileMemory.Locks Profile { get; } = profile;
        public Dictionary<ulong, ulong> Loans { get; } = loans;
    }

    sealed class GameSession : IDisposable
    {
        GameSession(Process process, ProcessReader reader)
        {
            Process = process;
            Reader = reader;
            Pid = process.Id;
        }

        public Process Process { get; }
        public ProcessReader Reader { get; }
        public int Pid { get; }

        public static GameSession Open(bool write)
        {
            if (!OperatingSystem.IsWindows())
                throw new InvalidOperationException("O editor ao vivo só funciona no Windows, com o fm.exe aberto.");
            var process = Process.GetProcessesByName("fm").FirstOrDefault()
                ?? throw new InvalidOperationException("fm.exe não está em execução. Abre um save no Football Manager.");
            try
            {
                return new GameSession(process, ProcessReader.Open(process.Id, write));
            }
            catch
            {
                process.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            Reader.Dispose();
            Process.Dispose();
        }
    }
}
