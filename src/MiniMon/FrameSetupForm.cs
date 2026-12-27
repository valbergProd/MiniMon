using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>Settings → Appearance → Frame setup → Edit boxes: the grid, with what's in each of its boxes.</summary>
internal sealed class FrameSetupForm : Form
{
    private static readonly Color Back = Color.FromArgb(0x20, 0x20, 0x22), Field = Color.FromArgb(0x2E, 0x2E, 0x31),
        Line = Color.FromArgb(0x60, 0x60, 0x66), Text1 = Color.FromArgb(0xE6, 0xE6, 0xE6), Text2 = Color.FromArgb(0x96, 0x96, 0x9A),
        Accent = Color.FromArgb(0x2F, 0x6F, 0xD6);

    private static readonly string[] Names = // as GridItem
    {
        "GPU name", "GPU temp", "GPU top temp", "GPU load", "VRAM used", "VRAM free",
        "RAM name", "RAM temp", "RAM top temp", "RAM used", "RAM free",
        "CPU name", "CPU temp", "CPU top temp", "CPU load",
        "FPS", "Status message",
    };

    private static string NameOf(GridItem item) => item switch
    {
        GridItem.GpuPicture => "GPU picture",
        GridItem.RamPicture => "RAM picture",
        GridItem.CpuPicture => "CPU picture",
        GridItem.BoardName => "Motherboard name",
        GridItem.BoardPicture => "Motherboard picture",
        _ when Drives.Has(item) => (Drives.Of(item) is int drive && drive < Drives.All.Count ? Drives.TitleOf(drive) : $"Drive {drive + 1}") + Drives.Kind(item) switch
        {
            GridItem.Drive1Name => " name", GridItem.Drive1Temp => " temp", GridItem.Drive1Load => " activity", GridItem.Drive1Used => " used", GridItem.Drive1Free => " free", _ => " picture",
        },
        _ => (int)item < Names.Length ? Names[(int)item] : Array.Find(Extras.All, e => e.Box == item)!.Name,
    };

    /// <summary>What's in a box. A drive is named once: "SSD C: activity, free".</summary>
    private static string NamesOf(IReadOnlyList<GridItem> items) => string.Join(", ", items.Select((item, i) =>
        i > 0 && Drives.Has(item) && Drives.Has(items[i - 1]) && Drives.Of(item) == Drives.Of(items[i - 1]) ? NameOf(item)[(NameOf(item).LastIndexOf(' ') + 1)..] : NameOf(item)));

    private sealed record Entry(GridItem Item, string Text)
    {
        public override string ToString() => Text;
    }

    private readonly FrameSetup _grid;
    private readonly Func<GridItem, bool> _isShown;
    private readonly IReadOnlyList<GridItem> _all;
    private readonly float _scale;
    private readonly NumericUpDown _rows, _columns, _span;
    private readonly Canvas _canvas;
    private readonly Label _title, _help;
    private readonly CheckedListBox _items;
    private (int Row, int Column) _selected;
    private bool _updating;

    /// <summary>The user changed the grid.</summary>
    public event Action? Changed;

