namespace Pantry.Api.Tracking;

public enum Sex { Male, Female }

public enum ActivityLevel { Sedentary, Light, Moderate, Very, Extra }

public enum Goal { Cut, Maintain, LeanBulk }

/// <summary>How many days a week you train, roughly. Which days is up to you: you mark them as they happen.</summary>
public enum GymFrequency { LessThan3, About3, FiveOrMore }

public static class GymFrequencies
{
    /// <summary>The days a week the targets are spread over.</summary>
    public static int DaysPerWeek(this GymFrequency f) => f switch
    {
        GymFrequency.LessThan3 => 2, GymFrequency.About3 => 3, _ => 5,
    };
}

public class Profile
{
    public Guid UserId { get; init; }
    public Sex Sex { get; set; }
    public DateOnly BirthDate { get; set; }
    public decimal HeightCm { get; set; }
    public ActivityLevel Activity { get; set; }
    public Goal Goal { get; set; }
    public GymFrequency GymFrequency { get; set; } = GymFrequency.About3;
}

/// <summary>A day you went to the gym. That day gets the training-day targets, every other day the rest-day ones.</summary>
public class TrainingDay
{
    public Guid UserId { get; init; }
    public DateOnly LocalDate { get; init; }
}

public enum TargetsSource { Calculated, AutoAdjusted, Manual }

public record MacroTargets(int Kcal, int ProteinG, int CarbsG, int FatG);

public record DailyTargets(MacroTargets TrainingDay, MacroTargets RestDay);

/// <summary>Targets from ValidFrom on, until a newer set starts.</summary>
public class TargetsSet
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public DateOnly ValidFrom { get; set; }
    public required MacroTargets TrainingDay { get; set; }
    public required MacroTargets RestDay { get; set; }
    public TargetsSource Source { get; set; }
}

/// <summary>One weight a day. Weighing again the same day replaces it.</summary>
public class BodyMetric
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public DateOnly LocalDate { get; init; }
    public decimal WeightKg { get; set; }
}
