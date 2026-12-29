using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>The live motherboard: what's on it, and how it moves (see <see cref="BoardMap"/>).</summary>
internal sealed partial class MainForm
{
    private readonly BoardMap _board = new();
    private readonly System.Windows.Forms.Timer _boardTimer = new() { Interval = 30 }; // Windows' timer goes in steps of 15.6 ms: that's every other
    private volatile bool _wantsBoard; // for the sensor thread
    private string _boardKey = ""; // what it showed when it was drawn last
    private long _boardMovedAt;
    private int _boardSteps, _withoutFan;
    private bool _boardCovered;
    private BoardForm? _boardForm;
    private readonly Dictionary<BoardSpot, int> _boardLevels = new(); // the level each part is at: low, medium or high
    private readonly Dictionary<BoardSpot, long> _shakes = new(); // the parts that shake, and until when

    /// <summary>Whether the motherboard's picture is a live one.</summary>
    internal bool IsLive => _settings.Look.Board.Live && HasBox(GridItem.BoardPicture);

    /// <summary>What's read for it, whether or not it's shown elsewhere, too.</summary>
    private const Reading BoardExtras = Reading.NetDown | Reading.NetUp | Reading.GpuFan;

    /// <summary>Whether it's a value that the live motherboard has: then it needs no box of its own.</summary>
    private bool IsOnBoard(GridItem item) => IsLive && item is GridItem.GpuTemp or GridItem.GpuLoad or GridItem.RamTemp or GridItem.RamFree or GridItem.RamMemory
        or GridItem.CpuTemp or GridItem.CpuLoad or GridItem.NetDown or GridItem.NetUp or GridItem.GpuFan;

    // ---- what's on it ----------------------------------------------------------------------

    /// <summary>What the graphics card's own fan is called among the others: the motherboard doesn't know of it.</summary>
    private const string CardFan = "GPU Fan";

    /// <summary>What a fan is called: what the user says, or what the sensor says, only nicer.</summary>
    internal string FanName(string fan) => _settings.FanNames.GetValueOrDefault(fan) is { Length: > 0 } own ? own : BoardSensors.NameOf(fan);

    /// <summary>The fans that are shown: those the user has given an empty name aren't.</summary>
    private List<string> ShownFans => _settings.BoardSeen.Fans.Where(f => _settings.FanNames.GetValueOrDefault(f) != "").Take(BoardHas.MostFans).ToList();

    /// <summary>Where everything is: the user's places, and MiniMon's for the rest.</summary>
    internal BoardPlan PlanOfBoard(BoardLook look)
    {
        var (picture, family) = _pictures.BoardFromAbove;
        var seen = _settings.BoardSeen;
        var texts = _settings.Look.BoardTexts;
        return BoardPlan.Of(picture, family, _pictures.Parts, new BoardHas(seen.Chipset, seen.Power, ShownFans.Count), look,
            spot => _settings.BoardPlaces.TryGetValue(PlaceKey(picture, family, spot), out var own) ? own : null,
            spot => look.TextScale * Math.Clamp(texts.Of(spot).Size, BoardText.MinSize, BoardText.MaxSize) / 100f);
    }

    /// <summary>The same place in another picture would be somewhere else, so it goes with that. All drawings of a size are alike.</summary>
    internal static string PlaceKey(ShownPicture picture, string family, BoardSpot spot) => $"{(PictureStore.IsId(picture.Id) ? picture.Id : family)}.{spot}";