    /// <param name="isShown">Whether something is shown at all (Settings → Readings and so on).</param>
    /// <param name="pictures">Whether the boxes can have pictures of the hardware, and the drives and the motherboard: the overlay's can't.</param>
    public FrameSetupForm(FrameSetup grid, Func<GridItem, bool> isShown, bool pictures, float scale)
    {
        _grid = grid;
        _isShown = isShown;
        _all = Enum.GetValues<GridItem>().Where(i => pictures ? !FrameSetup.IsOther(i) || (Drives.Has(i) ? Drives.Of(i) < Drives.All.Count : HardwareNames.Board is not null) : PictureSet.PartOf(i) is null && !FrameSetup.IsOther(i)).ToList();
        _scale = scale;
        Text = "Frame setup";
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        BackColor = Back;
        ForeColor = Text1;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(S(700), S(430));

        T Put<T>(T control, int x, int y, int width, int height) where T : Control
        {
            control.Bounds = new Rectangle(S(x), S(y), S(width), S(height));
            Controls.Add(control);
            return control;
        }
        void Caption(string text, int x, int y, int width) => Put(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft }, x, y, width, 24);
        NumericUpDown Number(int max, int x, int y) =>
            Put(new NumericUpDown { Minimum = 1, Maximum = max, BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle }, x, y, 46, 24);
        void Press(string text, int x, int y, int width, Action action)
        {
            var b = Put(new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Field }, x, y, width, 27);
            b.FlatAppearance.BorderColor = Line;
            b.Click += (_, _) => action();
        }

        Caption("Rows", 14, 12, 40);
        _rows = Number(FrameSetup.MaxRows, 56, 12);
        Caption("Columns", 122, 12, 58);
        _columns = Number(FrameSetup.MaxColumns, 182, 12);
        _rows.ValueChanged += (_, _) => Change(() => _grid.SetSize((int)_rows.Value, _grid.Columns));
        _columns.ValueChanged += (_, _) => Change(() => _grid.SetSize(_grid.Rows, (int)_columns.Value));

        _canvas = Put(new Canvas(this), 14, 46, 452, 330);
        _help = Put(new Label { ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft }, 14, 384, 452, 36);

        _title = Put(new Label { Font = new Font(Font, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft }, 480, 12, 206, 24);
        _items = Put(new CheckedListBox { CheckOnClick = true, BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.None, IntegralHeight = false }, 480, 38, 206, 306);
        _items.ItemCheck += (_, e) =>
        {
            if (_updating)
                return;
            var item = ((Entry)_items.Items[e.Index]).Item;
            bool put = e.NewValue == CheckState.Checked;
            BeginInvoke(() => // the list is filled in again, which can't be done in the middle of this
            {
                Change(() =>
                {
                    if (put)
                        _grid.Place(item, _selected.Row, _selected.Column);
                    else
                        _grid.Remove(item);
                });
                SelectItem(item);
            });
        };
        Press("▲", 480, 349, 34, () => MoveItem(-1));
        Press("▼", 518, 349, 34, () => MoveItem(1));
        Caption("Width", 596, 350, 44);
        _span = Number(FrameSetup.MaxColumns, 642, 350);
        _span.ValueChanged += (_, _) => Change(() => _grid.SetSpan(_selected.Row, _selected.Column, (int)_span.Value));
        Press("Close", 610, 390, 76, Close);

        FillIn();
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    private void Change(Action change)
    {
        if (_updating || IsDisposed)
            return;
        change();
        Changed?.Invoke();
        if (!IsDisposed)
            FillIn();
    }

    private void MoveItem(int by)
    {
        if (_items.SelectedItem is not Entry entry)
            return;
        Change(() => _grid.Move(entry.Item, _selected.Row, _selected.Column, by));
        SelectItem(entry.Item);
    }

    private void SelectItem(GridItem item)
    {
        if (!IsDisposed)
            _items.SelectedIndex = _items.Items.Cast<Entry>().ToList().FindIndex(e => e.Item == item);
    }

    private void SelectBox((int Row, int Column) box)
    {
        _selected = box;
        FillIn();
    }

    /// <summary>Shows the grid as it is now.</summary>
    public void FillIn()
    {
        // The selected box may be gone, or be part of a wider one now.
        int row = Math.Min(_selected.Row, _grid.Rows - 1);
        var box = _grid.Boxes(row).Last(b => b.Column <= _selected.Column);
        _selected = (row, box.Column);

        _updating = true;
        _rows.Value = _grid.Rows;
        _columns.Value = _grid.Columns;
        _span.Maximum = _grid.Columns - box.Column;
        _span.Value = box.Span;
        _title.Text = $"Box: row {row + 1}, column {box.Column + 1}";
        _help.Text = "Click a box to choose what's in it. Drag a box onto another to swap them." +
            (_grid.Flow ? "\nIn a window of another shape, MiniMon rearranges the parts." : "");
        _items.BeginUpdate();
        _items.Items.Clear();
        // What's in the box first, in its order.
        foreach (var item in box.Items.Concat(_all.Except(box.Items)))
        {
            bool here = box.Items.Contains(item);
            string where = _isShown(item) || PictureSet.PartOf(item) is not null ? "" : " (hidden)"; // a picture is shown once it has a place
            if (!here && _grid.BoxOf(item) is (int r, int c))
                where += $" – in {r + 1},{c + 1}";
            _items.Items.Add(new Entry(item, NameOf(item) + where), here);
        }
        _items.EndUpdate();
        _updating = false;
        _canvas.Invalidate();
    }

    /// <summary>The boxes, to click and drag.</summary>
    private sealed class Canvas : Control
    {
        private readonly FrameSetupForm _form;
        private (int Row, int Column)? _pressed, _over;

        public Canvas(FrameSetupForm form)
        {
            _form = form;
            DoubleBuffered = true;
        }

        private IEnumerable<(int Row, int Column, IReadOnlyList<GridItem> Items, Rectangle Area)> Boxes()
        {
            var grid = _form._grid;
            int X(int c) => c * (Width - 1) / grid.Columns;
            int Y(int r) => r * (Height - 1) / grid.Rows;
            for (int r = 0; r < grid.Rows; r++)
            {
                foreach (var (c, span, items) in grid.Boxes(r))
                    yield return (r, c, items, Rectangle.FromLTRB(X(c), Y(r), X(c + span), Y(r + 1)));
            }
        }

        private (int Row, int Column)? BoxAt(Point p)
        {
            foreach (var (r, c, _, area) in Boxes())
            {
                if (area.Contains(p))
                    return (r, c);
            }
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int inset = _form.S(3);
            foreach (var (r, c, items, area) in Boxes())
            {
                var box = Rectangle.Inflate(area, -inset, -inset);
                bool selected = _form._selected == (r, c), target = _pressed is not null && _pressed != _over && _over == (r, c);
                using (var back = new SolidBrush(target ? Accent : Field))
                    g.FillRectangle(back, box);
                using (var edge = new Pen(selected ? Accent : Line, selected ? 2 : 1) { Alignment = PenAlignment.Inset })
                    g.DrawRectangle(edge, box);
                var text = Rectangle.Inflate(box, -inset, -inset);
                TextRenderer.DrawText(g, items.Count == 0 ? "empty" : NamesOf(items), Font, text, items.Count == 0 ? Text2 : Text1,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || BoxAt(e.Location) is not { } box)
                return;
            _pressed = _over = box;
            _form.SelectBox(box);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressed is null)
                return;
            _over = BoxAt(e.Location);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var from = _pressed;
            _pressed = _over = null;
            if (from is { } a && BoxAt(e.Location) is { } b && a != b)
            {
                _form.Change(() => _form._grid.Swap(a, b));
                _form.SelectBox(b);
            }
            Invalidate();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        _ = DwmSetWindowAttribute(Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape)
            return base.ProcessCmdKey(ref msg, keyData);
        Close();
        return true;
    }
}
