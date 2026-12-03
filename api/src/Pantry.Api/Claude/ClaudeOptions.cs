namespace Pantry.Api.Claude;

public class ClaudeOptions
{
    public string ApiKey { get; set; } = "";
    public string ReceiptModel { get; set; } = "claude-sonnet-5-5";
    public string TextModel { get; set; } = "claude-haiku-5-5";
    public double[] RetryDelaysSeconds { get; set; } = [2, 6];
}
