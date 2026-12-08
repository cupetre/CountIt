namespace Pantry.Api.Feedback;

public enum FeedbackKind { Bug, Idea, Other }

/// <summary>Something a tester ran into or would like. The owner reads them and ticks them off once handled.</summary>
public class FeedbackNote
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public FeedbackKind Kind { get; init; }
    public required string Text { get; init; }

    /// <summary>The app page they were on, which often says where the problem is.</summary>
    public string? Page { get; init; }

    public DateTimeOffset SentAt { get; init; }
    public bool Done { get; set; }
}
