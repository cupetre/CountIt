namespace Pantry.Api.Tracking;

public enum Sex { Male, Female }

public enum ActivityLevel { Sedentary, Light, Moderate, Very, Extra }

public enum Goal { Cut, Maintain, LeanBulk }

public class Profile
{
    public Guid UserId { get; init; }
    public Sex Sex { get; set; }
    public DateOnly BirthDate { get; set; }
    public decimal HeightCm { get; set; }
    public ActivityLevel Activity { get; set; }
    public Goal Goal { get; set; }
    public List<DayOfWeek> TrainingDays { get; set; } = [];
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
