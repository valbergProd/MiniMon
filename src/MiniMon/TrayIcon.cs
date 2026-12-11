using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>MiniMon's icon in the notification area: a number in a colored square.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon = new();
    private IntPtr _handle;
    private (string Number, Color Color, Size Size) _drawn;

    /// <summary>It was clicked.</summary>
    public event Action? Clicked;

    public TrayIcon(ContextMenuStrip menu)
    {
        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                Clicked?.Invoke();
        };
    }

    /// <summary>Shows a number, two or three digits, in a color, and a text when the mouse is held over it.</summary>
    public void Show(string number, Color color, string text)
    {
        var size = SystemInformation.SmallIconSize;
        if ((number, color, size) != _drawn)
        {
            _drawn = (number, color, size);
            var before = _handle;
            _handle = Draw(number, color, size);
            _icon.Icon = Icon.FromHandle(_handle);
            if (before != IntPtr.Zero)
                DestroyIcon(before);
        }
        text = text.Length > 127 ? text[..127] : text; // as long as Windows allows
        if (_icon.Text != text)
            _icon.Text = text;
        _icon.Visible = true;
    }

    /// <summary>A short message by the icon.</summary>
    public void Tell(string title, string text) => _icon.ShowBalloonTip(6000, title, text, ToolTipIcon.None);

    private static IntPtr Draw(string number, Color color, Size size)
    {
        using var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var square = Chrome.Rounded(new RectangleF(0, 0, size.Width - 0.5f, size.Height - 0.5f), size.Width * 0.2f))
            using (var fill = new SolidBrush(color))
                g.FillPath(fill, square);
            using var font = new Font("Segoe UI", size.Height * (number.Length < 3 ? 0.74f : 0.56f), FontStyle.Bold, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(Look.Contrast(color, Color.Black) >= Look.Contrast(color, Color.White) ? Color.FromArgb(0x10, 0x10, 0x10) : Color.White);
            using var centered = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(number, font, ink, new RectangleF(-2, 0, size.Width + 4, size.Height), centered);
        }
        return bitmap.GetHicon();
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_handle != IntPtr.Zero)
            DestroyIcon(_handle);
        _handle = IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
