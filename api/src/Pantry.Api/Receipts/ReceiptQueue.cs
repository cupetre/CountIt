using System.Threading.Channels;

namespace Pantry.Api.Receipts;

/// <summary>Receipts waiting to be read. Lives in memory; the worker refills it from the database on startup.</summary>
public class ReceiptQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();

    public void Enqueue(Guid receiptId) => _channel.Writer.TryWrite(receiptId);
    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
