namespace FmMarketUpdater.Core.Infrastructure.FmMemory;

/// <summary>
/// Loan contracts measured on the open FM26 database.
/// Each object is 0xF8 bytes, points at the player (+0x08) and the loan team (+0x10/+0x18),
/// and keeps wage, start, end and agreed playing time in the same places as the full contract.
/// </summary>
public static class FmLoanLayout
{
    public const int Stride = 0xF8;
    public const ulong VtableRva = 0x45A1268;
    public const int Person = 0x08;
    public const int Team = 0x10;
    public const int TeamCopy = 0x18;
    public const int WeeklyWage = 0x20;
    public const int StartDay = 0x44;
    public const int EndDay = 0x48;
    public const int PlayingTime = 0x54;
    public const string DealLoan = "loan";
    public const string DealTransfer = "transfer";

    public static bool IsLoan(string? deal) =>
        string.Equals(deal, DealLoan, StringComparison.OrdinalIgnoreCase);

    public static bool RetargetOnLoan(bool onRegistration, ulong pointer, ulong playingTeam) =>
        !onRegistration && playingTeam >= 0x10000 && pointer == playingTeam;

    public static bool RetargetOnTransfer(ulong pointer, ulong playingTeam, ulong parentTeam) =>
        pointer >= 0x10000 && (pointer == playingTeam || (parentTeam >= 0x10000 && pointer == parentTeam));
}

static class FmLoanIndex
{
    public static Dictionary<ulong, ulong> Find(ProcessReader reader, ModuleInfo plugin, CancellationToken cancellationToken)
    {
        ulong vtable = plugin.Base + FmLoanLayout.VtableRva;
        if (!IsLoanVtable(reader, plugin, vtable))
            return [];

        var needle = BitConverter.GetBytes(vtable);
        foreach (var region in reader.Regions())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (region.Type != Native.MemPrivate || !region.Writable)
                continue;
            if (region.Size is < 0x10_0000 or > 32 * 1024 * 1024)
                continue;
            byte[]? data = reader.Read(region.Base, (int)region.Size);
            if (data is null)
                continue;
            int found = IndexOf(data, needle);
            if (found < 0)
                continue;
            ulong start = WalkStart(reader, region.Base + (ulong)found, region.Base, vtable);
            var deals = ReadRun(reader, start, vtable, cancellationToken);
            if (deals.Count >= 32)
                return deals;
        }

        return [];
    }

    static Dictionary<ulong, ulong> ReadRun(ProcessReader reader, ulong start, ulong vtable, CancellationToken cancellationToken)
    {
        var deals = new Dictionary<ulong, ulong>();
        for (int index = 0; index < 20_000; index++)
        {
            if ((index & 255) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            ulong address = start + (ulong)index * FmLoanLayout.Stride;
            if ((reader.ReadU64(address) ?? 0) != vtable)
                break;
            ulong person = reader.ReadU64(address + FmLoanLayout.Person) ?? 0;
            ulong team = reader.ReadU64(address + FmLoanLayout.Team) ?? 0;
            if (person < 0x10000 || (person & 7) != 0 || team < 0x10000 || (team & 7) != 0)
                continue;
            deals[person] = address;
        }

        return deals;
    }

    static ulong WalkStart(ProcessReader reader, ulong found, ulong regionBase, ulong vtable)
    {
        ulong cursor = found;
        while (cursor >= regionBase + (ulong)FmLoanLayout.Stride)
        {
            ulong previous = cursor - (ulong)FmLoanLayout.Stride;
            if ((reader.ReadU64(previous) ?? 0) != vtable)
                break;
            cursor = previous;
        }

        return cursor;
    }

    static int IndexOf(byte[] data, byte[] needle)
    {
        int offset = 0;
        while (offset + needle.Length <= data.Length)
        {
            int found = data.AsSpan(offset).IndexOf(needle);
            if (found < 0)
                return -1;
            int absolute = offset + found;
            if ((absolute & 7) == 0)
                return absolute;
            offset = absolute + 1;
        }

        return -1;
    }

    static bool IsLoanVtable(ProcessReader reader, ModuleInfo plugin, ulong vtable)
    {
        if (!plugin.Contains(vtable))
            return false;
        ulong? column = reader.ReadU64(vtable - 8);
        if (column is null || !plugin.Contains(column.Value))
            return false;
        byte[]? locator = reader.Read(column.Value, 24);
        if (locator is null || BitConverter.ToUInt32(locator, 0) != 1)
            return false;
        uint typeRva = BitConverter.ToUInt32(locator, 12);
        uint selfRva = BitConverter.ToUInt32(locator, 20);
        if (plugin.Base + selfRva != column.Value || typeRva + 16 >= plugin.Size)
            return false;
        byte[]? name = reader.Read(plugin.Base + typeRva + 16, 64);
        if (name is null)
            return false;
        int end = Array.IndexOf(name, (byte)0);
        if (end <= 0)
            return false;
        string text = System.Text.Encoding.ASCII.GetString(name, 0, end);
        return text.Contains("LOAN_CONTRACT", StringComparison.Ordinal);
    }
}
