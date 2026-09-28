using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

/// <summary>
/// Contract, foot, trait and injury decisions for the live editor.
/// Injury pointer measured on the same FM26 build as <see cref="FmPlayerLayout"/>
/// (player exporter: holder at person-0x190, item date at +0x20, return days at +0x28/+0x2A).
/// Foot, playing time, contract type and traits are chosen from the open database
/// and rejected when the sample does not match the expected shape.
/// </summary>
public static class FmProfileLayout
{
    public const int InjuryReference = -0x190;
    public const int InjuryItemType = 0x08;
    public const int InjuryItemDate = 0x20;
    public const int InjuryItemFullDays = 0x28;
    public const int InjuryItemLightDays = 0x2A;
    public const int SquadNumber = 0x5D;
    public const int MaxInjuries = 8;
    public const int MaxTraits = 16;

    public static readonly int[] FootOffsets =
    [
        -0x13A, -0x139, -0x138, -0x137,
        -0x5C, -0x5B, -0x58, -0x57, -0x56, -0x55,
        0x1A, 0x1B, 0x1C, 0x1D, 0x1E
    ];

    public const int PlayingTimeOffset = 0x54;

    public static readonly string[] PlayingTimeHighToLow =
    [
        "Estrela",
        "Jogador importante",
        "Titular",
        "Elenco",
        "Reserva",
        "Jovem promessa",
        "Perspectiva futura",
        "Excedente"
    ];

    /// <summary>
    /// Values measured on the open FM26 database. Byte +0x54 of the contract:
    /// 1/2/3 are the outfield tiers, 15 and 20 are goalkeepers, 22 is surplus.
    /// The mirror at +0x56 usually holds the same byte.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string> PlayingTimeLabels = new Dictionary<int, string>
    {
        [0] = "Não definido",
        [1] = "Estrela",
        [2] = "Jogador importante",
        [3] = "Titular",
        [4] = "Elenco",
        [5] = "Reserva de impacto",
        [6] = "Reserva",
        [7] = "Jovem promessa",
        [8] = "Perspectiva futura",
        [9] = "Excedente",
        [10] = "Titular do time B",
        [11] = "Reserva ocasional",
        [12] = "Disputando vaga",
        [13] = "Elenco de impacto",
        [14] = "Goleiro reserva",
        [15] = "Goleiro titular",
        [16] = "Goleiro de emergência",
        [17] = "Jovem promessa",
        [18] = "Perspectiva futura",
        [19] = "Jovem em destaque",
        [20] = "Goleiro jovem",
        [21] = "Titular do time B",
        [22] = "Excedente",
        [23] = "Elenco disputando vaga",
        [24] = "Elenco de impacto",
        [25] = "Goleiro de todas as copas",
        [26] = "Goleiro da copa nacional",
        [27] = "Goleiro da copa continental",
        [28] = "Reserva ocasional",
        [29] = "Jovem perto do time",
        [30] = "Jovem para o futuro"
    };

    public static readonly IReadOnlyDictionary<int, string> ContractTypeLabels = new Dictionary<int, string>
    {
        [0] = "Meio período",
        [1] = "Tempo integral",
        [2] = "Amador",
        [3] = "Juvenil",
        [4] = "Sem contrato",
        [5] = "Futuro profissional"
    };

    public static IReadOnlyList<int> ContractByteOffsets { get; } = BuildContractBytes();

    public static IReadOnlyList<int> TraitCandidateOffsets { get; } = BuildTraitOffsets();

    public readonly record struct FootObservation(int Offset, byte Value, int RawLeft, int RawRight);

    public readonly record struct AbilityByte(int Offset, byte Value, int CurrentAbility);

    public readonly record struct TraitScore(
        int Offset,
        int NameOffset,
        int Sampled,
        int Valid,
        int PhraseHits,
        int RepeatedItems,
        double MeanCount,
        double MeanPhraseLength);

    public sealed record FootChoice(int Offset, IReadOnlyList<FmEditorOption> Options);

    public sealed record EnumChoice(int Offset, IReadOnlyList<FmEditorOption> Options);

    public sealed record TraitChoice(int Offset, int NameOffset, bool CanAdd);

