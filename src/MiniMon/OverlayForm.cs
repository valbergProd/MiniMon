using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// The overlay over a game (see <see cref="OverlaySetup"/>), in a corner of the game's screen, or of its
/// window if it runs in one. Clicks go straight through it to the game, it never takes the focus, and it has
/// no taskbar button. Like any window, it can't cover a game in exclusive fullscreen; borderless and windowed
/// fullscreen work.
/// </summary>
internal sealed class OverlayForm : Form
{
    private const int WsExTopmost = 0x8, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExLayered = 0x80000, WsExNoActivate = 0x8000000;

    private readonly float _scale;
    private readonly LayeredSurface _surface = new();
    private Readout? _readout;
    private (Contents, string Fonts, string Grid, int TextSize, string Way, int Room) _laidOut;
    private Point _origin;

    public OverlayForm(float scale)
    {
        _scale = scale;
        Text = "MiniMon overlay";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExTopmost | WsExTransparent | WsExToolWindow | WsExLayered | WsExNoActivate;
            return cp;
        }
    }

    /// <summary>For tests.</summary>
    internal Readout? Readout => _readout;

    /// <summary>Shows the values over a screen, or over what's inside a game's window, above everything.</summary>
    public void ShowOver(Rectangle area, OverlaySetup setup, Contents contents, View view, GraphHistory history)
    {
        var look = setup.Look;
        look.BackgroundHidden = setup.Minimal && setup.Transparency >= AppSettings.MaxTransparency;
        using var style = View.Use(look);
        LayOut(setup, contents, area.Width - S(16));
        if (_readout is null || _readout.IsEmpty)
        {
            Hide();
            return;
        }

        var around = Chrome.Around(look, setup.Minimal, _scale);
        var padding = new Size(S(8), S(4));
        var size = new Size(_readout.Size.Width + 2 * padding.Width + around.Left + around.Right, _readout.Size.Height + 2 * padding.Height + around.Top + around.Bottom);
        _origin = new Point(around.Left + padding.Width, around.Top + padding.Height);
        // Always inside the area, whatever the distance: it may have been set for a larger game.
        int x = Math.Min(S(setup.X), Math.Max(0, area.Width - size.Width)), y = Math.Min(S(setup.Y), Math.Max(0, area.Height - size.Height));
        var location = new Point(
            setup.Corner is FpsCorner.TopRight or FpsCorner.BottomRight ? area.Right - x - size.Width : area.Left + x,
            setup.Corner is FpsCorner.BottomLeft or FpsCorner.BottomRight ? area.Bottom - y - size.Height : area.Top + y);
        if (Bounds != new Rectangle(location, size))
            Bounds = new Rectangle(location, size);
        if (!Visible)
            Show();
        Draw(setup, view, history, size);
        // A game that came to the front may sit above us: lift the overlay again, without activating it.
        SetWindowPos(Handle, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0, 0x0013 /* NOSIZE | NOMOVE | NOACTIVATE */);
    }

    /// <param name="room">How wide it can be: an arrangement that's wider makes way for one that isn't, such as everything in one line.</param>
    private void LayOut(OverlaySetup setup, Contents contents, int room)
    {
        var key = (contents, setup.Look.FontsKey, setup.Look.Grid.Key, setup.Look.TextSize, setup.Arrangement, room);
        if (_readout is not null && key == _laidOut)
            return;
        _laidOut = key;
        foreach (string name in setup.Look.Grid.On ? new[] { Way.Table } : new[] { setup.Arrangement, Way.Table, "list" })
        {
            _readout?.Dispose();
            _readout = Way.Named(name, setup.Has).Make(_scale, contents, setup.Look);
            if (_readout.Size.Width <= room)
                break;
        }
    }

    private void Draw(OverlaySetup setup, View view, GraphHistory history, Size size)
    {
        var look = setup.Look;
        bool minimal = setup.Minimal;
        var palette = look.PaletteFor(minimal);
        double background = 1 - setup.Transparency / 100.0;
        int radius = minimal && look.Rounded ? S(8) : 0;
        void Below(Graphics g)
        {
            _readout!.PaintBoxes(g, _origin, minimal);
            _readout.PaintGraphs(g, _origin, history, palette, minimal, null);
        }
        var around = Chrome.Around(look, minimal, _scale);
        var content = Rectangle.FromLTRB(around.Left, around.Top, size.Width - around.Right, size.Height - around.Bottom);
        void Values(Graphics g) => _readout!.Paint(g, _origin, view, palette, background, seeThrough: true,
            room: new DividerRoom(content, minimal ? look.BackgroundEdges.Scaled(_scale) : default, new Rectangle(Point.Empty, size), _scale));
        void Edge(Graphics g)
        {
            if (look.BorderWidth > 0)
                Chrome.PaintFrame(g, Chrome.Frame(look, minimal, _scale, size), Chrome.FrameWidth(look.BorderWidth, minimal), look.InEffect(LookColor.Border, minimal) ?? Look.StandardFrame, radius);
        }
        _surface.Show(Handle, size, Chrome.Background(look, minimal, _scale, size), palette.Background, background, radius,
            (1, Below), (1 - setup.TextTransparency / 100.0, Values), (1, Edge));
    }

    protected override void OnPaintBackground(PaintEventArgs e) { } // it's all drawn by the surface

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _readout?.Dispose();
            _surface.Dispose();
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
