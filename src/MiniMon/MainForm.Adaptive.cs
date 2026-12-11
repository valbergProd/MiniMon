namespace MiniMon;

/// <summary>Colors that adapt to what's behind a see-through window (see <see cref="Backdrop"/>).</summary>
internal sealed partial class MainForm
{
    private Backdrop? _backdrop;
    private System.Windows.Forms.Timer? _behindTimer;
    private int _looks;

    /// <summary>Whether they do: there's something to see behind.</summary>
    internal bool Adapts => _settings.Look.Adaptive && SeeThrough && BackgroundOpacity < 0.95;

    /// <summary>What's behind the MiniMon window, if its colors adapt to that.</summary>
    private Backdrop? Behind => Adapts ? _backdrop : null;

    internal Color FrameColorOver(Backdrop? behind)
    {
        var color = _settings.Look.InEffect(LookColor.Border, _minimal)!.Value;
        return behind is null ? color : Backdrop.Readable(color, behind.Average, 3);
    }

    /// <summary>The arrow's color: the user's, or null for the design's.</summary>
    private Color? ArrowColor => Behind is { } behind ? Backdrop.Readable(_settings.Look.InEffect(LookColor.Arrow, _minimal)!.Value, behind.Average, 2.5) : _settings.Look[LookColor.Arrow];

    /// <summary>Keeps an eye on what's behind the windows while their colors adapt to it.</summary>
    private void WatchBehind()
    {
        if (!Adapts || _closing)
        {
            _behindTimer?.Stop();
            return;
        }
        if (_behindTimer is null)
        {
            _behindTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _behindTimer.Tick += (_, _) => LookBehind();
        }
        if (_behindTimer.Enabled)
            return;
        _behindTimer.Start();
        BeginInvoke(LookBehind); // not only in a second
    }

    private void LookBehind()
    {
        if (!Adapts || _closing || !Visible || WindowState != FormWindowState.Normal)
            return;
        // Less often behind a full-screen game: reading the screen costs it a little time.
        if (_looks++ % 4 != 0 && FillsScreen(GetForegroundWindow(), out _))
            return;
        if (Backdrop.Of(Bounds, _surface.Drawn) is { } now && now.DiffersFrom(_backdrop))
        {
            _backdrop = now;
            _tab.SetColor(ArrowColor);
            Invalidate();
        }
        foreach (var module in _modules.Values)
            module.LookBehind();
    }
}
