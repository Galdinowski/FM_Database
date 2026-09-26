using FmMarketUpdater.Core.Infrastructure.FmMemory;

namespace FmMarketUpdater.Core.Tests;

public class FmPlayerLayoutTests
{
    const ulong Person = 0x1_0000_0000;

    [Fact]
    public void Scaled_attributes_match_the_live_mbappe_sample()
    {
        FmPlayerLayout.ShowScaled(90).Should().Be(18);
        FmPlayerLayout.ShowScaled(95).Should().Be(19);
        FmPlayerLayout.ShowScaled(100).Should().Be(20);
        FmPlayerLayout.ShowScaled(54).Should().Be(11);
        FmPlayerLayout.ShowScaled(1).Should().Be(1);
        FmPlayerLayout.StoreScaled(18).Should().Be(90);
        FmPlayerLayout.StoreScaled(20).Should().Be(100);
        FmPlayerLayout.StoreScaled(1).Should().Be(5);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void StoreScaled_rejects_values_outside_1_to_20(int shown)
    {
        var act = () => FmPlayerLayout.StoreScaled(shown);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Contract_day_181_of_2029_is_30_june_and_keeps_flag_bits()
    {
        FmPlayerLayout.DecodeContract(181, 2029).Should().Be(new DateOnly(2029, 6, 30));
        FmPlayerLayout.EncodeDay(0xA000 | 181, new DateOnly(2029, 6, 30)).Should().Be((ushort)(0xA000 | 181));
        FmPlayerLayout.DecodeContract(2, 1900).Should().BeNull();
    }

    [Fact]
    public void Finishing_sits_in_the_attribute_block_and_ambition_does_not()
    {
        var finishing = FmPlayerLayout.Fields.Single(field => field.Id == "finishing");
        var ambition = FmPlayerLayout.Fields.Single(field => field.Id == "ambition");
        FmPlayerLayout.Address(Person, FmPlayerLayout.PlayerDynamic, finishing)
            .Should().Be(Person - 0x127);
        FmPlayerLayout.Address(Person, FmPlayerLayout.PlayerStaffDynamic, finishing)
            .Should().Be(Person - 0x127 - 0xF8);
        FmPlayerLayout.Address(Person, FmPlayerLayout.PlayerStaffDynamic, ambition)
            .Should().Be(Person + 0x71);
        FmPlayerLayout.AbilityAddress(Person, FmPlayerLayout.PlayerDynamic, potential: false)
            .Should().Be(Person - 0x24);
    }

    [Fact]
    public void Catalog_covers_every_measured_attribute_offset_once()
    {
        FmPlayerLayout.Fields.Select(field => field.Id).Should().OnlyHaveUniqueItems();
        var scaled = FmPlayerLayout.Fields.Where(field => field.Kind == FmPlayerLayout.ValueKind.Scaled).Select(field => field.Offset);
        scaled.Should().BeEquivalentTo(Enumerable.Range(0x39, 0x6E - 0x39 + 1));
        FmPlayerLayout.Fields.Count(field => field.Kind == FmPlayerLayout.ValueKind.Position).Should().Be(14);
        FmPlayerLayout.Fields.Count(field => field.Kind == FmPlayerLayout.ValueKind.Personality).Should().Be(8);
        FmPlayerLayout.AnnualWage(496918).Should().Be(496918L * 52);
        FmPlayerLayout.MoveAbility(195, -2).Should().Be(193);
        FmPlayerLayout.MoveAbility(195, 2).Should().Be(197);
        FmPlayerLayout.MoveAbility(1, -5).Should().Be(1);
        FmPlayerLayout.TeamSlots.Select(slot => (slot.OnRegistration, slot.Offset))
            .Should().Equal((false, -0x158), (false, -0x150), (true, 0x10), (true, 0x18));
    }
}
