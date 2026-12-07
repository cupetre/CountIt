using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class TargetsCalculatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static Profile Person(Goal goal, int trainingDays, Sex sex = Sex.Male) => new()
    {
        Sex = sex, BirthDate = Today.AddYears(-25), HeightCm = 180, Activity = ActivityLevel.Moderate, Goal = goal,
        TrainingDays = [.. Enum.GetValues<DayOfWeek>().Take(trainingDays)],
    };

    // Male, 25, 180 cm, 80 kg, moderately active, 4 training days:
    // resting 800 + 1125 - 125 + 5 = 1805, daily 1805 × 1.55 = 2797.75, so 2798 on average.
    // Protein 1.8 × 80 = 144 g. Fat the larger of 64 g and 2798 × 25% ÷ 9 = 77.7 g, so 78 g.
    [Fact]
    public void Maintain_male_average_matches_hand_calc()
    {
        var t = TargetsCalculator.Calculate(Person(Goal.Maintain, 4), 80m, Today);
        Assert.Equal(2948, t.TrainingDay.Kcal);           // 2798 + 150
        Assert.Equal(2598, t.RestDay.Kcal);               // 2798 - 150 × 4 ÷ 3
        Assert.Equal((144, 144), (t.TrainingDay.ProteinG, t.RestDay.ProteinG));
        Assert.Equal((78, 78), (t.TrainingDay.FatG, t.RestDay.FatG));
        Assert.Equal((418, 330), (t.TrainingDay.CarbsG, t.RestDay.CarbsG)); // the rest of the calories, 4 kcal per gram
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void Weekly_total_is_preserved(int trainingDays)
    {
        var t = TargetsCalculator.Calculate(Person(Goal.Maintain, trainingDays), 80m, Today);
        var week = trainingDays * t.TrainingDay.Kcal + (7 - trainingDays) * t.RestDay.Kcal;
        Assert.InRange(week, 7 * 2798 - 7, 7 * 2798 + 7);
    }

    [Fact]
    public void Cut_uses_2_2_g_per_kg_and_minus_400()
    {
        var t = TargetsCalculator.Calculate(Person(Goal.Cut, 0), 80m, Today);
        Assert.Equal((2398, 176), (t.RestDay.Kcal, t.RestDay.ProteinG));
    }

    [Fact]
    public void Lean_bulk_adds_250() => Assert.Equal(3048, TargetsCalculator.Calculate(Person(Goal.LeanBulk, 0), 80m, Today).RestDay.Kcal);

    [Fact]
    public void Female_uses_minus_161() =>
        // (800 + 1125 - 125 - 161) × 1.55 = 2540.45
        Assert.Equal(2540, TargetsCalculator.Calculate(Person(Goal.Maintain, 0, Sex.Female), 80m, Today).RestDay.Kcal);

    [Fact]
    public void Zero_training_days_has_no_shift()
    {
        var t = TargetsCalculator.Calculate(Person(Goal.Maintain, 0), 80m, Today);
        Assert.Equal(t.TrainingDay, t.RestDay);
    }

    [Fact]
    public void Training_every_day_keeps_the_average() =>
        // There are no rest days to take the extra 150 kcal from, so the week would be too high.
        Assert.Equal(2798, TargetsCalculator.Calculate(Person(Goal.Maintain, 7), 80m, Today).TrainingDay.Kcal);
}
