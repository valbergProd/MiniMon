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

    /// <summary>How often it was asked for a list of graphics cards, and whether it has them.</summary>
    public int Lists { get; private set; }
    public bool HasLists { get; set; } = true;

    /// <summary>Whether Wikimedia says that it has been asked too often.</summary>
    public bool IsBusy { get; set; }

    // As the two lists are written, but with cards and numbers that are made up.
    internal const string OpenRgb = """
        #define NVIDIA_VEN                                      0x10DE
        #define NVIDIA_RTX4090_DEV                              0xA000
        #define NVIDIA_RTX4070_DEV                              0xA001
        #define AMD_NAVI99_DEV                                  0xA002

        #define ASUS_SUB_VEN                                    0x1043
        #define ASUS_TUF_RTX4090_O24G_GAMING_SUB_DEV            0xB000
        #define ASUS_ROG_STRIX_RTX4070TIS_O16G_SUB_DEV          0xB001
        #define ASUS_TUF_RTX4070_O12G_GAMING_SUB_DEV            0xB001
        #define MSI_RTX4070_GAMING_X_TRIO_SUB_DEV               0xB002
        #define GIGABYTE_RTX4070_SUB_DEV                        0xB003
        #define SAPPHIRE_NAVI99_NITRO_PLUS_SUB_DEV              0xB008
        """;
    internal const string PciIds =
        "# A comment\n\n10de  NVIDIA Corporation\n\ta001  AD104 [GeForce RTX 4070]\n\t\t1462 b004  RTX 4070 GAMING X SLIM\n\t\t19da b005  ZOTAC GAMING GeForce RTX 4070 Twin Edge OC\n" +
        "\ta003  AD103 [GeForce RTX 4080]\n\t\t1462 b004  RTX 4080 SUPRIM X\n1002  Advanced Micro Devices, Inc. [AMD/ATI]\n\ta002  Navi 99 [Radeon RX 6800/6800 XT / 6900 XT]\n" +
        "\t\t148c b006  Navi 99 XTXH [PowerColor Red Devil RX 6900 XT Ultimate]\n\t\t1da2 b007  Pulse RX 6800 / Nitro+ RX 6800 XT\n";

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
                    if (context.Request.RawUrl!.Contains("badly"))
                        context.Response.AddHeader("Content-Encoding", "gzip"); // which it isn't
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
        if (wanted is CardLists.OpenRgb or CardLists.PciIds)
        {
            Lists++;
            return HasLists ? (200, Encoding.UTF8.GetBytes(wanted == CardLists.OpenRgb ? OpenRgb : PciIds)) : (404, []);
        }
        if (!wanted.StartsWith(PictureSearch.Service, StringComparison.Ordinal))
        {
            lock (Asked)
                Asked.Add(wanted);
            if (IsBusy && at.Host == "thumb.wikimedia.org")
                return (429, []);
            return at.AbsolutePath switch
            {
                var free when free.Contains("1080ti") => (404, []), // the free photo of a card with one fan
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
            case "badly packed": return (200, "This isn't packed at all."u8.ToArray());
            case "nothing of the kind": return (404, []);
            case "a slow answer": return Slowly();
            case "ASUS GeForce RTX 4090 with a slow one": return (200, Answer([("ASUS GeForce RTX 4090", [shop + "white.jpg"]), ("ASUS GeForce RTX 4090 OC", [shop + "slow.jpg"])], 0, 2));
            case "ASUS GeForce RTX 4090 small and large": return (200, Answer([("ASUS GeForce RTX 4090", [shop + "small.jpg"]), ("ASUS GeForce RTX 4090 OC", [shop + "white.jpg"]), ("ASUS GeForce RTX 4090 24GB", [shop + "clear.jpg"])], 0, 3));
            case "ASUS GeForce RTX 4090 in a room": return (200, Answer([("ASUS GeForce RTX 4090 in a room", [shop + "room.jpg", shop + "gone.jpg"])], 0, 1));
        }
        return wanted.Contains("&offset=5") ? (200, Answer([("ASUS TUF Gaming GeForce RTX 4090 24GB", [shop + "clear.jpg"]), ("ASUS Dual GeForce RTX 4090", [shop + "dual.jpg"])], 6, 6)) : (200, Answer(
        [
            ("ASUS ROG Strix GeForce RTX 4090", [shop + "gone.jpg", shop + "to-http.jpg", shop + "page.jpg", shop + "other.jpg"]), ("ASUS TUF Gaming GeForce RTX 4090", [shop + "moved.jpg"]),
            ("ASUS TUF GeForce RTX 4090 for gamers", ["https://pisces.bbystatic.com/small.jpg"]), // another shop, with the same photo
            ("ASUS GeForce RTX 4080", [shop + "evil.jpg"]), ("ASUS GeForce RTX 4090 ProArt", [shop + "large.jpg", shop + "room.jpg"]), ("ASUS RTX 4090 water block", [shop + "evil.jpg"]),
        ], 5, 6));
    }
}