    public static FootChoice? ChooseFoot(IReadOnlyList<FootObservation> rows)
    {
        FootChoice? best = null;
        double bestGap = 0;
        foreach (var offsetGroup in rows.GroupBy(row => row.Offset))
        {
            var usable = offsetGroup.Where(row => row.RawLeft is >= 1 and <= 100 && row.RawRight is >= 1 and <= 100).ToList();
            if (usable.Count < 80 || usable.Any(row => row.Value > 6))
                continue;
            var buckets = usable.GroupBy(row => row.Value).Where(bucket => bucket.Count() >= 12).ToList();
            if (buckets.Count < 2)
                continue;
            var scored = buckets.Select(bucket => (
                Value: (int)bucket.Key,
                Left: bucket.Average(row => row.RawLeft),
                Right: bucket.Average(row => row.RawRight),
                Gap: bucket.Average(row => row.RawRight - row.RawLeft))).ToList();
            double gap = scored.Max(bucket => bucket.Gap) - scored.Min(bucket => bucket.Gap);
            if (gap < 45 || gap <= bestGap)
                continue;
            var labels = LabelFeet(scored);
            if (labels is null)
                continue;
            bestGap = gap;
            best = new FootChoice(offsetGroup.Key, labels);
        }

        return best;
    }

    public static EnumChoice? ChooseFixedPlayingTime(IReadOnlyList<AbilityByte> rows)
    {
        var sample = rows.Where(row => row.Offset == PlayingTimeOffset).ToList();
        if (sample.Count < 100)
            return null;
        int inRange = sample.Count(row => row.Value <= 30);
        if (inRange < sample.Count * 0.9)
            return null;
        if (sample.Count(row => row.Value == 1) < 20
            || sample.Count(row => row.Value == 2) < 20
            || sample.Count(row => row.Value == 3) < 20)
            return null;

        var options = sample
            .GroupBy(row => (int)row.Value)
            .Where(bucket => bucket.Count() >= 8 && PlayingTimeLabels.ContainsKey(bucket.Key))
            .OrderBy(bucket => bucket.Key)
            .Select(bucket => new FmEditorOption(bucket.Key, PlayingTimeLabels[bucket.Key]))
            .ToList();
        if (!options.Any(option => option.Value == 1)
            || !options.Any(option => option.Value == 2)
            || !options.Any(option => option.Value == 3))
            return null;
        return new EnumChoice(PlayingTimeOffset, options);
    }

    public static EnumChoice? ChoosePlayingTime(IReadOnlyList<AbilityByte> rows)
    {
        EnumChoice? best = null;
        double bestSpan = 0;
        foreach (var offsetGroup in rows.GroupBy(row => row.Offset))
        {
            if (offsetGroup.Count() < 100)
                continue;
            var choice = PlayingTimeAt(offsetGroup.ToList());
            if (choice is null)
                continue;
            double span = choice.Value.Span;
            if (span <= bestSpan)
                continue;
            bestSpan = span;
            best = new EnumChoice(offsetGroup.Key, choice.Value.Options);
        }

        return best;
    }

    public static EnumChoice? ChooseContractType(IReadOnlyList<AbilityByte> rows, int? exceptOffset)
    {
        EnumChoice? best = null;
        double bestGap = 0;
        foreach (var offsetGroup in rows.GroupBy(row => row.Offset))
        {
            if (exceptOffset is int skip && skip == offsetGroup.Key)
                continue;
            var sample = offsetGroup.ToList();
            if (sample.Count < 100)
                continue;
            int known = sample.Count(row => ContractTypeLabels.ContainsKey(row.Value));
            if (known < sample.Count * 0.98)
                continue;
            int above = sample.Count(row => row.Value > 5);
            if (above > sample.Count * 0.02)
                continue;
            var full = sample.Where(row => row.Value == 1).ToList();
            var youth = sample.Where(row => row.Value == 3).ToList();
            if (full.Count < 20 || youth.Count < 12)
                continue;
            double gap = full.Average(row => row.CurrentAbility) - youth.Average(row => row.CurrentAbility);
            if (gap < 20 || gap <= bestGap)
                continue;
            var options = sample
                .GroupBy(row => (int)row.Value)
                .Where(bucket => bucket.Count() >= 8 && ContractTypeLabels.ContainsKey(bucket.Key))
                .OrderBy(bucket => bucket.Key)
                .Select(bucket => new FmEditorOption(bucket.Key, ContractTypeLabels[bucket.Key]))
                .ToList();
            if (options.Count < 2)
                continue;
            bestGap = gap;
            best = new EnumChoice(offsetGroup.Key, options);
        }

        return best;
    }

