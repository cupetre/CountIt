namespace Pantry.Api.Tracking;

/// <summary>General sports-nutrition starting points, not medical advice.</summary>
public static class TargetsCalculator
{
    public static DailyTargets Calculate(Profile p, decimal weightKg, DateOnly today)
    {
        var age = today.Year - p.BirthDate.Year - (today < p.BirthDate.AddYears(today.Year - p.BirthDate.Year) ? 1 : 0);
        // Mifflin-St Jeor resting energy.
        var resting = 10 * weightKg + 6.25m * p.HeightCm - 5 * age + (p.Sex == Sex.Male ? 5 : -161);
        var activity = p.Activity switch
        {
            ActivityLevel.Sedentary => 1.2m, ActivityLevel.Light => 1.375m, ActivityLevel.Moderate => 1.55m,
            ActivityLevel.Very => 1.725m, _ => 1.9m,
        };
        var goal = p.Goal switch { Goal.Cut => -400, Goal.LeanBulk => 250, _ => 0 };
        var average = Round(resting * activity + goal);

        // Protein and fat stay the same every day. Only carbs move: +150 kcal on training days, and the rest days
        // give the same amount back, so the week adds up to seven average days.
        var protein = Round(weightKg * (p.Goal == Goal.Cut ? 2.2m : 1.8m));
        var fat = Round(Math.Max(0.8m * weightKg, average * 0.25m / 9));
        var training = p.TrainingDays.Distinct().Count();
        var (trainingKcal, restKcal) = training is 0 or 7
            ? (average, average)
            : (average + 150, Round(average - 150m * training / (7 - training)));

        MacroTargets Day(int kcal) => new(kcal, protein, Round((kcal - 4m * protein - 9m * fat) / 4), fat);
        return new(Day(trainingKcal), Day(restKcal));
    }

    private static int Round(decimal value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
