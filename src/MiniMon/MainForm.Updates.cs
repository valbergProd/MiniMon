using System.Net.Http;

namespace MiniMon;

/// <summary>Newer versions (see <see cref="Updates"/>): checked whenever MiniMon starts and every hour after that, and put in place when the user wants.</summary>
internal sealed partial class MainForm
{
    private static readonly TimeSpan BetweenChecks = TimeSpan.FromHours(1), BeforeRetry = TimeSpan.FromMinutes(5);

    private Release? _newer; // a newer MiniMon, once one is found
    private DateTime? _checkedAt; // when GitHub last answered, since MiniMon started
    private bool _toldAboutNewer;
    private bool _checkingUpdates;
    private UpdateForm? _updateWindow;
    private System.Windows.Forms.Timer? _updateTimer;
    private readonly CancellationTokenSource _updateStop = new();
    private readonly List<ToolStripMenuItem> _updateItems = new();

    private ToolStripMenuItem BuildUpdateItem()
    {
        var item = new ToolStripMenuItem();
        item.Click += (_, _) => ShowUpdates(quietly: false);
        _updateItems.Add(item);
        SyncUpdateItems();
        return item;
    }

    /// <summary>The menu says whether there's a newer MiniMon: a click updates to it. If MiniMon doesn't look by itself, a click looks.</summary>
    private void SyncUpdateItems()
    {
        foreach (var item in _updateItems)
        {
            item.Text = _newer is not null ? "Update available" : _settings.CheckUpdates ? "No new updates available" : "Check for updates…";
            item.Enabled = _newer is not null || !_settings.CheckUpdates;
            item.ToolTipText = _newer is { } newer ? $"MiniMon {newer.Version} is out: see what's new, and update" : null;
            item.Font = new Font(_menuFont, _newer is null ? FontStyle.Regular : FontStyle.Bold);
        }
    }

    /// <summary>
    /// In the menu only when MiniMon runs on a .NET that gets no more fixes, which an update can't change: where to get
    /// a newer one. When that's installed, the same line starts MiniMon again, to use it.
    /// </summary>
    private ToolStripMenuItem BuildDotNetItem()
    {
        var item = new ToolStripMenuItem();
        void Sync()
        {
            bool there = DotNet.Newest >= DotNet.StillFixed;
            item.Text = there ? $"Restart to use .NET {DotNet.Newest.Major}" : $".NET {Environment.Version.Major} is outdated: get .NET {DotNet.StillFixed.Major}…";
            item.ToolTipText = there ? null : $"MiniMon runs on .NET {Environment.Version.Major}, which gets no more security fixes.\nOn Microsoft's page, choose the x64 download under \"Run desktop apps\".";
        }
        item.Click += (_, _) =>
        {
            if (DotNet.Newest < DotNet.StillFixed)
            {
                Updates.Open(DotNet.Page(DotNet.StillFixed));
                return;
            }
            Program.RestartWith = Environment.ProcessPath;
            Close();
            if (!IsDisposed)
                Program.RestartWith = null; // a window of MiniMon's asked first, and it stays open
        };
        item.OwnerChanged += (_, _) =>
        {
            if (item.Owner is ToolStripDropDown menu)
                menu.Opening += (_, _) => Sync(); // it may have been installed since the last time
        };
        Sync();
        return item;
    }

