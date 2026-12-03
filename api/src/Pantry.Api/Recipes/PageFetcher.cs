using System.Net;
using System.Net.Sockets;

namespace Pantry.Api.Recipes;

/// <summary>Opens web pages the user links to. Never anything inside our own network.</summary>
public class PageFetcher(HttpClient http)
{
    public async Task<string> GetAsync(Uri url, CancellationToken ct)
    {
        // Redirects are followed here, because .NET won't go from https to http and some recipe sites do.
        for (var hop = 0; hop < 6; hop++)
        {
            using var response = await http.GetAsync(url, ct);
            if ((int)response.StatusCode is < 300 or >= 400 || response.Headers.Location is not { } next)
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(ct);
            }
            url = new Uri(url, next);
            if (url.Scheme is not ("http" or "https")) break;
        }
        throw new HttpRequestException("Too many redirects.");
    }

    public static void Configure(HttpClient http)
    {
        http.Timeout = TimeSpan.FromSeconds(20);
        http.MaxResponseContentBufferSize = 5 * 1024 * 1024;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; Pantry/1.0)");
    }

    // Checked when connecting, so redirects and names that point inside are caught too.
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.All,
        UseProxy = false,
        AllowAutoRedirect = false,
        ConnectCallback = async (context, ct) =>
        {
            var address = (await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct)).FirstOrDefault(IsPublic)
                          ?? throw new HttpRequestException("That address isn't on the public internet.");
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(address, context.DnsEndPoint.Port, ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6Multicast
            || address.Equals(IPAddress.IPv6Any)) return false;
        if (address.AddressFamily != AddressFamily.InterNetwork) return true;
        return address.GetAddressBytes() switch
        {
            [0 or 10 or 127, ..] or [192, 168, ..] or [169, 254, ..] or [>= 224, ..] => false,
            [172, >= 16 and <= 31, ..] or [100, >= 64 and <= 127, ..] => false,
            _ => true,
        };
    }
}
