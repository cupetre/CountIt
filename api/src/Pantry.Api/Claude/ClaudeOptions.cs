namespace Pantry.Api.Claude;

public class ClaudeOptions
{
    public string ApiKey { get; set; } = "";
    public string ReceiptModel { get; set; } = "claude-sonnet-5-5";
    public string TextModel { get; set; } = "claude-haiku-5-5";
    public double[] RetryDelaysSeconds { get; set; } = [2, 6];

    /// <summary>AI readings (receipts and recipes) each person gets a day. 0 means no limit.</summary>
    public int DailyLimitPerPerson { get; set; } = 20;
}
