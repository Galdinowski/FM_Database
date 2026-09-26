namespace FmMarketUpdater.Core.Domain;

/// <summary>
/// Values taken from the working PGE XML (2620) and from FMME settings/person.yaml.
/// </summary>
public static class FmEditorConstants
{
    public const int PersonTableType = 1;
    /// <summary>FMME person.yaml: contract.club.id</summary>
    public const uint ClubPropertyId = 1_348_695_145;
    /// <summary>FMME person.yaml: contract.club_contract.contract_expires. Date.</summary>
    public const uint ContractExpiresPropertyId = 1_348_691_320;
    /// <summary>FMME person.yaml: contract.club_contract.wage. Weekly amount.</summary>
    public const uint WagePropertyId = 1_348_695_911;
    public const int XmlVersion = 3733;
    public const int RuleGroupVersion = 1639;
    public const string Orvs = "2620";
    public const string Svvs = "2620";
    public const string EditorBranch = "fm26-rel-prod";
}
