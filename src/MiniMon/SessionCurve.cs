using System.Drawing.Drawing2D;
using System.Globalization;

namespace MiniMon;

/// <summary>How something went through a game session: a value for every so many seconds, NaN where there was none.</summary>
internal sealed record SessionCurve(int Step, float[] Values)
{
    /// <summary>"84,85,,90": short, and easy to read for others.</summary>
    public static string? Save(IEnumerable<float> values, string format)
    {
        var all = values.ToList();
        return all.All(float.IsNaN) ? null : string.Join(',', all.Select(v => float.IsNaN(v) ? "" : v.ToString(format, CultureInfo.InvariantCulture)));
    }

    public static SessionCurve? Parse(int step, string? text) => string.IsNullOrEmpty(text) || step <= 0 ? null
        : new SessionCurve(step, text.Split(',').Take(2 * CurveRecorder.Most).Select(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : float.NaN).ToArray());

    /// <summary>The value at a time, s; NaN if there's none.</summary>
    public float At(double seconds) => (int)(seconds / Step) is var i && seconds >= 0 && i < Values.Length ? Values[i] : float.NaN;
}

/// <summary>Collects a session's curves. However long it is they never take more than so many points: then they get half as close.</summary>
internal sealed class CurveRecorder
{
    public const int Most = 600;

    private sealed class Slot
    {
        public readonly double[] Sums = new double[3]; // FPS, GPU and CPU temperature
        public readonly int[] Counts = new int[3];

        public float this[int i] => Counts[i] == 0 ? float.NaN : (float)(Sums[i] / Counts[i]);

        public void Add(Slot other)
        {
            for (int i = 0; i < Sums.Length; i++)
                (Sums[i], Counts[i]) = (Sums[i] + other.Sums[i], Counts[i] + other.Counts[i]);
        }
    }

    private readonly List<Slot> _slots = new();

    /// <summary>Seconds from one point to the next.</summary>
    public int Step { get; private set; } = 2;

    public void AddFps(double seconds, float fps) => Add(seconds, 0, fps);

    public void AddTemperatures(double seconds, float? gpu, float? cpu)
    {
        Add(seconds, 1, gpu);
        Add(seconds, 2, cpu);
    }

    private void Add(double seconds, int what, float? value)
    {
        if (value is not float v || !float.IsFinite(v) || seconds < 0)
            return;
        while ((int)(seconds / Step) >= Most)
        {
            for (int i = 0; i < _slots.Count; i += 2)
            {
                if (i + 1 < _slots.Count)
                    _slots[i].Add(_slots[i + 1]);
                _slots[i / 2] = _slots[i];
            }
            _slots.RemoveRange((_slots.Count + 1) / 2, _slots.Count - (_slots.Count + 1) / 2);
            Step *= 2;
        }
        int at = (int)(seconds / Step);
        while (_slots.Count <= at)
            _slots.Add(new Slot());
        _slots[at].Sums[what] += v;
        _slots[at].Counts[what]++;
    }

    public string? Fps => SessionCurve.Save(_slots.Select(s => s[0]), "0.#");
    public string? GpuTemp => SessionCurve.Save(_slots.Select(s => s[1]), "0.#");
    public string? CpuTemp => SessionCurve.Save(_slots.Select(s => s[2]), "0.#");
}

/// <summary>
/// One or two sessions as graphs, below each other: FPS, and the temperatures. Two sessions are on top of
/// each other, both from their start. Pointing at them shows the values there.
/// </summary>
internal sealed class SessionChart : Control
{
    private static readonly Color Back = Color.FromArgb(0x2E, 0x2E, 0x31), Grid = Color.FromArgb(0x45, 0x45, 0x48),
        Text1 = Color.FromArgb(0xE6, 0xE6, 0xE6), Text2 = Color.FromArgb(0x96, 0x96, 0x9A);

    /// <summary>The session, or the newer of two; and the older.</summary>
    private static readonly Color Newer = Color.FromArgb(0x5A, 0xA9, 0xFF), Older = Color.FromArgb(0xF2, 0xA6, 0x4B);

