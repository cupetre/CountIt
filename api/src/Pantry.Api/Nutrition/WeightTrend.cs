namespace Pantry.Api.Tracking;

public record AdjustmentSuggestion(int KcalDelta, string Reason);

public static class WeightTrend
{
    /// <summary>
    /// This week's average weight minus last week's. Daily weight swings with water and salt, so only averages count.
    /// Null until each week has at least 4 weigh-ins.
    /// </summary>
    public static decimal? WeeklyChangeKg(IReadOnlyList<BodyMetric> metrics, DateOnly today)
    {
        decimal? Average(int fromDaysAgo, int toDaysAgo)
        {
            var week = metrics.Where(m => m.LocalDate >= today.AddDays(-fromDaysAgo) && m.LocalDate <= today.AddDays(-toDaysAgo)).ToList();
            return week.Count >= 4 ? week.Average(m => m.WeightKg) : null;
        }
        return Average(6, 0) - Average(13, 7) is { } change ? decimal.Round(change, 2) : null;
    }
}

public static class TargetsAdjuster
{
    /// <summary>A change of 150 kcal when the weekly trend is outside the goal's range. At most every 14 days.</summary>
    public static AdjustmentSuggestion? Suggest(Goal goal, decimal weightKg, decimal? weeklyChangeKg, DateOnly lastTargetsChange, DateOnly today)
    {
        if (weeklyChangeKg is not { } change || today.DayNumber - lastTargetsChange.DayNumber < 14) return null;

        // Healthy weekly change as a share of body weight.
        var (low, high) = goal switch
        {
            Goal.Cut => (-0.010m, -0.005m),
            Goal.LeanBulk => (0.0025m, 0.005m),
            _ => (-0.0025m, 0.0025m),
        };
        string Kg(decimal kg) => $"{Math.Abs(kg):0.0#} kg";
        var direction = change < 0 ? "losing" : "gaining";
        if (change > high * weightKg)
            return new(-150, $"You're {direction} {Kg(change)} a week. For your goal that should be {Range(low, high)}, so eat a little less.");
        if (change < low * weightKg)
            return new(150, $"You're {direction} {Kg(change)} a week. For your goal that should be {Range(low, high)}, so eat a little more.");
        return null;

        string Range(decimal a, decimal b) =>
            goal == Goal.Maintain ? $"within {Kg(b * weightKg)} either way"
            : $"{(goal == Goal.Cut ? "losing" : "gaining")} {Kg(Math.Min(Math.Abs(a), Math.Abs(b)) * weightKg)} to {Kg(Math.Max(Math.Abs(a), Math.Abs(b)) * weightKg)}";
    }
}
