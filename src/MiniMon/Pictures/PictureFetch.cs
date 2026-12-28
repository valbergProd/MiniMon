using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace MiniMon;

/// <summary>Gets answers and picture files from the internet, within limits: only https, no cookies, nothing from the home network, not too large, not for too long.</summary>
internal sealed class PictureFetch : IDisposable
{
    /// <summary>What went wrong, in words for the user.</summary>
    public sealed class Failed(string message, HttpStatusCode? code = null, string said = "") : Exception(message)
    {
        public HttpStatusCode? Code => code;
        /// <summary>The start of what the server answered instead.</summary>
        public string Said => said;
    }

    private const int MostRedirects = 5;
    private readonly HttpClient _client;

    /// <summary>For the tests: their own server on this PC answers instead of the internet.</summary>
    internal static Func<Uri, Uri>? Reroute { get; set; }

    /// <summary>How long one file may take.</summary>
    internal static TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(30);

    public PictureFetch()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(10), MaxResponseHeadersLength = 64, ConnectCallback = Connect,
        };
        _client = new HttpClient(handler) { Timeout = Patience };
        // Wikimedia asks for a page about the program.
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MiniMon", (typeof(PictureFetch).Assembly.GetName().Version ?? new Version(2, 0)).ToString(3)));
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://github.com/valbergProd/MiniMon)"));
    }

    public void Dispose() => _client.Dispose();

    public byte[] Get(string address, string accept, int most)
    {
        try
        {
            return GetAsync(address, accept, most).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or SocketException or UriFormatException or InvalidOperationException or InvalidDataException)
        {
            throw new Failed(e is OperationCanceledException ? "no answer in time" : e is InvalidDataException ? "an answer that can't be read" : e.InnerException is Failed inner ? inner.Message : "no connection");
        }
    }

    private async Task<byte[]> GetAsync(string address, string accept, int most)
    {
        var at = new Uri(address);
        for (int hops = 0; ; hops++)
        {
            if (at.Scheme != Uri.UriSchemeHttps || hops > MostRedirects)
                throw new Failed("an address that MiniMon doesn't fetch from");
            using var request = new HttpRequestMessage(HttpMethod.Get, Reroute?.Invoke(at) ?? at);
            request.Headers.Accept.ParseAdd(accept);
            using var answer = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if ((int)answer.StatusCode is >= 300 and < 400 && answer.Headers.Location is Uri next)
            {
                at = new Uri(at, next);
                continue;
            }
            if (!answer.IsSuccessStatusCode)
                throw new Failed($"the server said {(int)answer.StatusCode}", answer.StatusCode, Encoding.UTF8.GetString((await Read(answer, 2000).ConfigureAwait(false)).Start));
            if (answer.Content.Headers.ContentLength > most || await Read(answer, most).ConfigureAwait(false) is not (var all, true))
                throw new Failed("too large");
            return all;
        }
    }

    /// <summary>What was answered, up to this many bytes, and whether that's all. A server could go on forever, so it doesn't get forever either.</summary>
    private static async Task<(byte[] Start, bool All)> Read(HttpResponseMessage answer, int most)
    {
        using var limit = new CancellationTokenSource(Patience);
        await using var from = await answer.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
        using var to = new MemoryStream();
        var part = new byte[1 << 16];
        for (int n; (n = await from.ReadAsync(part, limit.Token).ConfigureAwait(false)) > 0;)
        {
            if (to.Length + n > most)
            {
                to.Write(part, 0, (int)(most - to.Length));
                return (to.ToArray(), false);
            }
            to.Write(part, 0, n);
        }
        return (to.ToArray(), true);
    }

    /// <summary>Connects as usual, but not to a device at home: an address from a database could lead there.</summary>
    private async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken cancel)
    {
        var end = context.DnsEndPoint;
        var addresses = await Dns.GetHostAddressesAsync(end.Host, cancel).ConfigureAwait(false);
        bool direct = string.Equals(end.Host, context.InitialRequestMessage.RequestUri?.IdnHost, StringComparison.OrdinalIgnoreCase); // else it's the proxy this PC uses
        if (direct && Reroute is null)
            addresses = addresses.Where(IsPublic).ToArray();
        if (addresses.Length == 0)
            throw new Failed("an address that MiniMon doesn't fetch from");
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, end.Port, cancel).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    internal static bool IsPublic(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6)
            a = a.MapToIPv4();
        var b = a.GetAddressBytes();
        return a.AddressFamily == AddressFamily.InterNetwork
            ? !(b[0] is 0 or 10 or 127 or >= 224 || b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 100 && b[1] is >= 64 and < 128 || b[0] == 198 && b[1] is 18 or 19)
            : !(IPAddress.IsLoopback(a) || a.Equals(IPAddress.IPv6Any) || a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || a.IsIPv6UniqueLocal);
    }
}
