using FmMarketUpdater.Core.Infrastructure.FmMemory;

namespace FmMarketUpdater.Core.Tests;

public class FmProfileLayoutTests
{
    [Fact]
    public void Foot_choice_follows_the_stronger_foot_and_ignores_noise()
    {
        var rows = new List<FmProfileLayout.FootObservation>();
        AddFoot(rows, offset: 4, value: 0, left: 20, right: 90, count: 40);
        AddFoot(rows, offset: 4, value: 1, left: 90, right: 20, count: 40);
        AddFoot(rows, offset: 9, value: 0, left: 50, right: 50, count: 40);
        AddFoot(rows, offset: 9, value: 1, left: 55, right: 45, count: 40);

        var choice = FmProfileLayout.ChooseFoot(rows);

        choice.Should().NotBeNull();
        choice!.Offset.Should().Be(4);
        choice.Options.Should().Contain(option => option.Value == 0 && option.Label == "Só o direito");
        choice.Options.Should().Contain(option => option.Value == 1 && option.Label == "Só o esquerdo");
    }

    [Fact]
    public void Playing_time_maps_lower_values_to_higher_status_when_ability_falls()
    {
        var rows = new List<FmProfileLayout.AbilityByte>();
        AddAbility(rows, offset: 0x60, value: 1, ability: 170, count: 12);
        AddAbility(rows, offset: 0x60, value: 2, ability: 150, count: 20);
        AddAbility(rows, offset: 0x60, value: 3, ability: 130, count: 40);
        AddAbility(rows, offset: 0x60, value: 4, ability: 110, count: 40);
        AddAbility(rows, offset: 0x60, value: 5, ability: 90, count: 24);
        AddAbility(rows, offset: 0x60, value: 6, ability: 70, count: 16);
        AddAbility(rows, offset: 0x62, value: 1, ability: 100, count: 30);
        AddAbility(rows, offset: 0x62, value: 2, ability: 100, count: 30);
        AddAbility(rows, offset: 0x62, value: 3, ability: 100, count: 30);
        AddAbility(rows, offset: 0x62, value: 4, ability: 100, count: 30);

        var choice = FmProfileLayout.ChoosePlayingTime(rows);

        choice.Should().NotBeNull();
        choice!.Offset.Should().Be(0x60);
        choice.Options.Should().Contain(option => option.Value == 1 && option.Label == "Estrela");
        choice.Options.Should().Contain(option => option.Value == 4 && option.Label == "Elenco");
        choice.Options.Should().Contain(option => option.Value == 6 && option.Label == "Jovem promessa");
    }

    [Fact]
    public void Playing_time_keeps_a_middle_zero_as_unset()
    {
        var rows = new List<FmProfileLayout.AbilityByte>();
        AddAbility(rows, offset: 0x60, value: 0, ability: 105, count: 20);
        AddAbility(rows, offset: 0x60, value: 1, ability: 170, count: 12);
        AddAbility(rows, offset: 0x60, value: 2, ability: 145, count: 24);
        AddAbility(rows, offset: 0x60, value: 3, ability: 120, count: 40);
        AddAbility(rows, offset: 0x60, value: 4, ability: 90, count: 30);

        var choice = FmProfileLayout.ChoosePlayingTime(rows);

        choice.Should().NotBeNull();
        choice!.Options.Should().Contain(option => option.Value == 0 && option.Label == "Não definido");
        choice.Options.Should().Contain(option => option.Value == 1 && option.Label == "Estrela");
    }

    [Fact]
    public void Fixed_playing_time_uses_the_contract_byte_measured_on_the_open_database()
    {
        var rows = new List<FmProfileLayout.AbilityByte>();
        AddAbility(rows, offset: FmProfileLayout.PlayingTimeOffset, value: 1, ability: 150, count: 30);
        AddAbility(rows, offset: FmProfileLayout.PlayingTimeOffset, value: 2, ability: 120, count: 30);
        AddAbility(rows, offset: FmProfileLayout.PlayingTimeOffset, value: 3, ability: 100, count: 40);
        AddAbility(rows, offset: FmProfileLayout.PlayingTimeOffset, value: 15, ability: 110, count: 12);
        AddAbility(rows, offset: 0x60, value: 1, ability: 180, count: 40);
        AddAbility(rows, offset: 0x60, value: 2, ability: 90, count: 40);

        var choice = FmProfileLayout.ChooseFixedPlayingTime(rows);

        choice.Should().NotBeNull();
        choice!.Offset.Should().Be(FmProfileLayout.PlayingTimeOffset);
        choice.Options.Should().Contain(option => option.Value == 1 && option.Label == "Estrela");
        choice.Options.Should().Contain(option => option.Value == 3 && option.Label == "Titular");
        choice.Options.Should().Contain(option => option.Value == 15 && option.Label == "Goleiro titular");
    }