    public static bool SquadNumberHolds(IReadOnlyList<int> values)
    {
        if (values.Count < 100)
            return false;
        int inRange = values.Count(value => value is >= 0 and <= 99);
        if (inRange < values.Count * 0.92)
            return false;
        return values.Distinct().Count() >= 8;
    }

    public static TraitChoice? ChooseTrait(IReadOnlyList<TraitScore> scores)
    {
        TraitScore? best = null;
        foreach (var score in scores)
        {
            if (score.Sampled < 24 || score.Valid < score.Sampled * 0.75)
                continue;
            if (score.PhraseHits < 8 || score.MeanCount is < 0.4 or > 6)
                continue;
            if (score.MeanPhraseLength < 14)
                continue;
            if (best is null
                || score.MeanPhraseLength > best.Value.MeanPhraseLength
                || (Math.Abs(score.MeanPhraseLength - best.Value.MeanPhraseLength) < 0.01 && score.PhraseHits > best.Value.PhraseHits))
                best = score;
        }

        if (best is not TraitScore chosen)
            return null;
        return new TraitChoice(chosen.Offset, chosen.NameOffset, chosen.RepeatedItems >= 5);
    }

    public static bool TryPlanInjuryClear(ulong begin, ulong end, int maxCount, out int count)
    {
        count = 0;
        if (!SpanFits(begin, end, maxCount, out count))
            return false;
        return count is >= 1 and <= MaxInjuries;
    }

    public static ulong[] PlanTraitIds(IReadOnlyList<ulong> current, IReadOnlyList<ulong> desired, bool canAdd, int capacity)
    {
        if (desired.Count != desired.Distinct().Count())
            throw new ArgumentException("Característica repetida.");
        if (capacity < 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        var currentSet = current.ToHashSet();
        var desiredSet = desired.ToHashSet();
        var kept = current.Where(desiredSet.Contains).ToList();
        var added = desired.Where(id => !currentSet.Contains(id)).ToList();
        if (added.Count > 0 && !canAdd)
            throw new ArgumentException("Não dá para incluir uma característica que este jogador não tem.");
        if (kept.Count + added.Count > capacity)
            throw new ArgumentException("Não há espaço para mais uma característica.");
        kept.AddRange(added);
        return kept.ToArray();
    }

    public static bool IsTraitPhrase(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length is < 6 or > 90)
            return false;
        if (text.Any(char.IsControl) || !text.Any(char.IsLetter))
            return false;
        int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (words >= 3)
            return true;
        if (words == 2)
            return text.Length >= 12;
        return text.Length >= 16;
    }

    public static string FootLabel(double meanLeftRaw, double meanRightRaw)
    {
        if (meanRightRaw >= 80 && meanLeftRaw <= 30)
            return "Só o direito";
        if (meanLeftRaw >= 80 && meanRightRaw <= 30)
            return "Só o esquerdo";
        if (Math.Abs(meanRightRaw - meanLeftRaw) <= 15)
            return "Ambos";
        return meanRightRaw > meanLeftRaw ? "Direito" : "Esquerdo";
    }

    static List<FmEditorOption>? LabelFeet(List<(int Value, double Left, double Right, double Gap)> scored)
    {
        var preliminary = scored.Select(bucket => (
            bucket.Value,
            Label: FootLabel(bucket.Left, bucket.Right),
            bucket.Left,
            bucket.Right)).ToList();
        var labels = new Dictionary<int, string>();
        foreach (var collision in preliminary.GroupBy(bucket => bucket.Label))
        {
            var ordered = collision.OrderBy(bucket => bucket.Left).ThenByDescending(bucket => bucket.Right).ToList();
            if (collision.Key is "Direito" or "Só o direito")
            {
                labels[ordered[0].Value] = "Só o direito";
                for (int index = 1; index < ordered.Count; index++)
                    labels[ordered[index].Value] = "Direito";
                continue;
            }

            if (collision.Key is "Esquerdo" or "Só o esquerdo")
            {
                labels[ordered[^1].Value] = "Só o esquerdo";
                for (int index = 0; index < ordered.Count - 1; index++)
                    labels[ordered[index].Value] = "Esquerdo";
                continue;
            }

            if (ordered.Count > 1)
                return null;
            labels[ordered[0].Value] = collision.Key;
        }

        if (labels.Values.Distinct(StringComparer.Ordinal).Count() != labels.Count)
            return null;
        return labels
            .OrderBy(pair => pair.Key)
            .Select(pair => new FmEditorOption(pair.Key, pair.Value))
            .ToList();
    }

