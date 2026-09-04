namespace FmMarketUpdater.Core.Application;

public sealed class MatchingOptions
{
    public const string SectionName = "Matching";

    public int ExternalIdWeight { get; set; } = 100;
    public int BirthDateWeight { get; set; } = 40;
    public int ExactNameWeight { get; set; } = 30;
    public int FuzzyNameWeight { get; set; } = 20;
    public int NationalityWeight { get; set; } = 10;
    public int ClubWeight { get; set; } = 15;
    public int MinReviewScore { get; set; } = 50;
    public int CloseCandidateDelta { get; set; } = 8;
}

public sealed class HttpCacheOptions
{
    public const string SectionName = "HttpCache";

    public int TeamTtlHours { get; set; } = 168;
    public int PlayerTtlHours { get; set; } = 168;
    public int TransferTtlHours { get; set; } = 12;
}
