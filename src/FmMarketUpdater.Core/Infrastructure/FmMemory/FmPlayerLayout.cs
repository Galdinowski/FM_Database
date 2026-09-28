namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

/// <summary>
/// Player-object layout measured on FM26 6000.0.52.8888375
/// (SHA-256 3653C97F9CCEC2BE28EDC4FAAE67304B5B6C26733F2F07DEA3E7C591D3B9FF73).
/// Checked live on Kylian Mbappé (uid 85139014): CA 195, finishing raw 90 shown 18,
/// pace raw 95 shown 19, weekly wage 496918, contract day 181 of 2029 (30 Jun).
/// </summary>
public static class FmPlayerLayout
{
    public const int PlayerDynamic = 0x288;
    public const int PlayerStaffDynamic = 0x380;
    public const ulong MeasuredTableRva = 0x4E49490;

    const int HistoryCopy = -0x13A;
    const int SourceBase = 0x28;
    const int StaffRelative = -(PlayerStaffDynamic - PlayerDynamic);
    const int AbilityCa = -0x24;
    const int AbilityPa = -0x22;

    public const int Registration = 0xA8;
    public const int WeeklyWage = 0x20;
    public const int ContractDay = 0x48;
    public const uint MaxWeeklyWage = 50_000_000;
    public const int TeamSlot = 0x180;
    public const int TeamClub = 0x30;
    public const int TeamReputation = 0xA8;

    // Competition sits on the same team object as the club pointer and reputation.
    // Names are used only when a large share of teams yield a readable string.
    public const int TeamCompetition = 0x50;
    public const int CompetitionFullName = 0x40;
    public const int CompetitionShortName = 0x48;
    public const int CompetitionGender = 0xF9;
    public const int CurrentAbilityMirror = 6;
    public const int PotentialAbilityMirror = 7;

    public static int MoveAbility(int current, int delta) => Math.Clamp(current + delta, 1, 200);

    public readonly record struct TeamPointerSlot(bool OnRegistration, int Offset);

    public static readonly TeamPointerSlot[] TeamSlots =
    [
        new(false, -0x158),
        new(false, -0x150),
        new(true, 0x10),
        new(true, 0x18),
    ];

    public enum ValueKind { Scaled, Position, Personality }

    public sealed record Field(string Id, string Label, string Group, ValueKind Kind, int Offset, int Min, int Max);

    public static IReadOnlyList<Field> Fields { get; } = BuildFields();

    static readonly Dictionary<string, Field> ById = Fields.ToDictionary(field => field.Id, StringComparer.Ordinal);

    public static bool TryGetField(string id, out Field field) => ById.TryGetValue(id, out field!);

    public static int Relative(int dynamicOffset) => dynamicOffset switch
    {
        PlayerDynamic => 0,
        PlayerStaffDynamic => StaffRelative,
        _ => throw new InvalidOperationException("Este registo não é um jogador.")
    };

    public static ulong Address(ulong person, int dynamicOffset, Field field)
    {
        int delta = field.Kind == ValueKind.Personality
            ? field.Offset
            : HistoryCopy + Relative(dynamicOffset) + field.Offset - SourceBase;
        return At(person, delta);
    }

    public static ulong AbilityAddress(ulong person, int dynamicOffset, bool potential) =>
        At(person, (potential ? AbilityPa : AbilityCa) + Relative(dynamicOffset));

    public static ulong Shifted(ulong person, int dynamicOffset, int purePlayerOffset)
    {
        int delta = purePlayerOffset < 0 ? purePlayerOffset + Relative(dynamicOffset) : purePlayerOffset;
        return At(person, delta);
    }

    public static ulong At(ulong address, int delta)
    {
        ulong next = unchecked(address + (ulong)delta);
        if (next < 0x10000 || next > 0x00007FFFFFFFFFFF)
            throw new InvalidOperationException("O endereço calculado saiu da memória de usuário.");
        return next;
    }

    public static int ShowScaled(int raw)
    {
        if (raw <= 0)
            return 1;
        return Math.Clamp((int)Math.Round(raw * 20.0 / 100.0, MidpointRounding.AwayFromZero), 1, 20);
    }

    public static byte StoreScaled(int shown)
    {
        if (shown is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(shown), "Atributo tem de ficar entre 1 e 20.");
        return (byte)(shown * 5);
    }

    public static DateOnly? DecodeContract(ushort dayRaw, ushort year)
    {
        int day = dayRaw & 0x1FF;
        if (year is < 2000 or > 2100 || day < 1 || day > DaysInYear(year))
            return null;
        return new DateOnly(year, 1, 1).AddDays(day - 1);
    }

    public static ushort EncodeDay(ushort existingRaw, DateOnly date)
    {
        if (date.Year is < 2000 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(date), "O fim do contrato tem de ficar entre 2000 e 2100.");
        return (ushort)((existingRaw & ~0x1FF) | (date.DayOfYear & 0x1FF));
    }

    public static long AnnualWage(uint weekly) => (long)weekly * 52;

    static int DaysInYear(int year) => DateTime.IsLeapYear(year) ? 366 : 365;