    [Fact]
    public void Loan_move_keeps_the_parent_contract_team()
    {
        const ulong playing = 0x20000;
        const ulong parent = 0x30000;

        FmLoanLayout.RetargetOnLoan(onRegistration: false, playing, playing).Should().BeTrue();
        FmLoanLayout.RetargetOnLoan(onRegistration: true, parent, playing).Should().BeFalse();
        FmLoanLayout.RetargetOnLoan(onRegistration: false, parent, playing).Should().BeFalse();
        FmLoanLayout.RetargetOnTransfer(parent, playing, parent).Should().BeTrue();
        FmLoanLayout.RetargetOnTransfer(playing, playing, parent).Should().BeTrue();
        FmLoanLayout.IsLoan("loan").Should().BeTrue();
        FmLoanLayout.IsLoan("transfer").Should().BeFalse();
    }

    [Fact]
    public void Contract_type_requires_full_time_above_youth_and_rejects_a_wide_scale()
    {
        var rows = new List<FmProfileLayout.AbilityByte>();
        AddAbility(rows, offset: 0x64, value: 1, ability: 140, count: 60);
        AddAbility(rows, offset: 0x64, value: 3, ability: 70, count: 40);
        AddAbility(rows, offset: 0x66, value: 1, ability: 160, count: 20);
        AddAbility(rows, offset: 0x66, value: 3, ability: 130, count: 20);
        AddAbility(rows, offset: 0x66, value: 6, ability: 80, count: 20);
        AddAbility(rows, offset: 0x66, value: 8, ability: 40, count: 40);

        var choice = FmProfileLayout.ChooseContractType(rows, exceptOffset: null);

        choice.Should().NotBeNull();
        choice!.Offset.Should().Be(0x64);
        choice.Options.Should().Contain(option => option.Value == 1 && option.Label == "Tempo integral");
        choice.Options.Should().Contain(option => option.Value == 3 && option.Label == "Juvenil");
    }

    [Fact]
    public void Squad_number_accepts_shirt_range_and_rejects_a_flag()
    {
        var shirts = Enumerable.Range(0, 120).Select(index => index % 30).ToList();
        FmProfileLayout.SquadNumberHolds(shirts).Should().BeTrue();
        FmProfileLayout.SquadNumberHolds(Enumerable.Repeat(1, 120).ToList()).Should().BeFalse();
        FmProfileLayout.SquadNumberHolds(Enumerable.Range(0, 120).Select(index => index + 50).ToList()).Should().BeFalse();
    }

    [Fact]
    public void Trait_choice_prefers_the_long_shared_phrases()
    {
        var scores = new[]
        {
            new FmProfileLayout.TraitScore(0xB0, 0x20, 40, 36, 30, 8, 2.4, 28),
            new FmProfileLayout.TraitScore(0x68, 0x18, 40, 36, 20, 12, 1.1, 8)
        };

        var choice = FmProfileLayout.ChooseTrait(scores);

        choice.Should().NotBeNull();
        choice!.Offset.Should().Be(0xB0);
        choice.NameOffset.Should().Be(0x20);
        choice.CanAdd.Should().BeTrue();
    }

    [Fact]
    public void Injury_clear_accepts_a_short_pointer_span_only()
    {
        FmProfileLayout.TryPlanInjuryClear(0x20000, 0x20010, FmProfileLayout.MaxInjuries, out int count).Should().BeTrue();
        count.Should().Be(2);
        FmProfileLayout.TryPlanInjuryClear(0x20000, 0x20000, FmProfileLayout.MaxInjuries, out _).Should().BeFalse();
        FmProfileLayout.TryPlanInjuryClear(0x20010, 0x20000, FmProfileLayout.MaxInjuries, out _).Should().BeFalse();
        FmProfileLayout.TryPlanInjuryClear(0x20000, 0x20000 + 8UL * 9, FmProfileLayout.MaxInjuries, out _).Should().BeFalse();
    }

    [Fact]
    public void Trait_plan_keeps_order_removes_and_appends_inside_capacity()
    {
        FmProfileLayout.PlanTraitIds([10, 20, 30], [30, 10], canAdd: false, capacity: 4)
            .Should().Equal(10UL, 30UL);
        FmProfileLayout.PlanTraitIds([10, 20], [10, 40], canAdd: true, capacity: 4)
            .Should().Equal(10UL, 40UL);
        var blocked = () => FmProfileLayout.PlanTraitIds([10], [10, 40], canAdd: false, capacity: 4);
        blocked.Should().Throw<ArgumentException>();
        var full = () => FmProfileLayout.PlanTraitIds([10, 20], [10, 20, 30], canAdd: true, capacity: 2);
        full.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("Tenta passes em profundidade", true)]
    [InlineData("Brazil", false)]
    [InlineData("", false)]
    public void Trait_phrase_needs_a_real_description(string text, bool expected)
    {
        FmProfileLayout.IsTraitPhrase(text).Should().Be(expected);
    }

    static void AddFoot(List<FmProfileLayout.FootObservation> rows, int offset, byte value, int left, int right, int count)
    {
        for (int index = 0; index < count; index++)
            rows.Add(new FmProfileLayout.FootObservation(offset, value, left, right));
    }

    static void AddAbility(List<FmProfileLayout.AbilityByte> rows, int offset, byte value, int ability, int count)
    {
        for (int index = 0; index < count; index++)
            rows.Add(new FmProfileLayout.AbilityByte(offset, value, ability));
    }
}
