namespace MiniMon;

/// <summary>The pictures of the hardware: what the window has of them, and Settings → Hardware pictures.</summary>
internal sealed partial class MainForm
{
    private readonly HardwarePictures _pictures;
    private PicturesForm? _picturesForm;

    /// <summary>What draws them.</summary>
    internal IPicturePainter Pictures => _pictures;

    /// <summary>Whether something has a place in the frame setup.</summary>
    private bool HasBox(GridItem item) => _settings.Look.Grid is { On: true } grid && grid.BoxOf(item) is not null;

    private bool HasPictures => Enum.GetValues<GridItem>().Any(i => PictureSet.PartOf(i) is not null && HasBox(i));

    /// <summary>The drives that have something in the frame setup, a bit each.</summary>
    private int DrivesShown => IsLive ? (1 << Drives.All.Count) - 1 : Enum.GetValues<GridItem>().Where(i => Drives.Has(i) && HasBox(i)).Aggregate(0, (all, i) => all | 1 << Drives.Of(i));

    private volatile int _wantedDrives; // the same for the sensor thread, which reads only these

    private void UpdateWantedDrives()
    {
        int before = _wantedDrives;
        _wantedDrives = DrivesShown | (_previewed is >= PicturePart.Drive1 and < PicturePart.Board and PicturePart drive ? 1 << drive - PicturePart.Drive1 : 0); // its model may turn by its activity
        if ((_wantedDrives & ~before) != 0)
            _wake.Set(); // they haven't been read until now
    }

    /// <summary>MiniMon searches for photos once there's somewhere to show them; but not before it knows which graphics card this is.</summary>
    private void UpdateNeedForPictures() => _pictures.Needed = HasReadings && !_closing &&
        (HasPictures || _picturesForm is not null || _settings.Look.Released.Any(id => Modules.PictureOf(id) is PicturePart part && _settings.Look.PictureOf(part).Released));

    /// <summary>Another picture, maybe of another shape, or the card's name: then the window has to fit it.</summary>
    private void PicturesChanged()
    {
        if (_closing || _readout is null)
            return;
        var now = ReadoutContents;
        if (_readout.Contents.Pictures != now.Pictures || _readout.Contents.Names != now.Names)
            FitAgain();
        Invalidate();
        RefreshModules();
    }

    // ---- the window ------------------------------------------------------------------------

    /// <summary>Settings → Hardware pictures.</summary>
    internal void ShowPictures()
    {
        if (_picturesForm is not null)
        {
            _picturesForm.Activate();
            return;
        }
        _picturesForm = new PicturesForm(_pictures, PaintPictureNow, () => HasPictures, () => UseReadyMade(ReadyMade.WithPictures), _scale) { Icon = Icon, TopMost = _settings.HoverOver };
        _picturesForm.FormClosed += (_, _) =>
        {
            _picturesForm = null;
            UpdateNeedForPictures();
        };
        _picturesForm.Show(this);
        UpdateNeedForPictures();
    }

    /// <summary>A picture in its color now, in the middle of an area.</summary>
    private void PaintPictureNow(Graphics g, Rectangle area, PicturePart part)
    {
        var look = _settings.Look;
        var shown = _pictures.ShownOf(part);
        g.Clear(Palette.Background);
        double zoom = Math.Min((area.Width - S(16)) / (double)shown.Width, (area.Height - S(16)) / (double)shown.Height);
        var size = new Size((int)(shown.Width * zoom), (int)(shown.Height * zoom));
        _pictures.Paint(g, new Rectangle(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height),
            shown, look.PictureOf(part), _view.Levels[part], look.WarmFrom, look.HotAbove, Palette);
    }
}
