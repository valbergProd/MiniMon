using System.Drawing.Drawing2D;

namespace MiniMon;

/// <summary>The hardware in 3D, and what goes around the pictures: an outline, a glow.</summary>
internal sealed partial class HardwarePictures
{
    /// <summary>How each model is turned.</summary>
    public ModelSpin Spin { get; } = new();

    /// <summary>They stand still: animations are off in Windows.</summary>
    public bool Stands { get; set; }

    private readonly Dictionary<string, Model3D> _models = [];
    private readonly List<(PicturePart Part, Size Size, ModelCanvas Canvas, long Used)> _canvases = []; // those used last at the end
    private const int MostCanvases = 14; // one for each part, in the window or a module, and the one in Appearance; and those of another size while that changes

    /// <summary>For a readout: each part as its look says.</summary>
    public PictureSet Shown(Look look)
    {
        ShownPicture Of(PicturePart part)
        {
            var (picture, its) = (ShownOf(part), look.PictureOf(part));
            if (picture.Width <= 0)
                return picture;
            if (its.Shape != PictureShape.Flat)
            {
                var room = ModelOf(part, its.Shape).Model.Proportions(its.Random);
                picture = new ShownPicture(ModelOf(part, its.Shape).Id, room.Width, room.Height) { IsModel = true };
            }
            return picture with { Percent = its.Size, Around = its.Around };
        }
        return new(Of(PicturePart.Gpu), Of(PicturePart.Ram), Of(PicturePart.Cpu), look.Pictures.Size)
        {
            Drives = PerDrive<ShownPicture>.Of(i => Of(PicturePart.Drive1 + i)),
            Board = Of(PicturePart.Board),
        };
    }

    /// <summary>A part's model. It's made when it's shown for the first time.</summary>
    private (string Id, Model3D Model) ModelOf(PicturePart part, PictureShape shape)
    {
        var (its, picture) = (this[part], ShownOf(part));
        // A drawing given a thickness wouldn't be as good as the model of it.
        bool own = shape == PictureShape.Solid && PictureStore.IsId(picture.Id) && Source(picture.Id) is not null || its is null;
        string id = own ? "3D " + picture.Id : "3D " + Drawings.IdOf(its!);
        if (_models.TryGetValue(id, out var ready))
            return (id, ready);
        if (_models.Count > 24)
            _models.Clear();
        var model = own ? ModelMaker.OfPicture(Source(picture.Id)!, its) : ModelMaker.Of(its!);
        _tidy.Stop();
        _tidy.Start();
        return (id, _models[id] = model);
    }

    private (ModelCanvas Canvas, bool Again)? Draw(PictureNow now)
    {
        if (now.Area.Width < 2 || now.Area.Height < 2 || now.Look.Shape == PictureShape.Flat || ShownOf(now.Part).Width <= 0)
            return null;
        var model = ModelOf(now.Part, now.Look.Shape).Model;
        int at = _canvases.FindIndex(c => c.Part == now.Part && c.Size == now.Area.Size);
        var canvas = at >= 0 ? _canvases[at].Canvas : new ModelCanvas();
        if (at >= 0)
            _canvases.RemoveAt(at);
        else
        {
            _tidy.Stop();
            _tidy.Start();
        }
        _canvases.Add((now.Part, now.Area.Size, canvas, Environment.TickCount64));
        if (_canvases.Count > MostCanvases)
        {
            _canvases[0].Canvas.Dispose();
            _canvases.RemoveAt(0);
        }
        bool again = canvas.Draw(model, Spin.PoseOf(now.Part, now.Look, Stands), model.Wheels.Length > 0 ? Spin.WheelsOf(now.Part) : 0, now);
        return (canvas, again);
    }

    /// <summary>Those a window had while it was made larger or smaller: they take a lot of memory. Each part keeps the one used last.</summary>
    private void ForgetSizes()
    {
        long now = Environment.TickCount64;
        for (int i = _canvases.Count - 2; i >= 0; i--)
        {
            var its = _canvases[i];
            if (now - its.Used < 3000 || _canvases.FindLastIndex(c => c.Part == its.Part) == i)
                continue;
            its.Canvas.Dispose();
            _canvases.RemoveAt(i);
        }
    }

    public void PaintModel(Graphics g, PictureNow now)
    {
        if (Draw(now) is not var (canvas, again))
            return;
        var bitmap = canvas.Bitmap(again);
        var before = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor; // pixel for pixel
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bitmap, new Rectangle(now.Area.X - canvas.Reach, now.Area.Y - canvas.Reach, bitmap.Width, bitmap.Height));
        g.Restore(before);
    }

    /// <summary>Draws a model straight into a finished window (see <see cref="LayeredSurface.Moving"/>).</summary>
    public void DrawModel(int[] pixels, Size size, PictureNow now, List<Rectangle> touched)
    {
        if (Draw(now) is var (canvas, _) && canvas.Over(pixels, size, new Point(now.Area.X - canvas.Reach, now.Area.Y - canvas.Reach)) is { Width: > 0, Height: > 0 } where)
            touched.Add(where);
    }

    public void PaintAround(Graphics g, PictureNow now)
    {
        int reach = Surround.ReachOf(now.Look, now.Scale);
        if (reach == 0 || now.Area.Width < 1 || now.Area.Height < 1)
            return;
        var state = g.Save();
        g.PixelOffsetMode = PixelOffsetMode.Half;
        Rectangle In(int width) => Rectangle.Inflate(now.Area, width, width);
        if (ReadyFor(now.Area.Size, now.Shown, out bool stretched) is { } ready)
        {
            if (stretched)
            {
                // The one it had is good enough while the window is being dragged larger or smaller.
                if (ready.Around is { } last)
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.DrawImage(last, In(ready.Reach * now.Area.Width / Math.Max(1, ready.Plain.Width)));
                }
            }
            else
            {
                var color = Tint.AroundOf(now.Level, now.Look, now.WarmFrom, now.HotAbove, now.Palette);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(ready.Surrounded(now.Look, now.Scale, reach, color), In(reach));
            }
        }
        g.Restore(state);
    }

    private void ForgetModels()
    {
        foreach (var its in _canvases)
            its.Canvas.Dispose();
        _canvases.Clear();
    }
}
