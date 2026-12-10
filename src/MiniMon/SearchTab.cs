using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// The process list's search field, on its own: a small tab hanging below the bottom-left corner of
/// MiniMon's window while the list is open, with nothing but the field in it, so the window itself
/// needs no row for it. It belongs to the window (stays above it, hides and closes with it). Typing
/// filters the list; Esc clears it.
/// </summary>
internal sealed class SearchTab : Form
{
    private const int WsExToolWindow = 0x80;

    private readonly float _scale;
    private readonly Font _font;
    private readonly TextBox _box;
    private bool _minimal = true;
    private bool _above;

    /// <summary>The search text changed.</summary>
    public event Action<string>? SearchChanged;

    public SearchTab(float scale)
    {
        _scale = scale;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        MinimumSize = Size.Empty;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        _font = new Font("Tahoma", 11f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _box = new TextBox { BorderStyle = BorderStyle.None, Font = _font, PlaceholderText = "Search" };
        _box.TextChanged += (_, _) => SearchChanged?.Invoke(_box.Text);
        _box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                _box.Clear();
                e.SuppressKeyPress = true;
            }
        };
        Controls.Add(_box);
        Size = TabSize; // after the field exists: resizing lays it out
        SetTheme(Palette.Dark.Background);
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    /// <summary>The tab: the field with a small margin around it.</summary>
    public Size TabSize => new(S(186), S(30));

    /// <summary>Whether it sits on top of the window instead of hanging below it.</summary>
    public void SetAbove(bool above)
    {
        if (above == _above)
            return;
        _above = above;
        PerformLayout();
        UpdateShape();
        Invalidate();
    }

    private Rectangle Field => new(S(8), S(_above ? 6 : 4), Width - S(16), S(20));

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow; // no Alt+Tab entry
            return cp;
        }
    }

    public void SetTheme(Color background)
    {
        _minimal = !Look.IsLight(background);
        BackColor = background;
        _box.BackColor = _minimal ? Look.Mix(background, Color.White, 0.05) : Look.Mix(background, Color.White, 0.85);
        _box.ForeColor = _minimal ? Palette.Dark.Normal : Color.Black;
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var field = Field;
        int h = _box.PreferredHeight;
        _box.Bounds = new Rectangle(field.Left + S(5), field.Top + (field.Height - h) / 2, field.Width - S(10), h);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateShape();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateShape();
    }

    /// <summary>Rounded away from the window, square towards it: it reads as part of the window.</summary>
    private void UpdateShape()
    {
        if (!IsHandleCreated)
            return;
        int r = S(8);
        var region = CreateRoundRectRgn(0, _above ? 0 : -r, Width + 1, Height + 1 + (_above ? r : 0), r, r);
        if (SetWindowRgn(Handle, region, true) == 0)
            DeleteObject(region); // on success the window owns the region
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var field = Field;
        using (var fill = new SolidBrush(_box.BackColor))
            g.FillRectangle(fill, field);
        using var line = new Pen(_minimal ? Color.FromArgb(0x33, 0x33, 0x38) : Color.Gray);
        g.DrawRectangle(line, field.Left, field.Top, field.Width - 1, field.Height - 1);
    }

    // Windows gives a window a minimum height of about a caption bar; allow any size.
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_GETMINMAXINFO = 0x0024;
        if (m.Msg == WM_GETMINMAXINFO)
        {
            Marshal.WriteInt32(m.LParam, 24, 1);
            Marshal.WriteInt32(m.LParam, 28, 1);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _font.Dispose();
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
}