    readonly record struct PlayingSeries(double Span, IReadOnlyList<FmEditorOption> Options);

    static PlayingSeries? PlayingTimeAt(List<AbilityByte> rows)
    {
        var groups = rows
            .GroupBy(row => (int)row.Value)
            .Select(bucket => new Group(bucket.Key, bucket.Count(), bucket.Average(row => row.CurrentAbility)))
            .Where(group => group.Count >= 8)
            .OrderBy(group => group.Value)
            .ToList();
        if (groups.Count < 4)
            return null;

        Group? zero = groups.FirstOrDefault(group => group.Value == 0);
        var series = groups.Where(group => group.Value != 0).ToList();
        bool zeroSeparate = zero is not null && series.Count >= 4 && ZeroLooksUnset(zero, series);
        if (!zeroSeparate)
            series = groups;
        if (series.Count < 4 || series.Count > PlayingTimeHighToLow.Length)
            return null;
        if (series[0].Value is not (0 or 1))
            return null;
        if (!Contiguous(series))
            return null;

        bool decreasing = Monotonic(series, descendingAbility: true);
        bool increasing = Monotonic(series, descendingAbility: false);
        if (decreasing == increasing)
            return null;
        double span = series.Max(group => group.Mean) - series.Min(group => group.Mean);
        if (span < 35)
            return null;
        var ranked = decreasing ? series : series.AsEnumerable().Reverse().ToList();
        if (ranked[0].Count > MedianCount(series))
            return null;

        var options = new List<FmEditorOption>();
        if (zeroSeparate && zero is not null)
            options.Add(new FmEditorOption(0, "Não definido"));
        for (int index = 0; index < ranked.Count; index++)
            options.Add(new FmEditorOption(ranked[index].Value, PlayingTimeHighToLow[index]));
        return new PlayingSeries(span, options.OrderBy(option => option.Value).ToList());
    }

    static bool ZeroLooksUnset(Group zero, List<Group> series)
    {
        double highest = series.Max(group => group.Mean);
        double lowest = series.Min(group => group.Mean);
        return zero.Mean + 8 < highest && zero.Mean > lowest - 8;
    }

    static bool Contiguous(List<Group> series)
    {
        for (int index = 1; index < series.Count; index++)
        {
            if (series[index].Value != series[index - 1].Value + 1)
                return false;
        }

        return true;
    }

    static bool Monotonic(List<Group> series, bool descendingAbility)
    {
        for (int index = 1; index < series.Count; index++)
        {
            double previous = series[index - 1].Mean;
            double current = series[index].Mean;
            if (descendingAbility)
            {
                if (current > previous + 8)
                    return false;
            }
            else if (current + 8 < previous)
            {
                return false;
            }
        }

        return true;
    }

    static int MedianCount(List<Group> series)
    {
        var counts = series.Select(group => group.Count).OrderBy(count => count).ToList();
        return counts[counts.Count / 2];
    }

    static bool SpanFits(ulong begin, ulong end, int maxCount, out int count)
    {
        count = 0;
        if (end < begin || ((end - begin) & 7) != 0)
            return false;
        if (begin != 0 && !UserPointer(begin))
            return false;
        if (end != 0 && !UserPointer(end) && end != begin)
            return false;
        long slots = (long)((end - begin) / 8);
        if (slots > maxCount)
            return false;
        count = (int)slots;
        return true;
    }

    static bool UserPointer(ulong value) =>
        value >= 0x10000 && value <= 0x00007FFFFFFFFFFF && (value & 7) == 0;

    static int[] BuildContractBytes()
    {
        var offsets = new List<int>();
        for (int offset = 0x50; offset <= 0x7F; offset++)
        {
            if (offset is 0x51 or 0x57 or SquadNumber)
                continue;
            offsets.Add(offset);
        }

        return offsets.ToArray();
    }

    static int[] BuildTraitOffsets()
    {
        int[] skipped = [0, -0x158, -0x150, InjuryReference, 0x50, 0x58, 0x60, 0x68, 0x88, 0xA8];
        var offsets = new List<int>();
        for (int offset = -0x280; offset <= 0x120; offset += 8)
        {
            if (skipped.Contains(offset))
                continue;
            offsets.Add(offset);
        }

        return offsets.ToArray();
    }

    sealed record Group(int Value, int Count, double Mean);
}
