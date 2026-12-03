namespace Pantry.Api.Receipts;

public enum ReceiptStatus { Uploaded, Parsing, ParseFailed, NeedsReview, Ready, Duplicate, Committed }

public class Receipt
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public string? Store { get; set; }
    public DateTimeOffset? PurchasedAt { get; set; }
    public decimal? Total { get; set; }
    public required string ImagePath { get; init; }
    public required string MediaType { get; init; }

    /// <summary>SHA-256 of the uploaded file. The same file cannot be uploaded twice.</summary>
    public required string ContentHash { get; init; }

    /// <summary>What the phone read from the picture. Removed after use, because it holds card details.</summary>
    public string? Text { get; set; }

    public ReceiptStatus Status { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset UploadedAt { get; init; }
    public List<ReceiptLine> Lines { get; } = [];
}
