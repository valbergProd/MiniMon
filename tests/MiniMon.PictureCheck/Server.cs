using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MiniMon;

namespace PictureCheck;

/// <summary>Answers instead of the internet: as the database does, and with drawn pictures as the shops do.</summary>
internal sealed class Server : IDisposable
{
    private readonly HttpListener _listener = new();

    public int Port { get; }

    /// <summary>What it was asked for since the last search began.</summary>
    public List<string> Asked { get; } = new();

    public Server()
    {
        using (var free = new TcpListener(IPAddress.Loopback, 0))
        {
            free.Start();
            Port = ((IPEndPoint)free.LocalEndpoint).Port;
        }
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        _listener.Start();
        new Thread(Serve) { IsBackground = true }.Start();
        Environment.SetEnvironmentVariable("PICTURECHECK_PORT", Port.ToString());
        Use(Port);
    }

    /// <summary>From now on, this process asks it and nobody else.</summary>
    public static void Use(int port) => PictureFetch.Reroute = u => new Uri($"http://127.0.0.1:{port}/?{Uri.EscapeDataString(u.AbsoluteUri)}");

    public void Dispose() => _listener.Close();

    /// <summary>The database's way of saying it.</summary>
    public static byte[] Answer(IEnumerable<(string Title, string[] Pictures)> items, int offset, int total) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        code = "OK", total, offset,
        items = items.Select(i => new { title = i.Title, brand = "", model = "", color = "", images = i.Pictures }),
    });

    private void Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = _listener.GetContext(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var (code, body) = Reply(Uri.UnescapeDataString(context.Request.Url!.Query.TrimStart('?')));
                    context.Response.StatusCode = code;
                    if (code == 302)
                        context.Response.RedirectLocation = Encoding.ASCII.GetString(body);
                    else
                        context.Response.OutputStream.Write(body);
                    context.Response.Close();
                }
                catch (HttpListenerException) { } // whoever asked has gone
            });
        }
    }

    private static (int Code, byte[] Body) Slowly()
    {
        Thread.Sleep(3000);
        return (404, []);
    }

    private (int Code, byte[] Body) Reply(string wanted)
    {
        var at = new Uri(wanted);
        if (!wanted.StartsWith(PictureSearch.Service, StringComparison.Ordinal))
        {
            lock (Asked)
                Asked.Add(wanted);
            return at.AbsolutePath switch
            {
                "/gone.jpg" => (404, []),
                "/slow.jpg" => Slowly(),
                "/moved.jpg" => (302, "https://c1.neweggimages.com/white.jpg"u8.ToArray()),
                "/to-http.jpg" => (302, "http://evil.example.com/white.jpg"u8.ToArray()),
                "/page.jpg" => (200, "<html>Are you a robot?</html>"u8.ToArray()),
                "/large.jpg" => (200, new byte[13_000_000]),
                _ => (200, Checks.Shop(Path.GetFileNameWithoutExtension(at.AbsolutePath))),
            };
        }

        string words = Uri.UnescapeDataString(at.Query.Split("?s=")[1].Split('&')[0]);
        lock (Asked)
        {
            Asked.Clear();
            Asked.Add($"search {words}");
        }
        const string shop = "https://c1.neweggimages.com/";
        switch (words)
        {
            case "used up": return (429, """{"code": "EXCEED_LIMIT"}"""u8.ToArray());
            case "out of order": return (500, "Sorry"u8.ToArray());
            case "nonsense": return (200, "<html>"u8.ToArray());
            case "nothing of the kind": return (404, []);
            case "a slow answer": return Slowly();
            case "ASUS GeForce RTX 4090 with a slow one": return (200, Answer([("ASUS GeForce RTX 4090", [shop + "white.jpg"]), ("ASUS GeForce RTX 4090 OC", [shop + "slow.jpg"])], 0, 2));
            case "ASUS GeForce RTX 4090 in a room": return (200, Answer([("ASUS GeForce RTX 4090 in a room", [shop + "room.jpg", shop + "gone.jpg"])], 0, 1));
        }
        return wanted.Contains("&offset=5") ? (200, Answer([("ASUS Dual GeForce RTX 4090", [shop + "clear.jpg"])], 6, 6)) : (200, Answer(
        [
            ("ASUS ROG Strix GeForce RTX 4090", [shop + "gone.jpg", shop + "to-http.jpg", shop + "page.jpg", shop + "other.jpg"]), ("ASUS TUF Gaming GeForce RTX 4090", [shop + "moved.jpg"]),
            ("ASUS GeForce RTX 4080", [shop + "evil.jpg"]), ("ASUS GeForce RTX 4090 ProArt", [shop + "large.jpg", shop + "room.jpg"]), ("ASUS RTX 4090 water block", [shop + "evil.jpg"]),
        ], 5, 6));
    }
}
