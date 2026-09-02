namespace FmMarketUpdater.Core.Domain;

/// <summary>
/// Football Manager unique IDs. The editor XML uses the long form:
/// long = short * 4_294_967_297 (Fermat number used by SI / FMME templates).
/// </summary>
public readonly record struct FmId(long ShortId, long LongId)
{
    public const long FermatFactor = 4_294_967_297L;

    public static FmId FromShort(long shortId)
    {
        if (shortId < 0)
            throw new ArgumentOutOfRangeException(nameof(shortId));
        return new FmId(shortId, checked(shortId * FermatFactor));
    }

    public static FmId FromLong(long longId)
    {
        if (longId < 0)
            throw new ArgumentOutOfRangeException(nameof(longId));
        if (longId % FermatFactor != 0)
            throw new ArgumentException($"Value {longId} is not a Fermat-encoded FM unique id.", nameof(longId));
        return new FmId(longId / FermatFactor, longId);
    }

    public static FmId FromRaw(long value)
    {
        if (value >= FermatFactor && value % FermatFactor == 0)
            return FromLong(value);
        return FromShort(value);
    }

    public static bool TryFromRaw(long value, out FmId id)
    {
        try
        {
            id = FromRaw(value);
            return true;
        }
        catch (Exception)
        {
            id = default;
            return false;
        }
    }
}