    private readonly float _scale;
    private IReadOnlyList<GameSession> _sessions = Array.Empty<GameSession>();
    private List<Panel> _panels = new();
    private int _mouse = -1;

    private sealed record Panel(string Name, string Unit, float Share, List<(SessionCurve Curve, Color Color)> Curves);

    public SessionChart(float scale)
    {
        _scale = scale;
        BackColor = Back;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    /// <param name="sessions">One, or two with the older first; anything else shows nothing.</param>
    public void Show(IReadOnlyList<GameSession> sessions)
    {
        _sessions = sessions.Count is 1 or 2 ? sessions : Array.Empty<GameSession>();
        _panels = new List<Panel>();
        void Add(string name, string unit, float share, Func<GameSession, string?> text, Func<float, float> convert)
        {
            var curves = new List<(SessionCurve, Color)>();
            for (int i = 0; i < _sessions.Count; i++)
            {
                if (SessionCurve.Parse(_sessions[i].CurveStep, text(_sessions[i])) is { } curve)
                    curves.Add((curve with { Values = curve.Values.Select(convert).ToArray() }, i == _sessions.Count - 1 ? Newer : Older));
            }
            if (curves.Count > 0)
                _panels.Add(new Panel(name, unit, share, curves));
        }
        static float Degrees(float c) => View.Fahrenheit ? c * 9 / 5 + 32 : c;
        Add("FPS", "", 2, s => s.FpsCurve, v => v);
        Add("GPU temperature", "°", 1, s => s.GpuTempCurve, Degrees);
        Add("CPU temperature", "°", 1, s => s.CpuTempCurve, Degrees);
        _mouse = -1;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.X == _mouse)
            return;
        _mouse = e.X;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _mouse = -1;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Back);
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        if (_panels.Count == 0)
        {
            string text = _sessions.Count == 0 ? "Select a session to see how it went, or two to see them on top of each other."
                : "There are no graphs for this: they're recorded from version 1.8.";
            TextRenderer.DrawText(g, text, Font, ClientRectangle, Text2, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        int line = Font.Height, left = S(40), right = Width - S(10), top = S(6), bottom = Height - line - S(8), gap = S(8);
        double seconds = _panels.Max(p => p.Curves.Max(c => (double)c.Curve.Step * c.Curve.Values.Length));
        float X(double s) => left + (float)(s / seconds * (right - left));
        double pointed = _mouse >= left && _mouse <= right ? (_mouse - left) / (double)(right - left) * seconds : -1;

        // Which is which, if there are two.
        if (_sessions.Count == 2)
        {
            int x = left;
            foreach (var (session, color) in new[] { (_sessions[0], Older), (_sessions[1], Newer) })
            {
                string name = $"{session.Game}, {session.Started:d MMM HH:mm}";
                using var brush = new SolidBrush(color);
                g.FillRectangle(brush, x, top + line / 2 - S(1), S(14), S(3));
                TextRenderer.DrawText(g, name, Font, new Point(x + S(20), top), Text1, flags);
                x += S(44) + TextRenderer.MeasureText(name, Font, Size.Empty, flags).Width;
            }
            top += line + S(6);
        }

        float shares = _panels.Sum(p => p.Share);
        int room = bottom - top - (gap + line) * _panels.Count + gap, y = top;
        foreach (var panel in _panels)
        {
            // The name, and the values where the mouse is.
            int end = left + TextRenderer.MeasureText(g, panel.Name, Font, Size.Empty, flags).Width + S(12);
            TextRenderer.DrawText(g, panel.Name, Font, new Point(left, y), Text2, flags);
            if (pointed >= 0)
            {
                foreach (var (curve, color) in panel.Curves)
                {
                    string value = curve.At(pointed) is var v && float.IsNaN(v) ? View.Missing : $"{v:0}{panel.Unit}";
                    TextRenderer.DrawText(g, value, Font, new Point(end, y), color, flags);
                    end += TextRenderer.MeasureText(g, value, Font, Size.Empty, flags).Width + S(12);
                }
            }
            y += line;
            var area = new Rectangle(left, y, right - left, Math.Max(S(20), (int)(room * panel.Share / shares)));
            PaintPanel(g, panel, area, X, pointed, flags);
            y = area.Bottom + gap;
        }

        // Minutes since the start, at round numbers.
        int every = new[] { 1, 2, 5, 10, 15, 30, 60, 120, 240 }.FirstOrDefault(m => m * 60 / seconds * (right - left) >= S(60), 480);
        for (int minute = 0; minute * 60 <= seconds; minute += every)
        {
            string text = minute == 0 ? "Start" : minute < 60 || every < 60 && minute % 60 != 0 ? $"{minute} min" : $"{minute / 60} h";
            int width = TextRenderer.MeasureText(g, text, Font, Size.Empty, flags).Width, x = (int)X(minute * 60);
            if (x + width / 2 <= right + S(8))
                TextRenderer.DrawText(g, text, Font, new Point(minute == 0 ? left : x - width / 2, Height - line - S(4)), Text2, flags);
        }
    }

    private void PaintPanel(Graphics g, Panel panel, Rectangle area, Func<double, float> x, double pointed, TextFormatFlags flags)
    {
        var values = panel.Curves.SelectMany(c => c.Curve.Values).Where(v => !float.IsNaN(v)).ToList();
        // FPS from 0, so a difference looks as large as it is; temperatures around what they were.
        float low = values.Min(), high = values.Max();
        (low, high) = panel.Unit.Length == 0 ? (0, Math.Max(30, high * 1.05f)) : (MathF.Floor((low - 4) / 5) * 5, MathF.Ceiling((high + 2) / 5) * 5);
        float Y(float v) => area.Bottom - (v - low) / Math.Max(1, high - low) * area.Height;

        g.SmoothingMode = SmoothingMode.None;
        using (var pen = new Pen(Grid))
        {
            float step = new[] { 5f, 10, 20, 25, 50, 100, 200, 500 }.FirstOrDefault(s => s / Math.Max(1, high - low) * area.Height >= S(24), 1000);
            for (float v = MathF.Ceiling(low / step) * step; v <= high; v += step)
            {
                int at = (int)Y(v);
                g.DrawLine(pen, area.Left, at, area.Right, at);
                TextRenderer.DrawText(g, $"{v:0}{panel.Unit}", Font, new Rectangle(0, at - Font.Height / 2, area.Left - S(6), Font.Height), Text2, flags | TextFormatFlags.Right);
            }
            if (pointed >= 0)
            {
                using var mark = new Pen(Text2);
                g.DrawLine(mark, x(pointed), area.Top, x(pointed), area.Bottom);
            }
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var (curve, color) in panel.Curves)
        {
            using var pen = new Pen(color, 1.6f * _scale) { LineJoin = LineJoin.Round };
            using var dot = new SolidBrush(color);
            var run = new List<PointF>();
            void Draw()
            {
                if (run.Count > 1)
                    g.DrawLines(pen, run.ToArray());
                else if (run.Count == 1)
                    g.FillEllipse(dot, run[0].X - _scale, run[0].Y - _scale, 2 * _scale, 2 * _scale);
                run.Clear();
            }
            for (int i = 0; i < curve.Values.Length; i++)
            {
                if (float.IsNaN(curve.Values[i]))
                    Draw(); // a gap: the game was behind something else
                else
                    run.Add(new PointF(x((i + 0.5) * curve.Step), Y(curve.Values[i])));
            }
            Draw();
            if (pointed >= 0 && curve.At(pointed) is var here && !float.IsNaN(here))
                g.FillEllipse(dot, x(pointed) - S(3), Y(here) - S(3), S(6), S(6));
        }
        g.SmoothingMode = SmoothingMode.None;
    }
}
