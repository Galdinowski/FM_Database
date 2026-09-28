namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

/// <summary>
/// Club finance and facility layout measured on FM26 6000.0.52.8888375
/// (SHA-256 3653C97F9CCEC2BE28EDC4FAAE67304B5B6C26733F2F07DEA3E7C591D3B9FF73).
/// Manchester City, finance marker 0xD2E8: balance +0x14 = 405425494,
/// transfer budget +0x7CC = 9900000, weekly wage budget +0x810 = 4753261,
/// training 20, youth facilities 20, youth coaching 19, youth recruitment 20,
/// corporate facilities 14. The same balance and facility offsets hold on the
/// lighter marker 0xCE48 (Real Madrid balance 97300716, training 18). Transfer
/// and wage offsets of the full block read a constant on that marker, so they
/// stay closed there.
/// </summary>
public static class FmClubLayout
{
    public const int FinancePointer = 0x150;
    public const int FacilitiesPointer = 0x100;
    public const ushort FullFinance = 0xD2E8;
    public const ushort LegacyFinance = 0xB318;
    public const ushort LightFinance = 0xCE48;

    public const int Balance = 0x14;
    public const int TransferBudget = 0x7CC;
    public const int WageBudget = 0x810;
    public const int CorporateFacilities = 0x8B5;
    public const int Training = 0x118;
    public const int YouthFacilities = 0x123;
    public const int YouthCoaching = 0x124;
    public const int YouthRecruitment = 0x125;

    public const int MinMoney = -2_000_000_000;
    public const int MaxMoney = 2_000_000_000;
    public const int MinFacility = 1;
    public const int MaxFacility = 20;
    public const int MinReputation = 0;
    public const int MaxReputation = 10_000;

    public readonly record struct MoneyField(string Id, string Label, int Offset);

    public readonly record struct FacilityField(string Id, string Label, int Offset, bool OnFinance);

    public static readonly MoneyField[] FullMoney =
    [
        new("balance", "Saldo", Balance),
        new("transferBudget", "Orçamento de transferências", TransferBudget),
        new("wageBudget", "Orçamento salarial semanal", WageBudget)
    ];

    public static readonly MoneyField[] LightMoney =
    [
        new("balance", "Saldo", Balance)
    ];

    public static readonly FacilityField[] FacilityFields =
    [
        new("training", "Instalações de treino", Training, false),
        new("youthFacilities", "Instalações de jovens", YouthFacilities, false),
        new("youthCoaching", "Treino de jovens", YouthCoaching, false),
        new("youthRecruitment", "Recrutamento de jovens", YouthRecruitment, false),
        new("corporate", "Instalações corporativas", CorporateFacilities, true)
    ];

    public static readonly int[] TransferMirrors = [0x7D0, 0x7DC];

    public static bool IsFull(ushort marker) => marker is FullFinance or LegacyFinance;

    public static bool IsKnown(ushort marker) => IsFull(marker) || marker == LightFinance;

    public static IReadOnlyList<MoneyField> MoneyFields(ushort marker) =>
        IsFull(marker) ? FullMoney : marker == LightFinance ? LightMoney : [];

    public static bool TryGetMoney(ushort marker, string id, out MoneyField field)
    {
        foreach (var candidate in MoneyFields(marker))
        {
            if (candidate.Id == id)
            {
                field = candidate;
                return true;
            }
        }

        field = default;
        return false;
    }

    public static bool TryGetFacility(ushort marker, string id, out FacilityField field)
    {
        foreach (var candidate in FacilityFields)
        {
            if (candidate.Id != id)
                continue;
            if (candidate.OnFinance && !IsFull(marker))
                break;
            field = candidate;
            return true;
        }

        field = default;
        return false;
    }

    public static bool IsFacility(int value) => value is >= MinFacility and <= MaxFacility;

    public static void RequireReputation(int value)
    {
        if (value is < MinReputation or > MaxReputation)
            throw new ArgumentOutOfRangeException(nameof(value), $"A reputação fica entre {MinReputation} e {MaxReputation}.");
    }

    public static void RequireMoney(int value)
    {
        if (value is < MinMoney or > MaxMoney)
            throw new ArgumentOutOfRangeException(nameof(value), $"O valor fica entre {MinMoney} e {MaxMoney}.");
    }

    public static void RequireFacility(int value)
    {
        if (!IsFacility(value))
            throw new ArgumentOutOfRangeException(nameof(value), $"A instalação fica entre {MinFacility} e {MaxFacility}.");
    }

    public static IReadOnlyList<int> MirrorsHolding(int previous, IReadOnlyDictionary<int, int> values) =>
        TransferMirrors.Where(offset => values.TryGetValue(offset, out int held) && held == previous).ToArray();
}
