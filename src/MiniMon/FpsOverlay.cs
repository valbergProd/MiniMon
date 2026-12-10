using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>Where the FPS overlay sits on the game's screen, or off.</summary>
internal enum FpsCorner { Off, TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>
/// The small FPS counter over a full-screen game: "144 FPS" on a dark, slightly see-through plate
/// in a corner of the game's screen. Clicks go straight through it to the game, it never takes the
/// focus, and it has no taskbar button. Like any window, it can't cover a game in exclusive
/// fullscreen; borderless and windowed fullscreen work.
/// </summary>
internal sealed class FpsOverlay : Form
{
    private const int WsExTopmost = 0x8, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExLayered = 0x80000, WsExNoActivate = 0x8000000;

    private readonly Font _font;
    private readonly float _scale;
    private string _text = "";
    private Color _textColor = Palette.Dark.Normal;

    public Color TextColor
    {
        get => _textColor;
        set
        {
            if (value == _textColor)
                return;
            _textColor = value;
            Invalidate();
        }
    }

    public FpsOverlay(float scale)
    {
        _scale = scale;
        _font = new Font("Tahoma", 12f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Palette.Dark.Background;
        Opacity = 0.85;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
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

    /// <summary>Shows <paramref name="text"/> in <paramref name="corner"/> of <paramref name="screen"/>, above everything.</summary>
    public void ShowText(string text, Rectangle screen, FpsCorner corner)
    {
        if (text != _text)
        {
            _text = text;
            Invalidate();
        }
        // Sized for the widest count, so the plate doesn't jump as the number changes.
        var textSize = TextRenderer.MeasureText("999 FPS", _font, Size.Empty, TextFormatFlags.NoPadding);
        var size = new Size(textSize.Width + S(16), textSize.Height + S(8));
        int margin = S(12);
        var location = corner switch
        {
            FpsCorner.TopRight => new Point(screen.Right - margin - size.Width, screen.Top + margin),
            FpsCorner.BottomLeft => new Point(screen.Left + margin, screen.Bottom - margin - size.Height),
            FpsCorner.BottomRight => new Point(screen.Right - margin - size.Width, screen.Bottom - margin - size.Height),
            _ => new Point(screen.Left + margin, screen.Top + margin),
        };
        if (Bounds != new Rectangle(location, size))
            Bounds = new Rectangle(location, size);
        if (!Visible)
            Show();
        // A game that came to the front may sit above us: lift the overlay again, without activating it.
        SetWindowPos(Handle, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0, 0x0013 /* NOSIZE | NOMOVE | NOACTIVATE */);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        TextRenderer.DrawText(e.Graphics, _text, _font, ClientRectangle, TextColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _font.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