    static Field[] BuildFields() =>
    [
        Pos("goalkeeper", "Goleiro", 0x2A),
        Pos("defenderLeft", "Lateral esquerdo", 0x2C),
        Pos("defenderCentral", "Zagueiro", 0x2D),
        Pos("defenderRight", "Lateral direito", 0x2E),
        Pos("wingBackLeft", "Ala esquerdo", 0x37),
        Pos("defensiveMidfielder", "Volante", 0x2F),
        Pos("wingBackRight", "Ala direito", 0x38),
        Pos("midfielderLeft", "Meia esquerda", 0x30),
        Pos("midfielderCentral", "Meia central", 0x31),
        Pos("midfielderRight", "Meia direita", 0x32),
        Pos("attackingMidfielderLeft", "Meia-atacante esquerdo", 0x33),
        Pos("attackingMidfielderCentral", "Meia-atacante central", 0x34),
        Pos("attackingMidfielderRight", "Meia-atacante direito", 0x35),
        Pos("striker", "Atacante", 0x36),

        Scaled("crossing", "Cruzamento", "Técnicos", 0x39),
        Scaled("dribbling", "Drible", "Técnicos", 0x3A),
        Scaled("finishing", "Finalização", "Técnicos", 0x3B),
        Scaled("heading", "Cabeceio", "Técnicos", 0x3C),
        Scaled("longShots", "Chute de longe", "Técnicos", 0x3D),
        Scaled("marking", "Marcação", "Técnicos", 0x3E),
        Scaled("passing", "Passe", "Técnicos", 0x40),
        Scaled("penalties", "Pênaltis", "Técnicos", 0x41),
        Scaled("tackling", "Desarme", "Técnicos", 0x42),
        Scaled("firstTouch", "Primeiro toque", "Técnicos", 0x4F),
        Scaled("technique", "Técnica", "Técnicos", 0x50),
        Scaled("corners", "Escanteio", "Técnicos", 0x54),
        Scaled("longThrows", "Lançamento longo", "Técnicos", 0x57),
        Scaled("freeKicks", "Falta", "Técnicos", 0x5C),

        Scaled("offTheBall", "Desmarcação", "Mentais", 0x3F),
        Scaled("vision", "Visão", "Mentais", 0x43),
        Scaled("anticipation", "Antecipação", "Mentais", 0x4A),
        Scaled("decisions", "Decisão", "Mentais", 0x4B),
        Scaled("positioning", "Posicionamento", "Mentais", 0x4D),
        Scaled("flair", "Improviso", "Mentais", 0x53),
        Scaled("teamwork", "Trabalho em equipe", "Mentais", 0x55),
        Scaled("workRate", "Empenho", "Mentais", 0x56),
        Scaled("leadership", "Liderança", "Mentais", 0x61),
        Scaled("aggression", "Agressividade", "Mentais", 0x66),
        Scaled("bravery", "Coragem", "Mentais", 0x64),
        Scaled("determination", "Determinação", "Mentais", 0x6C),
        Scaled("composure", "Compostura", "Mentais", 0x6D),
        Scaled("concentration", "Concentração", "Mentais", 0x6E),

        Scaled("acceleration", "Aceleração", "Físicos", 0x5B),
        Scaled("strength", "Força", "Físicos", 0x5D),
        Scaled("stamina", "Resistência", "Físicos", 0x5E),
        Scaled("pace", "Velocidade", "Físicos", 0x5F),
        Scaled("jumpingReach", "Impulsão", "Físicos", 0x60),
        Scaled("balance", "Equilíbrio", "Físicos", 0x63),
        Scaled("agility", "Agilidade", "Físicos", 0x67),
        Scaled("naturalFitness", "Preparo físico", "Físicos", 0x6B),

        Scaled("handling", "Controle", "Goleiro", 0x44),
        Scaled("aerialAbility", "Jogo aéreo", "Goleiro", 0x45),
        Scaled("commandOfArea", "Comando de área", "Goleiro", 0x46),
        Scaled("communication", "Comunicação", "Goleiro", 0x47),
        Scaled("kicking", "Chute", "Goleiro", 0x48),
        Scaled("throwing", "Arremesso", "Goleiro", 0x49),
        Scaled("oneOnOnes", "Saída 1x1", "Goleiro", 0x4C),
        Scaled("reflexes", "Reflexos", "Goleiro", 0x4E),
        Scaled("eccentricity", "Excentricidade", "Goleiro", 0x58),
        Scaled("rushingOut", "Saída do gol", "Goleiro", 0x59),
        Scaled("tendencyToPunch", "Soco", "Goleiro", 0x5A),

        Scaled("leftFoot", "Pé esquerdo", "Pés", 0x51),
        Scaled("rightFoot", "Pé direito", "Pés", 0x52),

        Scaled("dirtiness", "Jogo sujo", "Ocultos", 0x62),
        Scaled("consistency", "Regularidade", "Ocultos", 0x65),
        Scaled("importantMatches", "Jogos importantes", "Ocultos", 0x68),
        Scaled("injuryProneness", "Propensão a lesão", "Ocultos", 0x69),
        Scaled("versatility", "Versatilidade", "Ocultos", 0x6A),

        Personality("adaptability", "Adaptabilidade", 0x70),
        Personality("ambition", "Ambição", 0x71),
        Personality("loyalty", "Lealdade", 0x72),
        Personality("pressure", "Pressão", 0x73),
        Personality("professionalism", "Profissionalismo", 0x74),
        Personality("sportsmanship", "Desportivismo", 0x75),
        Personality("temperament", "Temperamento", 0x76),
        Personality("controversy", "Controvérsia", 0x77),
    ];

    static Field Pos(string id, string label, int offset) =>
        new(id, label, "Posições", ValueKind.Position, offset, 0, 20);

    static Field Scaled(string id, string label, string group, int offset) =>
        new(id, label, group, ValueKind.Scaled, offset, 1, 20);

    static Field Personality(string id, string label, int offset) =>
        new(id, label, "Personalidade", ValueKind.Personality, offset, 1, 20);
}
