using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// While the mouse is at a graph in a window: shows whose it is and the value there, and marks that
/// value (see <see cref="Mark"/>).
/// </summary>
internal sealed class GraphHover : IDisposable
{
    private readonly Form _window;
    private readonly Func<Point, IReadOnlyList<(LookColor What, Rectangle Area)>> _graphsAt;
    private readonly GraphHistory _history;
    private readonly Look _look;
    private readonly Func<LookColor, string?> _hardware;
    private readonly ToolTip _tip = new() { ShowAlways = true, UseAnimation = false, UseFading = false };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 80 };
    private string _text = "";
    private Point _place;

    /// <summary>Something else to say at a point in the window.</summary>
    public Func<Point, string?>? Hint { get; init; }

    /// <summary>The value the mouse is at. The window is repainted when it changes.</summary>
    public GraphMark? Mark { get; private set; }

    /// <param name="graphsAt">The graphs at a point in the window.</param>
    /// <param name="hardware">What a component is called, by its label.</param>
    public GraphHover(Form window, Func<Point, IReadOnlyList<(LookColor What, Rectangle Area)>> graphsAt, GraphHistory history, Look look, Func<LookColor, string?> hardware)
    {
        (_window, _graphsAt, _history, _look, _hardware) = (window, graphsAt, history, look, hardware);
        _timer.Tick += (_, _) => Update();
    }

    /// <summary>The mouse moved in the window: if it's at a graph now, follows it until it leaves.</summary>
    public void Watch()
    {
        if (_timer.Enabled || _window.IsDisposed || _graphsAt(Mouse).Count == 0 && Hint?.Invoke(Mouse) is null)
            return;
        _timer.Start();
        Update();
    }

    private Point Mouse => _window.PointToClient(MainForm.MouseAt());

    private void Update()
    {
        if (_window.IsDisposed)
        {
            _timer.Stop();
            return;
        }
        var mouse = Mouse;
        // Not during a drag, and not over another window in front.
        bool here = _window.Visible && Control.MouseButtons == MouseButtons.None && IsOver(MainForm.MouseAt());
        var graphs = here ? _graphsAt(mouse) : Array.Empty<(LookColor, Rectangle)>();
        string? hint = here ? Hint?.Invoke(mouse) : null;
        if (graphs.Count == 0 && hint is null)
            _timer.Stop();

        int seconds = _look.Graphs.Seconds;
        var marked = Reading.None;
        long markedTime = 0;
        var lines = new List<string>();
        foreach (var (what, area) in graphs)
        {
            bool timeline = GraphPainter.IsTimeline(_look.GraphStyleOf(what));
            long time = _history.LatestOf(what);
            if (timeline)
                time -= (long)((area.Right - 1 - mouse.X) / (double)Math.Max(1, area.Width - 1) * seconds * 1000);
            if (_history.Nearest(what, seconds, time) is not var (at, value))
            {
                lines.Add(Modules.NameOf(what));
                continue;
            }
            string text = _history.TextOf(what, value);
            string when = timeline ? $" at {DateTime.Now.AddMilliseconds(at - Environment.TickCount64):HH:mm:ss}" : "";
            lines.Add($"{Modules.NameOf(what)}: {text}{when}");
            if (timeline)
            {
                marked |= GraphLook.ReadingOf(what);
                markedTime = at;
            }
        }
        lines.AddRange(graphs.Where(g => g.What is < LookColor.TopTemp or (>= LookColor.GpuHotSpot and <= LookColor.CpuClock)).Select(g => _hardware(Modules.ComponentOf(g.What))).OfType<string>().Distinct());

        if (hint is not null)
            lines.Add(hint);

        GraphMark? mark = marked != Reading.None ? new GraphMark(marked, markedTime) : null;
        if (mark != Mark)
        {
            Mark = mark;
            _window.Invalidate();
        }
        string all = string.Join('\n', lines);
        var place = mouse + new Size(12, 20);
        if (all == _text && (all.Length == 0 || place == _place))
            return;
        (_text, _place) = (all, place);
        if (all.Length > 0)
            _tip.Show(all, _window, place);
        else
            _tip.Hide(_window);
    }

    /// <summary>Whether the window, or the tooltip above it, is what's at a point on the screen.</summary>
    private bool IsOver(Point p)
    {
        var found = WindowFromPoint(p);
        if (found == _window.Handle)
            return true;
        var name = new System.Text.StringBuilder(32);
        _ = GetClassName(found, name, name.Capacity);
        return _text.Length > 0 && _window.Bounds.Contains(p) && name.ToString().Contains("tooltips_class32", StringComparison.Ordinal);
    }

    public void Dispose()
    {
        _timer.Dispose();
        _tip.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point p);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int capacity);
}
