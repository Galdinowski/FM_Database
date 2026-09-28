using FmMarketUpdater.Core.Infrastructure.FmMemory;

namespace FmMarketUpdater.Core.Tests;

public class FmClubLayoutTests
{
    [Fact]
    public void Full_finance_exposes_balance_transfer_budget_and_weekly_wage_budget()
    {
        var fields = FmClubLayout.MoneyFields(FmClubLayout.FullFinance);
        fields.Select(field => field.Id).Should().Equal("balance", "transferBudget", "wageBudget");
        fields.Single(field => field.Id == "balance").Offset.Should().Be(0x14);
        fields.Single(field => field.Id == "transferBudget").Offset.Should().Be(0x7CC);
        fields.Single(field => field.Id == "wageBudget").Offset.Should().Be(0x810);
        FmClubLayout.MoneyFields(FmClubLayout.LegacyFinance).Select(field => field.Id).Should().Equal("balance", "transferBudget", "wageBudget");
    }

    [Fact]
    public void Light_finance_keeps_balance_and_closes_budgets_that_do_not_move()
    {
        FmClubLayout.MoneyFields(FmClubLayout.LightFinance).Select(field => field.Id).Should().Equal("balance");
        FmClubLayout.TryGetMoney(FmClubLayout.LightFinance, "transferBudget", out _).Should().BeFalse();
        FmClubLayout.TryGetMoney(FmClubLayout.LightFinance, "wageBudget", out _).Should().BeFalse();
        FmClubLayout.TryGetMoney(FmClubLayout.LightFinance, "balance", out var balance).Should().BeTrue();
        balance.Offset.Should().Be(0x14);
    }

    [Fact]
    public void Unknown_marker_exposes_no_money()
    {
        FmClubLayout.MoneyFields(0).Should().BeEmpty();
        FmClubLayout.IsKnown(0xCE48).Should().BeTrue();
        FmClubLayout.IsFull(0xCE48).Should().BeFalse();
        FmClubLayout.IsFull(0xD2E8).Should().BeTrue();
    }

    [Fact]
    public void Corporate_facilities_belong_to_the_full_finance_block()
    {
        FmClubLayout.TryGetFacility(FmClubLayout.FullFinance, "corporate", out var corporate).Should().BeTrue();
        corporate.OnFinance.Should().BeTrue();
        corporate.Offset.Should().Be(0x8B5);
        FmClubLayout.TryGetFacility(FmClubLayout.LightFinance, "corporate", out _).Should().BeFalse();
        FmClubLayout.TryGetFacility(FmClubLayout.LightFinance, "training", out var training).Should().BeTrue();
        training.Offset.Should().Be(0x118);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(20, true)]
    [InlineData(0, false)]
    [InlineData(21, false)]
    public void Facility_rating_is_only_the_measured_1_to_20_band(int value, bool visible)
    {
        FmClubLayout.IsFacility(value).Should().Be(visible);
    }

    [Fact]
    public void Transfer_mirrors_update_only_when_they_still_hold_the_old_budget()
    {
        var copies = FmClubLayout.MirrorsHolding(9_900_000, new Dictionary<int, int>
        {
            [0x7D0] = 9_900_000,
            [0x7DC] = 1_000
        });
        copies.Should().Equal(0x7D0);
        var act = () => FmClubLayout.RequireMoney(2_000_000_001);
        act.Should().Throw<ArgumentOutOfRangeException>();
        var reputation = () => FmClubLayout.RequireReputation(10_001);
        reputation.Should().Throw<ArgumentOutOfRangeException>();
        var facility = () => FmClubLayout.RequireFacility(0);
        facility.Should().Throw<ArgumentOutOfRangeException>();
    }
}
