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
    private int DrivesShown => Enum.GetValues<GridItem>().Where(i => Drives.Has(i) && HasBox(i)).Aggregate(0, (all, i) => all | 1 << Drives.Of(i));

    private volatile int _wantedDrives; // the same for the sensor thread, which reads only these

    private void UpdateWantedDrives()
    {
        int before = _wantedDrives;
        _wantedDrives = DrivesShown;
        if ((_wantedDrives & ~before) != 0)
            _wake.Set(); // they haven't been read until now
    }

    /// <summary>Another picture, maybe of another shape, or the card's name: then the window has to fit it.</summary>
    private void PicturesChanged()
    {
        if (_closing || _readout is null)
            return;
        var now = ReadoutContents;
        if (_readout.Contents.Pictures != now.Pictures || _readout.Contents.Names != now.Names)
            FitToReadout();
        Invalidate();
        RefreshModules();
    }

    // ---- whether there's a temperature for the memory --------------------------------------

    /// <summary>The memory has no thermometer, which a ready-made profile with pictures arranges for.</summary>
    private bool _noRamTemp;
    private long? _readingSince;

    /// <summary>That there is one is known at once, and that there's none after a while: some sensors take time to start.</summary>
    private void LookForRamTemp(View view)
    {
        long now = Environment.TickCount64;
        bool none = view.Levels.RamTemp is null && (_noRamTemp || now - (_readingSince ??= now) > 20_000);
        if (none == _noRamTemp)
            return;
        _noRamTemp = none;
        if (ReadyMade.HasPictures(_settings.ReadyProfile))
            ReadoutChanged();
    }

    // ---- the window ------------------------------------------------------------------------

    /// <summary>Settings → Hardware pictures.</summary>
    private void ShowPictures()
    {
        if (_picturesForm is not null)
        {
            _picturesForm.Activate();
            return;
        }
        if (!_settings.PicturesAsked)
        {
            _settings.PicturesAsked = true;
            _settings.Save();
        }
        _picturesForm = new PicturesForm(_pictures, PaintPictureNow, () => HasPictures, () => UseReadyMade(ReadyMade.WithPictures), _scale) { Icon = Icon, TopMost = _settings.HoverOver };
        _picturesForm.FormClosed += (_, _) => _picturesForm = null;
        _picturesForm.Show(this);
    }

    /// <summary>A profile with pictures was chosen: the first time, the user is asked where they're to come from. Until then they're drawn.</summary>
    private void AskForPictures()
    {
        if (!_settings.PicturesOn && !_settings.PicturesAsked)
            ShowPictures();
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
            shown, look.Pictures, _view.Levels[part], look.WarmFrom, look.HotAbove, Palette);
    }
}