    /// <summary>All that it shows now.</summary>
    internal BoardNow OnBoard(BoardPlan plan, BoardLook board)
    {
        var (look, view) = (_settings.Look, _view);
        // As the values are elsewhere in the window; those that aren't known, or aren't shown, are left out.
        string Text(params (GridItem? Item, Display Value)[] values) => string.Join("   ", values
            .Where(v => v.Value is { Tone: not Tone.Missing, Text.Length: > 0 } && (v.Item is not GridItem item || IsShown(item))).Select(v => v.Value.Text));
        var spots = new List<SpotNow>();
        foreach (var spot in plan.Places.Keys.Where(s => s is not (BoardSpot.Network or BoardSpot.Fans)).Order())
        {
            var part = BoardPlan.PartOf(spot);
            var level = LevelOf(spot);
            var picture = part is PicturePart shown and not PicturePart.Ram ? _pictures.ShownOf(shown) : default;
            string text;
            switch (spot)
            {
                case BoardSpot.Cpu:
                    text = Text((GridItem.CpuTemp, view.CpuTemp), (GridItem.CpuLoad, view.CpuLoad));
                    break;
                case BoardSpot.Gpu:
                    text = Text((GridItem.GpuTemp, view.GpuTemp), (GridItem.GpuLoad, view.GpuLoad));
                    if (_pictures[PicturePart.Gpu] is { Kind: PictureKind.Processor })
                        (picture, text) = (default, text.Length > 0 ? "Graphics   " + text : ""); // it's in the processor, which has its picture
                    else if (_pictures[PicturePart.Gpu] is { Kind: PictureKind.Laptop })
                        picture = new(Drawings.IdOf(HardwareParts.AnyChip), Drawings.SizeOf(HardwareParts.AnyChip).Width, Drawings.SizeOf(HardwareParts.AnyChip).Height);
                    break;
                case BoardSpot.Ram:
                    text = Text((GridItem.RamTemp, view.RamTemp), IsShown(GridItem.RamFree) ? (GridItem.RamFree, view.RamFree) : (GridItem.RamMemory, view.RamMemory));
                    break;
                case BoardSpot.Chipset:
                case BoardSpot.Power:
                    text = $"{NameOf(spot)} {(level.Temp is int warm ? View.Degrees(warm) : View.Missing)}";
                    break;
                default:
                    var drive = view.Drives[spot - BoardSpot.Drive1];
                    text = Text((null, drive.Temp), (null, drive.Free));
                    break;
            }
            // Its picture looks as it does elsewhere in the window: with its own outline and glow, if it has them.
            var own = part is PicturePart pictured ? look.PictureOf(pictured) : look.Pictures;
            var color = Tint.ColorOf(level, own, look.WarmFrom, look.HotAbove, Palette);
            spots.Add(new SpotNow(spot, picture, level, color ?? Palette.Peak, text) { Look = own, Busy = part is PicturePart busy ? view.Levels.Busy(busy) : null });
        }
        var ram = _pictures[PicturePart.Ram];
        string slots = ram?.Slots is { Length: >= 1 and <= 8 } known && known.Contains('1') ? known : new string('1', Math.Clamp(ram?.Count ?? 2, 1, 4));
        string Speed(LookColor what, float? value) => Extras.Text(Extras.Of(what)!, value, 1);
        return new BoardNow(plan, board, look.Pictures, look.Text, Palette, look.WarmFrom, look.HotAbove, spots.ToArray(), slots,
            ShownFans.Select(f => new FanNow(f, FanName(f), SpeedOf(f))).ToArray(), Speed(LookColor.NetDown, _latest.Extra.NetDown), Speed(LookColor.NetUp, _latest.Extra.NetUp),
            look[LookColor.NetDown] ?? (Look.IsLight(Palette.Background) ? Color.FromArgb(0x1F, 0x5F, 0xA8) : Color.FromArgb(0x8F, 0xC7, 0xFF)), S(11))
        {
            // The card's own fans turn in its picture, if its fan is among those that are shown.
            CardFans = board.Moves && ShownFans.Contains(CardFan) && _pictures[PicturePart.Gpu] is { Kind: PictureKind.GraphicsCard } ? _pictures.CardFans : [],
            Shaking = board.Shakes ? _shakes.Where(s => s.Value > Environment.TickCount64).Select(s => s.Key).Order().ToArray() : [],
            Texts = look.BoardTexts,
            BoardPicture = look.PictureOf(PicturePart.Board),
        };
    }

    /// <summary>What a part's color goes by: its temperature and its load. The chipset and the power stage only have a temperature.</summary>
    private Level LevelOf(BoardSpot spot) => BoardPlan.PartOf(spot) is PicturePart its ? _view.Levels[its]
        : new Level(Whole(spot == BoardSpot.Chipset ? _latest.Board?.Chipset : spot == BoardSpot.Power ? _latest.Board?.Power : null), null);

    /// <summary>
    /// There are new readings: a part that's got to the next level shakes for a second, if the look says so. That's when its color
    /// has got to that of the level, too: from low to medium, or from medium to high.
    /// </summary>
    private void WatchLevels()
    {
        var look = _settings.Look;
        foreach (var spot in Enum.GetValues<BoardSpot>())
        {
            if (Tint.StepOf(LevelOf(spot), look.Pictures, look.WarmFrom, look.HotAbove) is not var (now, nearly))
                _boardLevels.Remove(spot);
            else if (!_boardLevels.TryGetValue(spot, out int was))
                _boardLevels[spot] = now; // it's where it was when MiniMon came to look
            else if (now > was)
            {
                _boardLevels[spot] = now;
                if (ShownBoard.Shakes)
                    _shakes[spot] = Environment.TickCount64 + (long)(BoardMotion.ShakesFor * 1000);
            }
            else if (nearly < was)
                _boardLevels[spot] = nearly;
        }
    }

