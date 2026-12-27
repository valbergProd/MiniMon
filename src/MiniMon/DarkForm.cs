using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>A window in MiniMon's dark colors, with what's needed to fill it: positions are px at 100% scaling.</summary>
internal abstract class DarkForm : Form
{
    protected static readonly Color Back = Color.FromArgb(0x20, 0x20, 0x22), Field = Color.FromArgb(0x2E, 0x2E, 0x31),
        Line = Color.FromArgb(0x45, 0x45, 0x48), Text1 = Color.FromArgb(0xE6, 0xE6, 0xE6), Text2 = Color.FromArgb(0x96, 0x96, 0x9A);

    private readonly float _scale;
    private readonly Font _font;

    protected DarkForm(string title, int width, int height, float scale)
    {
        _scale = scale;
        Text = title;
        AutoScaleMode = AutoScaleMode.None;
        Font = _font = new Font("Segoe UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        BackColor = Back;
        ForeColor = Text1;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(S(width), S(height));
    }

    protected int S(int px) => (int)Math.Round(px * _scale);

    /// <summary>What controls are put on, if that isn't the window itself.</summary>
    protected Control? _to;

    protected T Put<T>(T control, int x, int y, int width, int height) where T : Control
    {
        control.Bounds = new Rectangle(S(x), S(y), S(width), S(height));
        (_to ?? this).Controls.Add(control);
        return control;
    }

    protected Label Say(string text, int x, int y, int width, int height = 24, bool dim = false) =>
        Put(new Label { Text = text, ForeColor = dim ? Text2 : Text1, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false }, x, y, width, height);

    protected Button Press(string text, int x, int y, int width, Action action)
    {
        var button = Put(new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Field }, x, y, width, 27);
        button.FlatAppearance.BorderColor = Line;
        button.Click += (_, _) => action();
        return button;
    }

    protected ComboBox Choose(int x, int y, int width) =>
        Put(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Text1, MaxDropDownItems = 24 }, x, y, width, 24);

    protected NumericUpDown Number(int min, int max, int x, int y, int width = 52) =>
        Put(new NumericUpDown { Minimum = min, Maximum = max, BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle }, x, y, width, 24);

    protected CheckBox Check(string text, int x, int y, int width) => Put(new CheckBox { Text = text, AutoSize = false }, x, y, width, 22);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        _ = DwmSetWindowAttribute(Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape)
            return base.ProcessCmdKey(ref msg, keyData);
        Close();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _font.Dispose();
    }

    /// <summary>The dark scroll bars Windows' own dark windows have.</summary>
    protected static void DarkScrollBars(Control control) => _ = SetWindowTheme(control.Handle, "DarkMode_Explorer", null);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string app, string? idList);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
