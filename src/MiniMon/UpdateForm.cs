using System.Diagnostics;

namespace MiniMon;

/// <summary>
/// A newer MiniMon: what's new in it, and a button that puts it in place of this one. Also what's found
/// when the user asks (Settings → Check for updates…).
/// </summary>
internal sealed class UpdateForm : DarkForm
{
    private readonly Label _headline, _versions, _status;
    private readonly TextBox _notes;
    private readonly ProgressBar _progress;
    private readonly CheckBox _automatic;
    private readonly Button _update, _skip, _page, _close;
    private readonly bool _quiet;
    private Release? _release;
    private CancellationTokenSource? _downloading;

    /// <summary>The user wants it: download it and start it.</summary>
    public Func<Release, IProgress<double>, CancellationToken, Task>? UpdateTo;

    /// <summary>The user doesn't want this version.</summary>
    public event Action<Release>? Skipped;

    /// <summary>Whether MiniMon checks for updates by itself.</summary>
    public event Action<bool>? AutomaticChanged;

    /// <param name="quiet">It was found by itself: shown without taking the focus from what the user is doing.</param>
    public UpdateForm(float scale, bool automatic, bool quiet) : base("MiniMon update", 480, 384, scale)
    {
        _quiet = quiet;
        _headline = Say("", 12, 10, 456, 26);
        _headline.Font = new Font(Font.FontFamily, Font.Size * 1.3f, FontStyle.Bold, GraphicsUnit.Pixel);
        _versions = Say("", 12, 36, 456, 22, dim: true);
        _notes = Put(new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle,
            BackColor = Field, ForeColor = Text1, TabStop = false,
        }, 12, 64, 456, 196);
        _progress = Put(new ProgressBar { Maximum = 1000, Visible = false }, 12, 268, 456, 14);
        _status = Say("", 12, 284, 456, 22, dim: true);
        _automatic = Check("Check for updates automatically", 12, 310, 300);
        _automatic.Checked = automatic;
        _automatic.CheckedChanged += (_, _) => AutomaticChanged?.Invoke(_automatic.Checked);

        _update = Press("Update now", 12, 344, 110, () => _ = Download());
        _skip = Press("Skip this version", 128, 344, 130, () =>
        {
            if (_release is not null)
                Skipped?.Invoke(_release);
            Close();
        });
        _page = Press("Release page", 264, 344, 110, () => Open(_release?.Page ?? Updates.ReleasesPage));
        _close = Press("Later", 388, 344, 80, Close);
        DarkScrollBars(_notes);
        Checking();
    }

    protected override bool ShowWithoutActivation => _quiet;

    /// <summary>While GitHub is asked.</summary>
    public void Checking()
    {
        _headline.Text = "Checking for a newer MiniMon…";
        _versions.Text = $"You have MiniMon {Updates.Current}.";
        _notes.Text = "";
        _update.Visible = _skip.Visible = false;
        _close.Text = "Close";
    }

    /// <summary>What GitHub said: a newer MiniMon, or not.</summary>
    public void Show(Release release)
    {
        _release = release;
        bool newer = release.Version > Updates.Current;
        _headline.Text = newer ? $"MiniMon {release.Version} is out" : "You have the newest MiniMon";
        _versions.Text = newer ? $"You have {Updates.Current}." : $"MiniMon {Updates.Current}. What's in it:";
        _notes.Text = Updates.PlainNotes(release.Notes);
        _update.Visible = _skip.Visible = newer;
        _update.Enabled = release.ExeUrl is not null;
        _status.Text = newer && release.ExeUrl is null ? "This release has no MiniMon.exe to update with: see the release page." : "";
        _close.Text = newer ? "Later" : "Close";
#if UPDATE_TEST
        if (newer && Environment.GetEnvironmentVariable("MINIMON_TEST_AUTOUPDATE") == "1")
        {
            if (IsHandleCreated)
                BeginInvoke(() => _ = Download()); // as if Update now were pressed
            else
                Shown += (_, _) => _ = Download();
        }
#endif
    }

    /// <summary>GitHub couldn't be asked.</summary>
    public void Failed(string why)
    {
        _headline.Text = "Couldn't check for updates";
        _versions.Text = $"You have MiniMon {Updates.Current}.";
        _notes.Text = why;
        _update.Visible = _skip.Visible = false;
        _close.Text = "Close";
    }

    private async Task Download()
    {
        if (_release is null || UpdateTo is null || _downloading is not null)
            return;
        _downloading = new CancellationTokenSource();
        _update.Enabled = _skip.Enabled = false;
        _close.Text = "Cancel";
        _progress.Visible = true;
        _status.Text = $"Downloading MiniMon {_release.Version}…";
        var progress = new Progress<double>(share => _progress.Value = (int)(share * _progress.Maximum));
        try
        {
            await UpdateTo(_release, progress, _downloading.Token);
            _status.Text = "Starting the new MiniMon…";
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Not updated.";
        }
        catch (UnauthorizedAccessException)
        {
            _status.Text = "MiniMon can't write to its own folder. Download the new version from the release page.";
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException)
        {
            _status.Text = $"Not updated: {e.Message}";
        }
        finally
        {
            _downloading?.Dispose();
            _downloading = null;
            if (!IsDisposed)
            {
                _progress.Visible = _status.Text.StartsWith("Starting", StringComparison.Ordinal);
                _update.Enabled = _skip.Enabled = true;
                _close.Text = "Later";
            }
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _downloading?.Cancel(); // Cancel, or closed while downloading
        base.OnFormClosing(e);
    }

    private static void Open(string url)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No browser: nothing to do about it here.
        }
    }
}
