using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

static class FmClubMemory
{
    public static FmClubSheet Read(ProcessReader reader, uint uid, ulong club, ulong team)
    {
        string name = ReadClubName(reader, club);
        if (!name.Any(char.IsLetter))
            throw new InvalidOperationException("O nome do clube não validou nesta build do FM.");
        int reputation = reader.ReadU16(FmPlayerLayout.At(team, FmPlayerLayout.TeamReputation))
            ?? throw new InvalidOperationException("A reputação do clube não pôde ser lida.");
        ushort marker = 0;
        ulong finance = reader.ReadU64(club + (ulong)FmClubLayout.FinancePointer) ?? 0;
        if (finance >= 0x10000 && (finance & 7) == 0)
            marker = reader.ReadU16(finance) ?? 0;
        ulong facilities = reader.ReadU64(club + (ulong)FmClubLayout.FacilitiesPointer) ?? 0;
        if (facilities < 0x10000 || (facilities & 7) != 0)
            facilities = 0;

        var fields = new List<FmEditorField>();
        if (FmClubLayout.IsKnown(marker) && finance != 0)
        {
            foreach (var money in FmClubLayout.MoneyFields(marker))
            {
                if (reader.ReadI32(finance + (ulong)money.Offset) is not int value)
                    continue;
                fields.Add(new FmEditorField(
                    money.Id,
                    money.Label,
                    "Finanças",
                    value,
                    Math.Min(FmClubLayout.MinMoney, value),
                    Math.Max(FmClubLayout.MaxMoney, value)));
            }
        }

        foreach (var facility in FmClubLayout.FacilityFields)
        {
            ulong block = facility.OnFinance ? finance : facilities;
            if (block == 0 || (facility.OnFinance && !FmClubLayout.IsFull(marker)))
                continue;
            int rating = reader.ReadU8(block + (ulong)facility.Offset) ?? -1;
            if (!FmClubLayout.IsFacility(rating))
                continue;
            fields.Add(new FmEditorField(facility.Id, facility.Label, "Instalações", rating, FmClubLayout.MinFacility, FmClubLayout.MaxFacility));
        }

        return new FmClubSheet(uid, name, ReadAbbreviation(reader, club, name), reputation, fields);
    }

    public static void Apply(ProcessReader reader, ulong club, ulong team, FmClubWrite write)
    {
        if (write.Reputation is int reputation)
        {
            FmClubLayout.RequireReputation(reputation);
            int current = reader.ReadU16(FmPlayerLayout.At(team, FmPlayerLayout.TeamReputation))
                ?? throw new InvalidOperationException("A reputação do clube não pôde ser lida.");
            if (current != reputation)
                reader.Write(FmPlayerLayout.At(team, FmPlayerLayout.TeamReputation), BitConverter.GetBytes((ushort)reputation));
        }

        if (write.Fields is not { Count: > 0 })
            return;

        ulong finance = reader.ReadU64(club + (ulong)FmClubLayout.FinancePointer) ?? 0;
        ushort marker = finance >= 0x10000 && (finance & 7) == 0 ? reader.ReadU16(finance) ?? (ushort)0 : (ushort)0;
        ulong facilities = reader.ReadU64(club + (ulong)FmClubLayout.FacilitiesPointer) ?? 0;
        if (facilities < 0x10000 || (facilities & 7) != 0)
            facilities = 0;
        if (!FmClubLayout.IsKnown(marker))
            finance = 0;

        foreach (var (id, value) in write.Fields)
        {
            if (FmClubLayout.TryGetMoney(marker, id, out var money))
            {
                if (finance == 0)
                    throw new InvalidOperationException("As finanças deste clube não validaram. Abra a ficha de novo.");
                WriteMoney(reader, finance, money, value);
                continue;
            }

            if (!FmClubLayout.TryGetFacility(marker, id, out var facility))
                throw new ArgumentException($"O clube não tem o campo {id}.");
            ulong block = facility.OnFinance ? finance : facilities;
            if (block == 0)
                throw new InvalidOperationException("As instalações deste clube não validaram. Abra a ficha de novo.");
            WriteFacility(reader, block, facility, value);
        }
    }

    static void WriteMoney(ProcessReader reader, ulong finance, FmClubLayout.MoneyField field, int value)
    {
        FmClubLayout.RequireMoney(value);
        ulong address = finance + (ulong)field.Offset;
        int current = reader.ReadI32(address) ?? throw new InvalidOperationException($"Não foi possível ler {field.Label}.");
        if (current == value)
            return;
        reader.Write(address, BitConverter.GetBytes(value));
        if (field.Id != "transferBudget")
            return;
        var held = new Dictionary<int, int>();
        foreach (int mirror in FmClubLayout.TransferMirrors)
        {
            if (reader.ReadI32(finance + (ulong)mirror) is int mirrorValue)
                held[mirror] = mirrorValue;
        }

        foreach (int mirror in FmClubLayout.MirrorsHolding(current, held))
            reader.Write(finance + (ulong)mirror, BitConverter.GetBytes(value));
    }

    static void WriteFacility(ProcessReader reader, ulong block, FmClubLayout.FacilityField field, int value)
    {
        FmClubLayout.RequireFacility(value);
        ulong address = block + (ulong)field.Offset;
        int current = reader.ReadU8(address) ?? -1;
        if (!FmClubLayout.IsFacility(current))
            throw new InvalidOperationException($"{field.Label} não validou nesta build do FM.");
        if (current == value)
            return;
        reader.Write(address, [(byte)value]);
    }

    static string ReadClubName(ProcessReader reader, ulong club) =>
        ReadClubText(reader, club, 0xC8) ?? ReadClubText(reader, club, 0xC0) ?? "";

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
        string text = System.Text.Encoding.UTF8.GetString(bytes);
        return text.Any(char.IsLetter) ? text : null;
    }
}
