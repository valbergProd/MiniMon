namespace MiniMon;

/// <summary>Settings → Extra nerdy monitoring: which of the extra values are shown (see <see cref="Extras"/>).</summary>
internal sealed partial class MainForm
{
    private readonly List<Action> _extraItems = new(); // each sets a menu item's check mark
    private volatile int _wantedExtras; // those shown anywhere; the sensor thread reads only these

    /// <summary>The extra values with a check mark each; the menu stays open, to choose several in a row.</summary>
    private ToolStripMenuItem BuildExtrasMenu(Func<Reading> shown, Action<Reading> show)
    {
        var items = new List<ToolStripItem>();
        void Add(string text, Reading readings)
        {
            var choice = new ToolStripMenuItem(text);
            choice.MouseDown += (_, _) => _keepMenuOpen = true;
            choice.Click += (_, _) =>
            {
                _keepMenuOpen = false;
                show((shown() & readings) == readings ? shown() & ~readings : shown() | readings);
            };
            _extraItems.Add(() => choice.Checked = (shown() & readings) == readings);
            items.Add(choice);
        }
        foreach (var extra in Extras.All)
        {
            if (extra.Flag is Reading.CpuPower or Reading.SsdTemp or Reading.LowFps)
                items.Add(new ToolStripSeparator());
            Add(extra.Name, extra.Flag);
        }
        items.Add(new ToolStripSeparator());
        Add("All of it", Reading.Extra);
        var menu = Submenu(Extras.Title, items.ToArray());
        KeepOpenWhenAsked(menu.DropDown);
        return menu;
    }

    /// <summary>The extra values MiniMon's window shows.</summary>
    private Reading ShownExtras
    {
        get => _settings.Nerdy;
        set
        {
            _settings.Nerdy = value;
            GiveRoom(Extras.All.Select(e => e.Box).ToArray());
            _settings.Save();
            ExtrasChanged();
            _wake.Set(); // they haven't been read until now
            _appearance?.FillIn();
        }
    }

    /// <summary>With a frame setup only what's in a box is seen: gives those of these that are shown one.</summary>
    private void GiveRoom(params GridItem[] items) => _settings.Look.Grid.MakeRoomFor(items.Where(i => IsShown(i) && !IsOnBoard(i)));

    private void ExtrasChanged()
    {
        UpdateWanted();
        SyncMenuChecks();
        UpdateFps();
        ReadoutChanged();
    }

    private void UpdateWanted() =>
        _wantedExtras = (int)OverlaysInUse.Aggregate(_settings.Nerdy | (IsLive ? BoardExtras : 0), (all, overlay) => all | overlay.Readings & Reading.Extra);

    /// <summary>Whether single frames are of interest: for the 1% low, or a graph of FPS or frame times.</summary>
    private bool FramesShown => (_settings.Nerdy & Extras.FromFrames) != 0
        || _settings.Look.Graphs is var graphs && graphs.Place != GraphPlace.Off && (graphs.Readings & Reading.Fps) != 0
        || OverlaysInUse.Any(o => ((o.Readings | o.GraphsShown) & (Extras.FromFrames | Reading.Fps)) != 0);
}
