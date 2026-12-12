using System.Drawing.Drawing2D;

namespace MiniMon;

/// <summary>What the minimal design's Settings button looks like.</summary>
internal enum GearType { Gear, Solid, Menu, Dots, VerticalDots, Sliders, Ring, Dot, None }

/// <summary>The Settings button: its type, and its size in px at 100% scaling.</summary>
internal readonly record struct GearShape(GearType Type, int Size)
{
    public static readonly GearShape Default = new(GearType.Gear, 14);
    public const int MinSize = 6, MaxSize = 24;
}

/// <summary>Draws the types of Settings button, except <see cref="GearType.Gear"/>, which is the ⚙ character.</summary>
internal static class GearIcon
{
    public static void Draw(Graphics g, RectangleF area, GearType type, Color color)
    {
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        float size = area.Width, x = area.Left + size / 2, y = area.Top + size / 2;
        float line = Math.Max(1, size * 0.13f);

        void Circle(float cx, float cy, float radius) => g.FillEllipse(brush, cx - radius, cy - radius, 2 * radius, 2 * radius);
        void Bar(float top) => g.FillRectangle(brush, area.Left, top - line / 2, size, line);

        switch (type)
        {
            case GearType.Solid:
                const int teeth = 8;
                var points = new List<PointF>();
                for (int i = 0; i < teeth; i++)
                {
                    foreach (var (at, reach) in new[] { (-0.30, 0.36), (-0.19, 0.5), (0.19, 0.5), (0.30, 0.36) })
                    {
                        double angle = (i + at) * 2 * Math.PI / teeth;
                        points.Add(new PointF(x + (float)(Math.Sin(angle) * reach * size), y - (float)(Math.Cos(angle) * reach * size)));
                    }
                }
                using (var path = new GraphicsPath(FillMode.Alternate))
                {
                    path.AddPolygon(points.ToArray());
                    float hole = size * 0.17f;
                    path.AddEllipse(x - hole, y - hole, 2 * hole, 2 * hole);
                    g.FillPath(brush, path);
                }
                break;
            case GearType.Menu:
                foreach (float at in new[] { -0.3f, 0, 0.3f })
                    Bar(y + at * size);
                break;
            case GearType.Dots:
                foreach (float at in new[] { -0.36f, 0, 0.36f })
                    Circle(x + at * size, y, size * 0.12f);
                break;
            case GearType.VerticalDots:
                foreach (float at in new[] { -0.36f, 0, 0.36f })
                    Circle(x, y + at * size, size * 0.12f);
                break;
            case GearType.Sliders:
                foreach (var (at, knob) in new[] { (-0.32f, 0.2f), (0f, -0.2f), (0.32f, 0.1f) })
                {
                    Bar(y + at * size);
                    Circle(x + knob * size, y + at * size, size * 0.14f);
                }
                break;
            case GearType.Ring:
                using (var pen = new Pen(color, line))
                    g.DrawEllipse(pen, x - size * 0.4f, y - size * 0.4f, size * 0.8f, size * 0.8f);
                break;
            case GearType.Dot:
                Circle(x, y, size * 0.3f);
                break;
        }
        g.SmoothingMode = smoothing;
    }
}
