using System.Globalization;
using System.Text;
using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

static class FmProfileMemory
{
    public sealed record Locks(
        FmProfileLayout.FootChoice? Foot,
        FmProfileLayout.EnumChoice? PlayingTime,
        FmProfileLayout.EnumChoice? ContractType,
        bool SquadNumber,
        FmProfileLayout.TraitChoice? Traits,
        IReadOnlyList<FmEditorTrait> TraitCatalog);

    public sealed record Snapshot(
        int? PreferredFoot,
        IReadOnlyList<FmEditorOption> PreferredFeet,
        int? PlayingTime,
        IReadOnlyList<FmEditorOption> PlayingTimes,
        int? SquadNumber,
        bool CanEditSquadNumber,
        int? ContractType,
        IReadOnlyList<FmEditorOption> ContractTypes,
        IReadOnlyList<FmEditorTrait> Traits,
        IReadOnlyList<FmEditorTrait> TraitCatalog,
        bool CanAddTraits,
        IReadOnlyList<FmEditorInjury> Injuries,
        bool CanClearInjuries);

    static readonly int[] TraitNameOffsets = [0x08, 0x10, 0x18, 0x20, 0x28, 0x40];

    public static Locks Calibrate(
        ProcessReader reader,
        IReadOnlyList<(ulong Person, int Dynamic, int CurrentAbility)> people,
        CancellationToken cancellationToken)
    {
        var sample = people.Take(800).ToList();
        var footRows = new List<FmProfileLayout.FootObservation>(sample.Count * FmProfileLayout.FootOffsets.Length);
        var contractRows = new List<FmProfileLayout.AbilityByte>(sample.Count * FmProfileLayout.ContractByteOffsets.Count);
        var shirts = new List<int>(sample.Count);
        foreach (var person in sample)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadFoot(reader, person, footRows);
            ReadContractBytes(reader, person, contractRows, shirts);
        }

