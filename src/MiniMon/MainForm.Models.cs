using System.Diagnostics;

namespace MiniMon;

/// <summary>The hardware in 3D: it spins or tumbles, in the window and in the modules (see <see cref="ModelSpin"/>).</summary>
internal sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer _modelTimer = new() { Interval = 30 }; // as the live motherboard's
    private long _modelsMovedAt;
    private int _modelSteps;
    private bool _modelsCovered;

    internal HardwarePictures Hardware => _pictures;

    /// <summary>Whether things may move: Windows can be told that nothing is to.</summary>
    internal bool Animated => !_pictures.Stands;

    /// <summary>Whether something in 3D moves, in the window or a module: then those are drawn in the way that's quick enough for it.</summary>
    private bool ModelsMove => _settings is not null && Enum.GetValues<PicturePart>().Any(part => _settings.Look.PictureOf(part).Moves && IsPictured(part));

    /// <summary>Whether a part's picture is somewhere: in the window, or in its module.</summary>
    internal bool IsPictured(PicturePart part) =>
        Modules.With(part) is ModuleId module && _settings.Look.IsReleased(module) ? _settings.Look.PictureOf(part).Released : HasBox(PictureSet.ItemOf(part)) && !(part == PicturePart.Board && IsLive);

    /// <summary>Whether a picture is drawn over the finished window, many times a second, and not as a part of that.</summary>
    internal bool IsDrawnMoving(PictureNow picture) => SeeThrough && Animated && picture.Shown.IsModel && picture.Look.Moves;

    /// <summary>The models that move in the window itself.</summary>
    private List<PictureNow> MovingModels => !Animated || _closing ? [] : _readout.Pictured(_readoutOrigin, _view, Palette).Where(p => p.Shown.IsModel && p.Look.Moves).ToList();

    /// <summary>What <see cref="_surface"/> draws over the finished window each time.</summary>
    private void DrawMotion(int[] pixels, Size size, List<Rectangle> touched)
    {
        if (BoardMoves)
            DrawBoardMotion(pixels, size, touched);
        foreach (var model in MovingModels)
            _pictures.DrawModel(pixels, size, model, touched);
    }

    /// <summary>They only move while somebody can see it.</summary>
    private void UpdateModelMotion()
    {
        bool stands = !Animates;
        if (_pictures.Stands != stands)
        {
            _pictures.Stands = stands;
            Invalidate();
            RedrawModules(onlyGraphs: false);
        }
        bool moves = !_closing && !stands && (Visible && WindowState != FormWindowState.Minimized && ModelsMove || IsPreviewMoving);
        if (moves && !_modelTimer.Enabled)
            _modelsMovedAt = Stopwatch.GetTimestamp();
        _modelTimer.Enabled = moves;
    }

    /// <summary>How much a part has to do, 0 to 1: the memory by how full it is, a drive by its activity, and the motherboard by what's busier on it, the processor or the graphics card.</summary>
    private double BusyOf(PicturePart part) => (part switch
    {
        PicturePart.Gpu => _latest.GpuLoad,
        PicturePart.Ram => _latest.RamLoad,
        PicturePart.Cpu => _latest.CpuLoad,
        PicturePart.Board => Math.Max(_latest.GpuLoad ?? 0, _latest.CpuLoad ?? 0),
        _ => _latest.Drives[part - PicturePart.Drive1].Load,
    } ?? 0) / 100.0;

    /// <summary>The next step of all of them.</summary>
    private void MoveModels()
    {
        double seconds = Stopwatch.GetElapsedTime(_modelsMovedAt).TotalSeconds;
        _modelsMovedAt = Stopwatch.GetTimestamp();
        foreach (var part in Enum.GetValues<PicturePart>())
        {
            var its = _settings.Look.PictureOf(part);
            if (its.Moves)
                _pictures.Spin.Step(part, its, seconds, BusyOf(part));
        }
        bool look = _modelSteps++ % 15 == 0; // twice a second
        foreach (var module in _modules.Values)
            module.MoveModel();
        if (IsPreviewMoving)
            _appearance?.ModelMoved();
        var models = MovingModels;
        if (models.Count == 0)
            return;
        if (look)
            _modelsCovered = IsCovered(this, models.Select(m => m.Area).Aggregate(Rectangle.Union));
        if (_modelsCovered || _pictures.Hurried || _drawingScheduled)
            return;
        if (SeeThrough)
            _surface.Move(Handle);
        else if (_modelSteps % 2 == 0) // drawn by Windows' own means, which are slower
            foreach (var model in models)
                Invalidate(Rectangle.Inflate(model.Area, Surround.ReachOf(model.Look, model.Scale), Surround.ReachOf(model.Look, model.Scale)));
    }

    // ---- in Appearance ---------------------------------------------------------------------

    /// <summary>A part as it looks now, in the middle of an area, for the window where that's chosen.</summary>
    void IAppearanceHost.PaintPicture(Graphics g, Rectangle area, PicturePart part)
    {
        var look = _settings.Look;
        var its = look.PictureOf(part);
        var shown = _pictures.Shown(look)[part];
        g.Clear(Palette.Background);
        if (shown.Width <= 0)
            return;
        int around = (int)Math.Min(its.Around * _scale, Math.Min(area.Width, area.Height) / 4f);
        double zoom = Math.Min((area.Width - 2 * around - S(12)) / (double)shown.Width, (area.Height - 2 * around - S(12)) / (double)shown.Height);
        var size = new Size(Math.Max(1, (int)(shown.Width * zoom)), Math.Max(1, (int)(shown.Height * zoom)));
        var now = new PictureNow(part, new Rectangle(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height),
            shown, its, _view.Levels.Of(part, shown.IsModel), _scale, look.WarmFrom, look.HotAbove, Palette) { Busy = _view.Levels.Busy(part) };
        if (shown.IsModel)
        {
            _pictures.PaintModel(g, now);
            return;
        }
        _pictures.PaintAround(g, now);
        _pictures.Paint(g, now.Area, shown, its, now.Level, now.WarmFrom, now.HotAbove, Palette);
    }

    private PicturePart? _previewed;

    private bool IsPreviewMoving => _previewed is PicturePart part && _settings.Look.PictureOf(part).Moves;

    PicturePart? IAppearanceHost.Previewed
    {
        set
        {
            _previewed = value;
            UpdateWantedDrives();
            UpdateModelMotion();
        }
    }

    void IAppearanceHost.TurnModel(PicturePart part, double right, double down) => _pictures.Spin.Push(part, right, down);

    bool IAppearanceHost.Animated => Animates;
}
