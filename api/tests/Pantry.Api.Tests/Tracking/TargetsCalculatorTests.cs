using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class TargetsCalculatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static Profile Person(Goal goal, GymFrequency gym = GymFrequency.About3, Sex sex = Sex.Male) => new()
    {
        Sex = sex, BirthDate = Today.AddYears(-25), HeightCm = 180, Activity = ActivityLevel.Moderate, Goal = goal, GymFrequency = gym,
    };

    // Male, 25, 180 cm, 80 kg, moderately active, about 3 gym days a week:
    // resting 800 + 1125 - 125 + 5 = 1805, daily 1805 × 1.55 = 2797.75, so 2798 on average.
    // Protein 1.8 × 80 = 144 g. Fat the larger of 64 g and 2798 × 25% ÷ 9 = 77.7 g, so 78 g.
    [Fact]
    public void Maintain_male_average_matches_hand_calc()
    {
        var t = TargetsCalculator.Calculate(Person(Goal.Maintain), 80m, Today);
        Assert.Equal(2948, t.TrainingDay.Kcal);           // 2798 + 150
        Assert.Equal(2686, t.RestDay.Kcal);               // 2798 - 150 × 3 ÷ 4
        Assert.Equal((144, 144), (t.TrainingDay.ProteinG, t.RestDay.ProteinG));
        Assert.Equal((78, 78), (t.TrainingDay.FatG, t.RestDay.FatG));
        Assert.Equal((418, 352), (t.TrainingDay.CarbsG, t.RestDay.CarbsG)); // the rest of the calories, 4 kcal per gram
    }

    [Theory]
    [InlineData(GymFrequency.LessThan3, 2)]
    [InlineData(GymFrequency.About3, 3)]
    [InlineData(GymFrequency.FiveOrMore, 5)]
    public void Weekly_total_is_preserved(GymFrequency gym, int days)
    {
        var t = TargetsCalculator.Calculate(Person(Goal.Maintain, gym), 80m, Today);
        var week = days * t.TrainingDay.Kcal + (7 - days) * t.RestDay.Kcal;
        Assert.InRange(week, 7 * 2798 - 7, 7 * 2798 + 7);
    }

    [Fact]
    public void Cut_uses_2_2_g_per_kg_and_minus_400()
    {
        var t = TargetsCalculator.Calculate(Person(Goal.Cut), 80m, Today);
        Assert.Equal((2548, 176), (t.TrainingDay.Kcal, t.TrainingDay.ProteinG)); // 2398 on average
    }

    [Fact]
    public void Lean_bulk_adds_250() => Assert.Equal(3198, TargetsCalculator.Calculate(Person(Goal.LeanBulk), 80m, Today).TrainingDay.Kcal);

    [Fact]
    public void Female_uses_minus_161() =>
        // (800 + 1125 - 125 - 161) × 1.55 = 2540.45, plus 150 on a gym day
        Assert.Equal(2690, TargetsCalculator.Calculate(Person(Goal.Maintain, sex: Sex.Female), 80m, Today).TrainingDay.Kcal);
}