        var foot = FmProfileLayout.ChooseFoot(footRows);
        var playingTime = FmProfileLayout.ChooseFixedPlayingTime(contractRows)
            ?? FmProfileLayout.ChoosePlayingTime(contractRows);
        var contractType = FmProfileLayout.ChooseContractType(contractRows, playingTime?.Offset);
        bool squadNumber = FmProfileLayout.SquadNumberHolds(shirts);
        var traits = ProbeTraits(reader, people.Take(64).ToList(), cancellationToken);
        var catalog = traits is null
            ? Array.Empty<FmEditorTrait>()
            : CollectTraits(reader, people, traits, cancellationToken);
        return new Locks(foot, playingTime, contractType, squadNumber, traits, catalog);
    }

    public static Snapshot Read(ProcessReader reader, ulong person, int dynamic, Locks locks)
    {
        ulong? registration = Registration(reader, person);
        var feet = WithCurrent(locks.Foot?.Options, ReadByte(reader, person, dynamic, locks.Foot?.Offset), out int? foot);
        var times = LabelPlayingTimes(WithCurrent(locks.PlayingTime?.Options, ReadContractByte(reader, registration, locks.PlayingTime?.Offset), out int? playingTime));
        var types = WithCurrent(locks.ContractType?.Options, ReadContractByte(reader, registration, locks.ContractType?.Offset), out int? contractType);
        int? squad = null;
        bool canEditSquad = false;
        if (locks.SquadNumber && registration is ulong contract)
        {
            int number = reader.ReadU8(FmPlayerLayout.At(contract, FmProfileLayout.SquadNumber)) ?? 255;
            if (number is >= 0 and <= 99)
            {
                squad = number;
                canEditSquad = true;
            }
        }

        var (traits, catalog, canAdd) = ReadTraits(reader, person, dynamic, locks);
        var injuries = ReadInjuries(reader, person, dynamic);
        return new Snapshot(
            foot,
            feet,
            playingTime,
            times,
            squad,
            canEditSquad,
            contractType,
            types,
            traits,
            catalog,
            canAdd,
            injuries,
            injuries.Count > 0);
    }

    public static void Apply(ProcessReader reader, ulong person, int dynamic, Locks locks, FmPlayerWrite write)
    {
        if (write.PreferredFoot is null
            && write.PlayingTime is null
            && write.SquadNumber is null
            && write.ContractType is null
            && !write.ClearInjuries
            && write.TraitIds is null)
            return;

        var current = Read(reader, person, dynamic, locks);
        ulong? registration = Registration(reader, person);
        if (write.PreferredFoot is int foot && foot != current.PreferredFoot)
            WriteChoice(reader, FmPlayerLayout.Shifted(person, dynamic, Require(locks.Foot, "O pé forte não validou nesta build.").Offset), foot, current.PreferredFeet, "Pé forte");
        if (write.PlayingTime is int playingTime && playingTime != current.PlayingTime)
        {
            int offset = Require(locks.PlayingTime, "O tempo de jogo acordado não validou nesta build.").Offset;
            ulong address = ContractByteAddress(registration, offset);
            byte previous = reader.ReadU8(address) ?? 0;
            WriteChoice(reader, address, playingTime, current.PlayingTimes, "Tempo de jogo acordado");
            if (offset == FmProfileLayout.PlayingTimeOffset)
            {
                ulong mirror = ContractByteAddress(registration, offset + 2);
                if ((reader.ReadU8(mirror) ?? 0) == previous)
                    reader.Write(mirror, [(byte)playingTime]);
            }
        }
        if (write.ContractType is int contractType && contractType != current.ContractType)
            WriteChoice(reader, ContractByteAddress(registration, Require(locks.ContractType, "O tipo de contrato não validou nesta build.").Offset), contractType, current.ContractTypes, "Tipo de contrato");
        if (write.SquadNumber is int squad && squad != current.SquadNumber)
            WriteSquad(reader, registration, current.CanEditSquadNumber, squad);
        if (write.TraitIds is not null)
            WriteTraits(reader, person, dynamic, locks, current, write.TraitIds);
        if (write.ClearInjuries)
            ClearInjuries(reader, person, dynamic);
    }

    static void ReadFoot(
        ProcessReader reader,
        (ulong Person, int Dynamic, int CurrentAbility) person,
        List<FmProfileLayout.FootObservation> rows)
    {
        if (!FmPlayerLayout.TryGetField("leftFoot", out var left) || !FmPlayerLayout.TryGetField("rightFoot", out var right))
            return;
        int rawLeft = reader.ReadU8(FmPlayerLayout.Address(person.Person, person.Dynamic, left)) ?? 0;
        int rawRight = reader.ReadU8(FmPlayerLayout.Address(person.Person, person.Dynamic, right)) ?? 0;
        if (rawLeft is < 1 or > 100 || rawRight is < 1 or > 100)
            return;
        foreach (int offset in FmProfileLayout.FootOffsets)
        {
            byte? value = reader.ReadU8(FmPlayerLayout.Shifted(person.Person, person.Dynamic, offset));
            if (value is byte foot)
                rows.Add(new FmProfileLayout.FootObservation(offset, foot, rawLeft, rawRight));
        }
    }

    static void ReadContractBytes(
        ProcessReader reader,
        (ulong Person, int Dynamic, int CurrentAbility) person,
        List<FmProfileLayout.AbilityByte> rows,
        List<int> shirts)
    {
        ulong? registration = Registration(reader, person.Person);
        if (registration is not ulong contract)
            return;
        foreach (int offset in FmProfileLayout.ContractByteOffsets)
        {
            byte? value = reader.ReadU8(FmPlayerLayout.At(contract, offset));
            if (value is byte stored)
                rows.Add(new FmProfileLayout.AbilityByte(offset, stored, person.CurrentAbility));
        }

        shirts.Add(reader.ReadU8(FmPlayerLayout.At(contract, FmProfileLayout.SquadNumber)) is byte shirt ? shirt : 255);
    }

    static FmProfileLayout.TraitChoice? ProbeTraits(
        ProcessReader reader,
        IReadOnlyList<(ulong Person, int Dynamic, int CurrentAbility)> people,
        CancellationToken cancellationToken)
    {
        var stats = new Dictionary<(int Offset, int NameOffset), TraitProbe>();
        foreach (var person in people)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (int offset in FmProfileLayout.TraitCandidateOffsets)
            {
                if (!TryItems(reader, person.Person, person.Dynamic, offset, FmProfileLayout.MaxTraits, out ulong begin, out _, out int count))
                {
                    Touch(stats, offset, -1).Miss();
                    continue;
                }

                var bucket = Touch(stats, offset, -1);
                bucket.Hit(count);
                for (int index = 0; index < count && index < 4; index++)
                {
                    ulong item = reader.ReadU64(begin + (ulong)index * 8) ?? 0;
                    if (!UserPointer(item))
                        continue;
                    foreach (int nameOffset in TraitNameOffsets)
                    {
                        string? phrase = PhraseAt(reader, item + (ulong)nameOffset);
                        if (!FmProfileLayout.IsTraitPhrase(phrase))
                            continue;
                        var named = Touch(stats, offset, nameOffset);
                        named.Phrase(item, phrase!);
                    }
                }
            }
        }

        var scores = new List<FmProfileLayout.TraitScore>();
        foreach (var pair in stats)
        {
            if (pair.Key.NameOffset < 0)
                continue;
            var probe = pair.Value;
            var vector = stats.GetValueOrDefault((pair.Key.Offset, -1));
            int sampled = vector?.Sampled ?? probe.Sampled;
            int valid = vector?.Valid ?? 0;
            scores.Add(new FmProfileLayout.TraitScore(
                pair.Key.Offset,
                pair.Key.NameOffset,
                sampled,
                valid,
                probe.PhraseHits,
                probe.Repeated(),
                valid == 0 ? 0 : vector!.CountSum / valid,
                probe.PhraseHits == 0 ? 0 : probe.LengthSum / (double)probe.PhraseHits));
        }

        return FmProfileLayout.ChooseTrait(scores);
    }

    static IReadOnlyList<FmEditorTrait> CollectTraits(
        ProcessReader reader,
        IReadOnlyList<(ulong Person, int Dynamic, int CurrentAbility)> people,
        FmProfileLayout.TraitChoice choice,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<ulong, string>();
        for (int index = 0; index < people.Count; index++)
        {
            if ((index & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            var person = people[index];
            if (!TryItems(reader, person.Person, person.Dynamic, choice.Offset, FmProfileLayout.MaxTraits, out ulong begin, out _, out int count))
                continue;
            for (int slot = 0; slot < count; slot++)
            {
                ulong item = reader.ReadU64(begin + (ulong)slot * 8) ?? 0;
                if (!UserPointer(item) || found.ContainsKey(item))
                    continue;
                string? phrase = PhraseAt(reader, item + (ulong)choice.NameOffset);
                if (FmProfileLayout.IsTraitPhrase(phrase))
                    found.Add(item, phrase!);
            }
        }

        return found
            .Select(pair => new FmEditorTrait(pair.Key.ToString(CultureInfo.InvariantCulture), pair.Value))
            .OrderBy(trait => trait.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    static (IReadOnlyList<FmEditorTrait> Traits, IReadOnlyList<FmEditorTrait> Catalog, bool CanAdd) ReadTraits(
        ProcessReader reader,
        ulong person,
        int dynamic,
        Locks locks)
    {
        if (locks.Traits is not FmProfileLayout.TraitChoice choice)
            return ([], [], false);
        if (!TryItems(reader, person, dynamic, choice.Offset, FmProfileLayout.MaxTraits, out ulong begin, out _, out int count))
            return ([], [], false);
        var owned = new List<FmEditorTrait>();
        var seen = new HashSet<ulong>();
        for (int index = 0; index < count; index++)
        {
            ulong item = reader.ReadU64(begin + (ulong)index * 8) ?? 0;
            if (!UserPointer(item) || !seen.Add(item))
                continue;
            string label = PhraseAt(reader, item + (ulong)choice.NameOffset) ?? "Característica";
            owned.Add(new FmEditorTrait(item.ToString(CultureInfo.InvariantCulture), label));
        }

        if (!choice.CanAdd)
            return (owned, owned, false);
        var catalog = locks.TraitCatalog.ToList();
        var known = catalog.Select(trait => trait.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var trait in owned)
        {
            if (known.Add(trait.Id))
                catalog.Add(trait);
        }

        catalog.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Label, right.Label));
        return (owned, catalog, true);
    }

    static List<FmEditorInjury> ReadInjuries(ProcessReader reader, ulong person, int dynamic)
    {
        if (!TryInjuryItems(reader, person, dynamic, out ulong begin, out int count, out bool spanned))
            return [];
        if (!spanned)
        {
            ulong item = reader.ReadU64(begin) ?? 0;
            return TryInjury(reader, item, out var only) ? [only] : [];
        }

        var injuries = new List<FmEditorInjury>(count);
        for (int index = 0; index < count; index++)
        {
            ulong item = reader.ReadU64(begin + (ulong)index * 8) ?? 0;
            if (!TryInjury(reader, item, out var injury))
                return [];
            injuries.Add(injury);
        }

        return injuries;
    }

    static bool TryInjuryItems(ProcessReader reader, ulong person, int dynamic, out ulong begin, out int count, out bool spanned)
    {
        begin = 0;
        count = 0;
        spanned = false;
        ulong header = reader.ReadU64(FmPlayerLayout.Shifted(person, dynamic, FmProfileLayout.InjuryReference)) ?? 0;
        if (!UserPointer(header))
            return false;
        if (TrySpan(reader, header, FmProfileLayout.MaxInjuries, out begin, out _, out count))
        {
            spanned = true;
            return true;
        }

        ulong slot = reader.ReadU64(header) ?? 0;
        if (!UserPointer(slot))
            return false;
        begin = slot;
        count = 1;
        return true;
    }

    static bool TryInjury(ProcessReader reader, ulong item, out FmEditorInjury injury)
    {
        injury = new FmEditorInjury("", "");
        if (!UserPointer(item))
            return false;
        int full = reader.ReadU16(item + FmProfileLayout.InjuryItemFullDays) ?? 9999;
        int light = reader.ReadU16(item + FmProfileLayout.InjuryItemLightDays) ?? 9999;
        if (full > 2000 || light > 2000)
            return false;
        ushort day = reader.ReadU16(item + FmProfileLayout.InjuryItemDate) ?? 0;
        ushort year = reader.ReadU16(item + (ulong)FmProfileLayout.InjuryItemDate + 2) ?? 0;
        var started = FmPlayerLayout.DecodeContract(day, year);
        ulong type = reader.ReadU64(item + FmProfileLayout.InjuryItemType) ?? 0;
        string? name = UserPointer(type)
            ? LabelAt(reader, type + 0x20) ?? LabelAt(reader, type)
            : null;
        if (started is null && full == 0 && name is null)
            return false;
        injury = new FmEditorInjury(name ?? "Lesão", started?.ToString("yyyy-MM-dd") ?? "");
        return true;
    }

    static void ClearInjuries(ProcessReader reader, ulong person, int dynamic)
    {
        if (!TryInjuryItems(reader, person, dynamic, out ulong begin, out int count, out bool spanned) || count == 0)
            throw new InvalidOperationException("A lesão não pôde ser lida.");
        for (int index = 0; index < count; index++)
        {
            ulong item = spanned ? reader.ReadU64(begin + (ulong)index * 8) ?? 0 : reader.ReadU64(begin) ?? 0;
            if (!TryInjury(reader, item, out _))
                throw new InvalidOperationException("A lesão não pôde ser lida.");
            reader.Write(item + FmProfileLayout.InjuryItemFullDays, [0, 0]);
            reader.Write(item + FmProfileLayout.InjuryItemLightDays, [0, 0]);
            if (reader.ReadU16(item + FmProfileLayout.InjuryItemFullDays) != 0
                || reader.ReadU16(item + FmProfileLayout.InjuryItemLightDays) != 0)
                throw new InvalidOperationException("A lesão não permaneceu removida.");
        }

        if (!spanned)
            return;
        ulong header = reader.ReadU64(FmPlayerLayout.Shifted(person, dynamic, FmProfileLayout.InjuryReference)) ?? 0;
        if (!UserPointer(header))
            throw new InvalidOperationException("A lesão não pôde ser lida.");
        reader.Write(header + 8, BitConverter.GetBytes(begin));
        if (!TrySpan(reader, header, FmProfileLayout.MaxInjuries, out _, out ulong cleared, out int left) || left != 0 || cleared != begin)
            throw new InvalidOperationException("A lesão não permaneceu removida.");
    }

    static void WriteTraits(
        ProcessReader reader,
        ulong person,
        int dynamic,
        Locks locks,
        Snapshot current,
        IReadOnlyList<string> traitIds)
    {
        if (locks.Traits is not FmProfileLayout.TraitChoice choice)
            throw new InvalidOperationException("As características não validaram nesta build.");
        ulong header = reader.ReadU64(FmPlayerLayout.Shifted(person, dynamic, choice.Offset)) ?? 0;
        if (!UserPointer(header) || !TrySpan(reader, header, FmProfileLayout.MaxTraits, out ulong begin, out ulong end, out _))
            throw new InvalidOperationException("As características não puderam ser lidas.");
        int capacity = Capacity(reader, header, begin, end);
        var owned = current.Traits.Select(ParseTraitId).ToArray();
        var desired = traitIds.Select(ParseTraitId).ToArray();
        if (!choice.CanAdd)
        {
            var allowed = owned.ToHashSet();
            if (desired.Any(id => !allowed.Contains(id)))
                throw new ArgumentException("Não dá para incluir uma característica que este jogador não tem.");
        }
        else
        {
            var catalog = current.TraitCatalog.Select(trait => trait.Id).ToHashSet(StringComparer.Ordinal);
            if (traitIds.Any(id => !catalog.Contains(id)))
                throw new ArgumentException("Essa característica não está no catálogo lido.");
        }

        ulong[] next = FmProfileLayout.PlanTraitIds(owned, desired, choice.CanAdd, capacity);
        if (next.SequenceEqual(owned))
            return;
        var bytes = new byte[next.Length * 8];
        for (int index = 0; index < next.Length; index++)
            BitConverter.GetBytes(next[index]).CopyTo(bytes, index * 8);
        if (bytes.Length > 0)
            reader.Write(begin, bytes);
        ulong newEnd = begin + (ulong)next.Length * 8;
        reader.Write(header + 8, BitConverter.GetBytes(newEnd));
        if (!TrySpan(reader, header, FmProfileLayout.MaxTraits, out _, out ulong storedEnd, out int stored) || stored != next.Length || storedEnd != newEnd)
            throw new InvalidOperationException("As características não permaneceram gravadas.");
    }

    static int Capacity(ProcessReader reader, ulong header, ulong begin, ulong end)
    {
        int count = (int)((end - begin) / 8);
        ulong cap = reader.ReadU64(header + 16) ?? 0;
        if (cap < end || ((cap - begin) & 7) != 0)
            return count;
        long slots = (long)((cap - begin) / 8);
        if (slots is < 0 or > FmProfileLayout.MaxTraits)
            return count;
        return (int)slots;
    }

    static void WriteSquad(ProcessReader reader, ulong? registration, bool canEdit, int squad)
    {
        if (!canEdit || registration is not ulong contract)
            throw new InvalidOperationException("Este jogador não tem número de camisa na memória.");
        if (squad is < 0 or > 99)
            throw new ArgumentOutOfRangeException(nameof(squad), "O número da camisa fica entre 0 e 99.");
        int current = reader.ReadU8(FmPlayerLayout.At(contract, FmProfileLayout.SquadNumber)) ?? 255;
        if (current is < 0 or > 99)
            throw new InvalidOperationException("O número da camisa não validou.");
        if (current == squad)
            return;
        reader.Write(FmPlayerLayout.At(contract, FmProfileLayout.SquadNumber), [(byte)squad]);
    }

    static void WriteChoice(ProcessReader reader, ulong address, int value, IReadOnlyList<FmEditorOption> options, string label)
    {
        if (options.All(option => option.Value != value))
            throw new ArgumentException($"{label} não está nas opções lidas.");
        int current = reader.ReadU8(address) ?? -1;
        if (options.All(option => option.Value != current) && current != value)
            throw new InvalidOperationException($"{label} mudou. Leia o jogador de novo.");
        if (current == value)
            return;
        reader.Write(address, [(byte)value]);
        if (reader.ReadU8(address) != (byte)value)
            throw new InvalidOperationException($"{label} não permaneceu gravado.");
    }

    static List<FmEditorOption> LabelPlayingTimes(List<FmEditorOption> options) =>
        options.Select(option => FmProfileLayout.PlayingTimeLabels.TryGetValue(option.Value, out string? label)
            ? new FmEditorOption(option.Value, label)
            : option).ToList();

    static List<FmEditorOption> WithCurrent(IReadOnlyList<FmEditorOption>? options, int? current, out int? value)
    {
        value = null;
        if (options is null || options.Count == 0 || current is not int stored)
            return [];
        value = stored;
        if (options.Any(option => option.Value == stored))
            return options.ToList();
        var copy = new List<FmEditorOption> { new(stored, $"Valor {stored}") };
        copy.AddRange(options);
        return copy;
    }

    static int? ReadByte(ProcessReader reader, ulong person, int dynamic, int? offset)
    {
        if (offset is not int chosen)
            return null;
        return reader.ReadU8(FmPlayerLayout.Shifted(person, dynamic, chosen)) is byte value ? value : null;
    }

    static int? ReadContractByte(ProcessReader reader, ulong? registration, int? offset)
    {
        if (offset is not int chosen || registration is not ulong contract)
            return null;
        return reader.ReadU8(FmPlayerLayout.At(contract, chosen)) is byte value ? value : null;
    }

    static ulong ContractByteAddress(ulong? registration, int offset)
    {
        if (registration is not ulong contract)
            throw new InvalidOperationException("Este jogador não tem contrato na memória.");
        return FmPlayerLayout.At(contract, offset);
    }

    static T Require<T>(T? value, string message) where T : class =>
        value ?? throw new InvalidOperationException(message);

    static ulong? Registration(ProcessReader reader, ulong person)
    {
        ulong? registration = reader.ReadU64(FmPlayerLayout.At(person, FmPlayerLayout.Registration));
        if (registration is not ulong contract || contract < 0x10000 || (contract & 7) != 0)
            return null;
        return contract;
    }

    static bool TryItems(ProcessReader reader, ulong person, int dynamic, int offset, int maxCount, out ulong begin, out ulong end, out int count)
    {
        begin = end = 0;
        count = 0;
        ulong header = reader.ReadU64(FmPlayerLayout.Shifted(person, dynamic, offset)) ?? 0;
        if (!UserPointer(header))
            return false;
        return TrySpan(reader, header, maxCount, out begin, out end, out count);
    }

    static bool TrySpan(ProcessReader reader, ulong header, int maxCount, out ulong begin, out ulong end, out int count)
    {
        begin = reader.ReadU64(header) ?? 1;
        end = reader.ReadU64(header + 8) ?? 0;
        count = 0;
        if (end < begin || ((end - begin) & 7) != 0)
            return false;
        if (begin != 0 && !UserPointer(begin))
            return false;
        if (end != begin && !UserPointer(end))
            return false;
        long slots = (long)((end - begin) / 8);
        if (slots > maxCount)
            return false;
        count = (int)slots;
        return true;
    }

    static ulong ParseTraitId(string id)
    {
        if (!ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out ulong pointer) || !UserPointer(pointer))
            throw new ArgumentException("Característica desconhecida.");
        return pointer;
    }

    static ulong ParseTraitId(FmEditorTrait trait) => ParseTraitId(trait.Id);

    static string? PhraseAt(ProcessReader reader, ulong address) =>
        FirstText(reader, address, FmProfileLayout.IsTraitPhrase);

    static string? LabelAt(ProcessReader reader, ulong address) =>
        FirstText(reader, address, IsLabel);

    static string? FirstText(ProcessReader reader, ulong address, Func<string?, bool> accept)
    {
        string? direct = ReadLength(reader, address);
        if (accept(direct))
            return direct;
        ulong pointer = reader.ReadU64(address) ?? 0;
        if (!UserPointer(pointer))
            return null;
        string? via = ReadLength(reader, pointer);
        if (accept(via))
            return via;
        ulong inner = reader.ReadU64(pointer) ?? 0;
        if (!UserPointer(inner))
            return null;
        string? deep = ReadLength(reader, inner);
        return accept(deep) ? deep : null;
    }

    static bool IsLabel(string? text) =>
        !string.IsNullOrWhiteSpace(text)
        && text.Length is >= 3 and <= 90
        && text.Any(char.IsLetter)
        && !text.Any(char.IsControl);

    static string? ReadLength(ProcessReader reader, ulong address)
    {
        int size = reader.Read(address, 4) is byte[] head ? BitConverter.ToInt32(head) : -1;
        if (size is < 6 or > 90)
            return null;
        byte[]? bytes = reader.Read(address + 4, size);
        if (bytes is null || bytes.Any(value => value < 32 && value is not 9))
            return null;
        return Encoding.UTF8.GetString(bytes);
    }

    static bool UserPointer(ulong value) =>
        value >= 0x10000 && value <= 0x00007FFFFFFFFFFF && (value & 7) == 0;

    static TraitProbe Touch(Dictionary<(int Offset, int NameOffset), TraitProbe> stats, int offset, int nameOffset)
    {
        var key = (offset, nameOffset);
        if (!stats.TryGetValue(key, out var probe))
        {
            probe = new TraitProbe();
            stats.Add(key, probe);
        }

        return probe;
    }

    sealed class TraitProbe
    {
        readonly Dictionary<ulong, int> _seen = [];
        public int Sampled { get; private set; }
        public int Valid { get; private set; }
        public double CountSum { get; private set; }
        public int PhraseHits { get; private set; }
        public int LengthSum { get; private set; }

        public void Miss() => Sampled++;

        public void Hit(int count)
        {
            Sampled++;
            Valid++;
            CountSum += count;
        }

        public void Phrase(ulong item, string text)
        {
            PhraseHits++;
            LengthSum += text.Length;
            _seen[item] = _seen.GetValueOrDefault(item) + 1;
        }

        public int Repeated() => _seen.Count == 0 ? 0 : _seen.Values.Max();
    }
}