    /// <summary>All of them shake for a second: to see what that's like.</summary>
    internal void ShakeBoard()
    {
        if (!ShownBoard.Shakes)
            return;
        foreach (var spot in Enum.GetValues<BoardSpot>())
            _shakes[spot] = Environment.TickCount64 + (long)(BoardMotion.ShakesFor * 1000);
        Invalidate();
    }

    /// <summary>Those that have shaken for long enough stand still again.</summary>
    private bool EndShakes()
    {
        var over = _shakes.Where(s => s.Value <= Environment.TickCount64).Select(s => s.Key).ToList();
        foreach (var spot in over)
            _shakes.Remove(spot);
        return over.Count > 0;
    }

    /// <summary>What something is called that isn't one of the parts with a picture.</summary>
    internal static string NameOf(BoardSpot spot) => spot switch
    {
        BoardSpot.Chipset => "Chipset", BoardSpot.Power => "Power stage", BoardSpot.Network => "Network", BoardSpot.Fans => "Fans", _ => spot.ToString(),
    };

    private static int? Whole(float? value) => value is float v ? (int)MathF.Round(v) : null;

    /// <summary>How fast a fan is: of its full speed if it's the graphics card's, or in turns a minute. Those are never still, so they're rounded.</summary>
    private string SpeedOf(string fan) => fan == CardFan ? _latest.Extra.GpuFan is float percent ? $"{percent:0}%" : View.Missing
        : TurnsOf(fan) is float turns ? string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(turns / 10) * 10:N0} rpm") : View.Missing;

    private float? TurnsOf(string fan) => fan == CardFan ? _latest.Extra.GpuFan * 30 // about: 3000 at full speed
        : _latest.Board?.Fans.Where(f => f.Name == fan).Select(f => (float?)f.Rpm).FirstOrDefault();

    /// <summary>The sensors know of something they didn't before, or don't know of something any more: there's more on the board then, or less.</summary>
    private void LookAtBoard(Readings r)
    {
        if (!IsLive)
            return;
        var seen = _settings.BoardSeen;
        // A fan that's there may stand still for now. One that has never turned is a connector that nothing is plugged into.
        var fans = r.Board is { } board ? board.Fans.Where(f => f.Rpm > 0 || seen.Fans.Contains(f.Name)).Select(f => f.Name) : r.LacksBoard ? [] : seen.Fans.Where(f => f != CardFan);
        _withoutFan = r.Extra.GpuFan is not null ? 0 : _withoutFan + 1; // it can fail now and then
        if (r.Extra.GpuFan is not null || seen.Fans.Contains(CardFan) && _withoutFan < 30)
            fans = fans.Append(CardFan);
        var now = new BoardSeen(r.Board?.Chipset is not null || seen.Chipset && !r.LacksBoard, r.Board?.Power is not null || seen.Power && !r.LacksBoard, fans.ToArray());
        if (now == seen)
            return;
        _settings.BoardSeen = now;
        _settings.Save();
        if (_readout.Contents.Pictures != ReadoutContents.Pictures)
            FitAgain();
        Invalidate();
    }

    // ---- the window for it -----------------------------------------------------------------

    /// <summary>Motherboard settings, in the menu.</summary>
    internal void ShowBoard()
    {
        if (_boardForm is not null)
        {
            _boardForm.Activate();
            return;
        }
        _boardForm = new BoardForm(this, _scale) { Icon = Icon, TopMost = _settings.HoverOver };
        _boardForm.FormClosed += (_, _) => _boardForm = null;
        _boardForm.Show(this);
    }

    /// <summary>How it looks: the window shows it at once.</summary>
    internal BoardLook LiveBoard
    {
        get => _settings.Look.Board;
        set
        {
            _settings.Look.Board = value;
            BoardEdited();
            ApplyTransparency(); // what moves is drawn another way
        }
    }

    /// <summary>How the texts on it look, where that's not as the window's.</summary>
    internal BoardTexts BoardTexts
    {
        get => _settings.Look.BoardTexts;
        set
        {
            _settings.Look.BoardTexts = value;
            BoardEdited();
        }
    }

    /// <summary>The font the texts on it have unless they have another.</summary>
    internal TextStyle BoardFont => _settings.Look.Text;

    /// <summary>How the picture of something on it looks; null is all of them. That's the same as elsewhere in the window: a part's picture is one picture.</summary>
    internal PictureLook BoardPicture(PicturePart? part) => part is PicturePart one ? _settings.Look.PictureOf(one) : _settings.Look.Pictures;

    /// <param name="change">Of all of them, it changes this one thing in each: what else one has of its own stays.</param>
    internal void ChangeBoardPicture(PicturePart? part, Func<PictureLook, PictureLook> change)
    {
        if (part is PicturePart one)
            _settings.Look.SetPicture(one, change(_settings.Look.PictureOf(one)));
        else
            _settings.Look.ChangePictures(change);
        BoardEdited();
    }

    /// <summary>How see-through the window's background is, in percent; all the way is none at all.</summary>
    internal int BoardBackground
    {
        get => _settings.Transparency;
        set
        {
            SetTransparency(Math.Clamp(value, 0, AppSettings.MaxTransparency), _settings.TextTransparency);
            _settings.Save();
            SyncMenuChecks();
            _boardForm?.Renew();
        }
    }

    /// <summary>The window's background color; null is the design's own.</summary>
    internal Color? BoardBackColor
    {
        get => _settings.Look[LookColor.Background];
        set
        {
            _settings.Look[LookColor.Background] = value;
            ApplyLook();
            BoardEdited();
        }
    }

    /// <summary>
    /// How thick the frame around the window is, px at 100% scaling; 0 for none. Around the live motherboard it fades with the last of the
    /// background, and isn't there without one (see <see cref="Chrome.FrameStrength"/>).
    /// </summary>
    internal int BoardFrame
    {
        get => _settings.Look.BorderWidth;
        set
        {
            _settings.Look.BorderWidth = Math.Clamp(value, 0, Look.MaxBorder);
            ApplyLook();
            BoardEdited();
        }
    }

    /// <summary>What the window's background is when it has no color of its own.</summary>
    internal Color BoardBackShown => Palette.Background;

    internal Func<string, Pixels?> PictureSource => _pictures.Source;

    /// <summary>All there is to show on it.</summary>
    internal IReadOnlyList<BoardSpot> BoardSpots => BoardPlan.SpotsOf(_pictures.Parts, new BoardHas(_settings.BoardSeen.Chipset, _settings.BoardSeen.Power, _settings.BoardSeen.Fans.Length)).ToList();

    /// <summary>What something on it is called in lists.</summary>
    internal string SpotName(BoardSpot spot) => spot switch
    {
        BoardSpot.Cpu => "Processor",
        BoardSpot.Ram => "Memory",
        BoardSpot.Gpu => _pictures[PicturePart.Gpu] is { Kind: PictureKind.GraphicsCard } ? "Graphics card" : "Graphics",
        >= BoardSpot.Drive1 and <= BoardSpot.Drive4 => Drives.TitleOf(spot - BoardSpot.Drive1),
        _ => NameOf(spot),
    };

    /// <summary>The fans the sensors know of, whether they're shown or not.</summary>
    internal IReadOnlyList<string> Fans => _settings.BoardSeen.Fans;

    internal bool ShowsFan(string fan) => _settings.FanNames.GetValueOrDefault(fan) != "";

    /// <param name="name">Null if it isn't to be shown. The sensor's own needn't be kept.</param>
    internal void NameFan(string fan, string? name)
    {
        name = name?.ReplaceLineEndings(" ").Trim();
        if (name is null)
            _settings.FanNames[fan] = "";
        else if (name.Length == 0 || name == BoardSensors.NameOf(fan))
            _settings.FanNames.Remove(fan);
        else
            _settings.FanNames[fan] = name;
        BoardEdited();
    }

    /// <param name="place">As it's seen: what's kept is the place it has before the look makes it larger or smaller.</param>
    internal void PutOnBoard(BoardPlan plan, BoardSpot spot, BoardPlace place) => _settings.BoardPlaces[PlaceKey(plan.Picture, plan.Family, spot)] = BoardPlan.Unsized(spot, place, _settings.Look.Board);

    /// <summary>Everything is where MiniMon thinks it is again, in this picture.</summary>
    internal void PutBack()
    {
        var (picture, family) = _pictures.BoardFromAbove;
        foreach (var spot in Enum.GetValues<BoardSpot>())
            _settings.BoardPlaces.Remove(PlaceKey(picture, family, spot));
        BoardEdited();
    }

    /// <summary>The user has changed something on it.</summary>
    internal void BoardEdited()
    {
        _settings.Save();
        if (_readout.Contents.Pictures != ReadoutContents.Pictures)
            FitAgain();
        Invalidate();
        _boardForm?.Renew();
    }

    /// <summary>Whether the board's fans and its own temperatures aren't there for a reason that the user can do something about.</summary>
    internal bool LacksSensors => IsLive && _latest.LacksBoard && SensorNeeds != Needs.Nothing;

    /// <summary>What to say about what's at a point on it: which product it is, and what it does if it isn't one.</summary>
    private string? BoardHint(Point p)
    {
        if (_board.SpotAt(p) is not BoardSpot spot || !IsLive)
            return null;
        if (spot is BoardSpot.Cpu && CpuTempNeeds != Needs.Nothing)
            return $"{_pictures[PicturePart.Cpu]?.Name}\n{NoCpuTemp}";
        return spot switch
        {
            BoardSpot.Chipset => "The chipset: most drives, USB and the network go through it.",
            BoardSpot.Power => "The power stage (VRM): it makes the processor's voltage.",
            BoardSpot.Network => "What the network brings in, and what goes out.",
            BoardSpot.Fans => LacksSensors ? $"Only the graphics card's fan: Windows only lets programs with administrator rights read the others.\nRight-click and choose \"{SensorsText.TrimEnd('…')}\"." : null,
            _ => BoardPlan.PartOf(spot) is PicturePart part && _pictures[part] is { } its ? spot >= BoardSpot.Drive1 ? $"{SpotName(spot)}: {its.Name}" : its.Name : null,
        };
    }

    // ---- drawing it ------------------------------------------------------------------------

    /// <summary>Whether anything on it is to move, or to shake. The classic design is drawn by Windows' own means, which are too slow for that.</summary>
    private bool BoardMoves => _minimal && IsLive && (_settings.Look.Board.Moves || _settings.Look.Board.Shakes);

    /// <summary>The board's look as it's shown: nothing moves or shakes where that can't be drawn, or while Windows is told not to animate.</summary>
    private BoardLook ShownBoard => _settings.Look.Board is var look && _minimal && IsLive && Animates ? look : look with { Moves = false, Shakes = false };

    /// <summary>Why nothing on it can move; null if it can.</summary>
    internal string? BoardStands => !_minimal ? "They stand still in the classic design." : !Animates ? "They stand still while animation effects are off in Windows." : null;

    private void PaintBoard(Graphics g)
    {
        if (_readout.Contents.Pictures is not { IsLive: true })
            return;
        foreach (var (_, area) in _readout.PictureAreas.Where(p => p.Part == PicturePart.Board))
        {
            var look = ShownBoard;
            var now = OnBoard(PlanOfBoard(look), look);
            _board.Paint(g, new Rectangle(area.Location + (Size)_readoutOrigin, area.Size), now, _pictures, _pictures.Source, _pictures.Hurried);
            _boardKey = now.Key;
            AimBoard();
        }
    }

    /// <summary>There are new readings: it's drawn again if that can be seen, and what moves gets faster or slower.</summary>
    private void BoardChanged()
    {
        if (!IsLive)
            return;
        AimBoard();
        WatchLevels();
        var look = ShownBoard;
        if (OnBoard(PlanOfBoard(look), look).Key != _boardKey)
            Invalidate();
        UpdateBoardMotion();
        _boardForm?.Renew();
    }

    /// <summary>How fast everything goes, by how busy it is.</summary>
    private void AimBoard()
    {
        double Busy(BoardSpot spot) => (spot switch
        {
            BoardSpot.Cpu or BoardSpot.Ram => _latest.CpuLoad,
            BoardSpot.Gpu => _latest.GpuLoad,
            >= BoardSpot.Drive1 and <= BoardSpot.Drive4 => _latest.Drives[spot - BoardSpot.Drive1].Load,
            _ => null,
        } ?? 0) / 100;
        // From nearly nothing to a gigabit is a long way: each step is ten times as much.
        static double Share(float? speed) => speed is > 0 and float mb ? Math.Log10(1 + mb * 500) / Math.Log10(1 + 125 * 500) : 0;
        double net = Math.Max(Share(_latest.Extra.NetDown), Share(_latest.Extra.NetUp));
        foreach (var wire in _board.Wires)
        {
            double busy = wire.To == BoardSpot.Chipset // whatever goes through it
                ? _board.Wires.Where(w => w.From == BoardSpot.Chipset).Select(w => Busy(w.To)).Append(net * 0.5).Max() : Busy(wire.To);
            _board.Motion.Aim(BoardMap.KeyOf(wire), BoardMotion.SpeedOf(busy));
        }
        _board.Motion.Aim("net down", BoardMotion.SpeedOf(Share(_latest.Extra.NetDown)));
        _board.Motion.Aim("net up", BoardMotion.SpeedOf(Share(_latest.Extra.NetUp)));
        foreach (string fan in ShownFans)
            _board.Motion.Aim($"fan {fan}", BoardMotion.TurnsOf(TurnsOf(fan) ?? 0));
        _board.Motion.Aim(BoardMap.CardFans, ShownFans.Contains(CardFan) ? BoardMotion.CardTurnsOf(TurnsOf(CardFan) ?? 0) : 0);
    }

    // ---- moving it -------------------------------------------------------------------------

    /// <summary>Whether Windows is to animate things at all: Settings → Accessibility → Visual effects.</summary>
    private static bool Animates => !SystemParametersInfoW(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out int on, 0) || on != 0;

    /// <summary>It only moves while somebody can see it.</summary>
    private void UpdateBoardMotion()
    {
        bool moves = !_closing && BoardMoves && Visible && WindowState != FormWindowState.Minimized && !_board.Area.IsEmpty && Animates && _board.Motion.IsMoving;
        if (moves && !_boardTimer.Enabled)
            (_boardMovedAt, _boardSteps) = (Stopwatch.GetTimestamp(), 0);
        _boardTimer.Enabled = moves;
    }

    private void MoveBoard()
    {
        double seconds = Stopwatch.GetElapsedTime(_boardMovedAt).TotalSeconds;
        _boardMovedAt = Stopwatch.GetTimestamp();
        if (_boardSteps++ % 15 == 0)
            _boardCovered = IsCovered(this, _board.Area);
        if (EndShakes())
            Invalidate(); // they're pieces of the board's picture again
        if (_boardCovered || _pictures.Hurried || _drawingScheduled)
            return;
        _board.Motion.Step(seconds);
        _surface.Move(Handle);
    }

    /// <summary>What <see cref="_surface"/> draws over the finished window each time.</summary>
    private void DrawBoardMotion(int[] pixels, Size size, List<Rectangle> touched)
    {
        if (!_pictures.Hurried)
            _board.Motion.Draw(pixels, size, _board.Area.Location, touched);
    }

    /// <summary>Whether another window hides all of an area in one of MiniMon's, or it's on another desktop, or Windows is locked. A window that can be seen through doesn't count.</summary>
    internal bool IsCovered(Form form, Rectangle area)
    {
        static bool IsCloaked(IntPtr window) => DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;
        if (IsCloaked(form.Handle) || IsWindowsLocked())
            return true;
        area = form.RectangleToScreen(area);
        var above = GetWindow(form.Handle, GW_HWNDPREV);
        for (int i = 0; above != IntPtr.Zero && i < 256; i++, above = GetWindow(above, GW_HWNDPREV))
        {
            if (IsWindowVisible(above) && !IsIconic(above) && GetWindowRect(above, out var r) && Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom).Contains(area)
                && (GetWindowLong(above, GWL_EXSTYLE) & WS_EX_LAYERED) == 0 && !WindowLayer.IsClickThrough(above) && !IsCloaked(above))
                return true;
        }
        return false;
    }

    /// <summary>Whether Windows shows its lock screen, or asks for permission: other programs can't get at what's on the screen then.</summary>
    private static bool IsWindowsLocked()
    {
        var shown = OpenInputDesktop(0, false, 1 /* DESKTOP_READOBJECTS */);
        if (shown == IntPtr.Zero)
            return Marshal.GetLastWin32Error() == 5; // ERROR_ACCESS_DENIED
        CloseDesktop(shown);
        return false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr desktop);

    /// <summary>The look has changed: what's needed for a live motherboard is read, or no more.</summary>
    private void UpdateBoard()
    {
        bool live = IsLive;
        UpdateWanted();
        if (_wantsBoard != live)
        {
            _wantsBoard = live;
            _wake.Set();
        }
        if (!live)
        {
            _boardTimer.Stop();
            _boardForm?.Close();
            _board.Forget();
            _boardKey = "";
            _boardLevels.Clear();
            _shakes.Clear();
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfoW(uint action, uint parameter, out int value, uint change);
}
