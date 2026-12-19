using System.Diagnostics;

namespace MiniMon;

/// <summary>Settings → Logging (see <see cref="ReadingsLog"/>).</summary>
internal sealed partial class MainForm
{
    private ReadingsLog? _log;
    private readonly List<(ToolStripMenuItem Start, ToolStripMenuItem Stop)> _logItems = new();

    private string LogFolder => _settings.LogFolder ?? ReadingsLog.StandardFolder;

    private ToolStripMenuItem BuildLoggingMenu()
    {
        var start = new ToolStripMenuItem("Start logging");
        start.Click += (_, _) => StartLogging();
        var stop = new ToolStripMenuItem("Stop and save log file");
        stop.Click += (_, _) => StopLogging();
        _logItems.Add((start, stop));
        var open = new ToolStripMenuItem("Open log folder");
        open.Click += (_, _) => OpenLogFolder();
        var change = new ToolStripMenuItem("Change log folder…");
        change.Click += (_, _) => ChangeLogFolder();
        return Submenu("Logging", start, stop, open, new ToolStripSeparator(), change);
    }

    /// <summary>A submenu whose items can have check marks.</summary>
    private static ToolStripMenuItem Submenu(string text, params ToolStripItem[] items)
    {
        var menu = new ToolStripMenuItem(text);
        menu.DropDownItems.AddRange(items);
        if (menu.DropDown is ToolStripDropDownMenu dropDown)
        {
            dropDown.ShowImageMargin = false;
            dropDown.ShowCheckMargin = true;
        }
        return menu;
    }

    private void StartLogging()
    {
        if (_log is not null)
            return;
        try { _log = new ReadingsLog(LogFolder, _settings.Nerdy); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Couldn't start a log file in {LogFolder}: {e.Message}", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        SyncMenuChecks();
    }

    /// <summary>Saves the log file, and says where it is.</summary>
    private void StopLogging()
    {
        if (_log is null)
            return;
        var log = _log;
        _log = null;
        log.Dispose();
        SyncMenuChecks();
        if (MessageBox.Show(this, $"Saved {Path.GetFileName(log.FileName)}.\n\nOpen the folder it's in?", "MiniMon", MessageBoxButtons.YesNo, MessageBoxIcon.None) == DialogResult.Yes)
            OpenLogFolder();
    }

    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            using var explorer = Process.Start(new ProcessStartInfo(LogFolder) { UseShellExecute = true });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, $"Couldn't open {LogFolder}: {e.Message}", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ChangeLogFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Where to save log files", UseDescriptionForTitle = true, InitialDirectory = Directory.Exists(LogFolder) ? LogFolder : "" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        _settings.LogFolder = dialog.SelectedPath; // from the next log file on
        _settings.Save();
    }
}