    /// <summary>Once MiniMon runs: right after it starts, and then every hour; sooner if GitHub couldn't be asked, such as before the network is up.</summary>
    private void WatchForUpdates()
    {
        _updateTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = (int)BeforeRetry.TotalMilliseconds; // whether it's time to look
            // Something extra, in the background: whatever goes wrong, MiniMon goes on.
            try { await LookForUpdates(); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Failed(e);
            }
        };
        _updateTimer.Start();
    }

    private async Task LookForUpdates()
    {
#if UPDATE_TEST
        Trace($"look: check {_settings.CheckUpdates}, last {_checkedAt}, newer {_newer?.Version}, told {_toldAboutNewer}");
#endif
        if (!_settings.CheckUpdates || _closing)
            return;
        bool due = _checkedAt is not DateTime last || DateTime.UtcNow - last >= BetweenChecks;
        if (due && !_checkingUpdates)
        {
            try { await CheckForUpdates(); }
            catch (HttpRequestException e)
            {
                Failed(e);
                return; // offline, or GitHub is busy: next time
            }
        }
        if (_newer is not { } newer || _toldAboutNewer || _settings.SkipUpdate == newer.Version.ToString())
            return;
        // Not over a game or a film: when the screen is free again.
#if !UPDATE_TEST
        if (FillsScreen(GetForegroundWindow(), out _))
            return;
#endif
        _toldAboutNewer = true;
        ShowUpdates(quietly: true);
    }

    /// <summary>Asks GitHub for the latest release.</summary>
    /// <exception cref="HttpRequestException">It couldn't.</exception>
    private async Task<Release> CheckForUpdates()
    {
        _checkingUpdates = true;
        try
        {
            var release = await Updates.LatestAsync(_updateStop.Token);
#if UPDATE_TEST
            Trace($"found {release.Version}, exe {release.ExeUrl}, {release.ExeSize} bytes, sha {release.ExeSha256}");
#endif
            _checkedAt = DateTime.UtcNow;
            _newer = release.Version > Updates.Current ? release : null;
            SyncUpdateItems();
            return release;
        }
        finally
        {
            _checkingUpdates = false;
        }
    }

    /// <summary>The update window: what's found, or what's being looked for.</summary>
    /// <param name="quietly">Found by itself: it doesn't take the focus.</param>
    private void ShowUpdates(bool quietly)
    {
        if (_updateWindow is not null)
        {
            _updateWindow.Activate();
            return;
        }
        var window = new UpdateForm(_scale, _settings.CheckUpdates, quietly) { Icon = Icon, TopMost = _settings.HoverOver };
        window.UpdateTo = UpdateTo;
        window.Skipped += release =>
        {
            _settings.SkipUpdate = release.Version.ToString();
            _settings.Save();
        };
        window.AutomaticChanged += on =>
        {
            _settings.CheckUpdates = on;
            _settings.Save();
            SyncUpdateItems();
        };
        window.FormClosed += (_, _) => _updateWindow = null;
        _updateWindow = window;
        if (_newer is { } newer)
            window.Show(newer);
        window.Show(this);
        if (_newer is null || !quietly)
            _ = CheckInWindow(window);
    }

    private async Task CheckInWindow(UpdateForm window)
    {
        window.Checking();
        try
        {
            var release = await CheckForUpdates();
            if (!window.IsDisposed)
                window.Show(release);
        }
        catch (HttpRequestException e)
        {
            if (!window.IsDisposed)
                window.Failed(e.Message);
        }
    }

    /// <summary>Downloads the new MiniMon.exe, puts it in place of this one, and closes: then the new one starts (see <see cref="Program"/>).</summary>
    private async Task UpdateTo(Release release, IProgress<double> progress, CancellationToken cancel)
    {
        string running = Environment.ProcessPath ?? throw new IOException("MiniMon doesn't know where it is.");
        string downloaded = await Updates.DownloadAsync(release, Path.GetDirectoryName(running)!, progress, cancel);
        cancel.ThrowIfCancellationRequested();
        Updates.PutInPlace(running, downloaded);
        _settings.SkipUpdate = null;
        Program.RestartWith = running;
        BeginInvoke(Close); // after the window has said so
    }

    /// <summary>Looking for updates went wrong: it's tried again later. A test build notes why.</summary>
    private static void Failed(Exception e)
    {
#if UPDATE_TEST
        Trace("failed: " + e);
#else
        _ = e;
#endif
    }

#if UPDATE_TEST
    private static void Trace(string text) => File.AppendAllText(Path.Combine(Path.GetTempPath(), "minimon-update-test.log"), $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {text}\n");
#endif

    private void StopWatchingForUpdates()
    {
        _updateStop.Cancel();
        _updateTimer?.Dispose();
        _updateTimer = null;
    }
}
