namespace Pantry.Api.Receipts;

public interface IImageStore
{
    Task<string> SaveAsync(Guid userId, byte[] data, string ext, CancellationToken ct);
    Task<byte[]> ReadAsync(string path, CancellationToken ct);
    Task DeleteAsync(string path, CancellationToken ct);
}

public class FileImageStore(IConfiguration config) : IImageStore
{
    private readonly string _root = Path.GetFullPath(
        config["Storage:ReceiptsPath"] ?? Path.Combine(Path.GetTempPath(), "pantry-receipts"));

    public async Task<string> SaveAsync(Guid userId, byte[] data, string ext, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.Combine(_root, userId.ToString()));
        var path = Path.Combine(userId.ToString(), $"{Guid.CreateVersion7()}{ext}");
        await File.WriteAllBytesAsync(Path.Combine(_root, path), data, ct);
        return path;
    }

    public Task<byte[]> ReadAsync(string path, CancellationToken ct) => File.ReadAllBytesAsync(Path.Combine(_root, path), ct);

    public Task DeleteAsync(string path, CancellationToken ct)
    {
        File.Delete(Path.Combine(_root, path));
        return Task.CompletedTask;
    }
}
