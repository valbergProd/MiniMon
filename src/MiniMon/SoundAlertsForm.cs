namespace MiniMon;

/// <summary>Settings → Sound alerts: what to play a sound for, and which.</summary>
internal sealed class SoundAlertsForm : DarkForm
{
    private const string None = "No sound", ImportOwn = "Import your own…";

    /// <summary>A line in the list of sounds that says what kind comes next.</summary>
    private sealed record Heading(string Text)
    {
        public override string ToString() => Text;
    }

    private readonly AppSettings _settings;
    private readonly List<(Alert Alert, ComboBox Sound)> _sounds = new();
    private readonly ToolTip _tip = new();
    private bool _filling;

    public SoundAlertsForm(AppSettings settings, float scale) : base("MiniMon sound alerts", 470, 404, scale)
    {
        _settings = settings;
        var on = Check("Play sounds", 16, 14, 200);
        on.Checked = settings.SoundsOn;
        on.CheckedChanged += (_, _) => Keep(() => settings.SoundsOn = on.Checked);

        int y = 46;
        foreach (var (alert, name) in new[] { (Alert.Gpu, "GPU"), (Alert.Ram, "RAM"), (Alert.Cpu, "CPU") })
        {
            Say($"{name} is above", 16, y, 94);
            var above = Number(AlertSound.Lowest, AlertSound.Highest, 112, y);
            above.Value = Math.Clamp(settings.SoundOf(alert).Above, AlertSound.Lowest, AlertSound.Highest);
            above.ValueChanged += (_, _) => Keep(() => settings.SetSound(alert, settings.SoundOf(alert) with { Above = (int)above.Value }));
            Say("°C", 168, y, 24, dim: true);
            AddSound(alert, y);
            y += 31;
        }
        y += 8;
        foreach (var (alert, name, message) in new[] { (Alert.StatusOptimal, "Optimal", 0), (Alert.StatusMedium, "Medium load", 1), (Alert.StatusHeavy, "Heavy load", 2), (Alert.StatusWarning, "Warning", 3) })
        {
            _tip.SetToolTip(Say($"Status: {name}", 16, y, 180), settings.Look.Messages[message]);
            AddSound(alert, y);
            y += 31;
        }

        y += 8;
        var volume = Put(new PercentSlider(scale, Font, "Volume", 100) { BackColor = Back, Value = settings.SoundVolume }, 4, y, 300, 28);
        volume.Changed += percent => Keep(() => settings.SoundVolume = percent);
        var repeat = Check("Repeat every minute while it's too hot", 16, y + 32, 300);
        repeat.Checked = settings.SoundRepeat;
        repeat.CheckedChanged += (_, _) => Keep(() => settings.SoundRepeat = repeat.Checked);
        Press("Import sounds…", 16, 362, 120, () =>
        {
            Import();
            FillSounds();
        });
        Press("Close", 378, 362, 76, Close);
        FillSounds();
    }

    private void AddSound(Alert alert, int y)
    {
        var sound = Choose(206, y, 190);
        sound.DrawMode = DrawMode.OwnerDrawFixed;
        sound.MaxDropDownItems = 22;
        sound.DropDownWidth = (int)(sound.Width * 1.25);
        sound.DrawItem += DrawSound;
        int last = 0;
        sound.SelectedIndexChanged += (_, _) =>
        {
            int from = last;
            last = sound.SelectedIndex;
            if (_filling)
                return;
            if (sound.SelectedItem is Heading)
            {
                sound.SelectedIndex += sound.SelectedIndex < from ? -1 : 1; // on to what's next, the way it was going
                return;
            }
            if (sound.SelectedItem is ImportOwn)
            {
                // Not until the list has closed. Without a file, the sound it had stays.
                BeginInvoke(() =>
                {
                    if (Import() is string own)
                    {
                        Keep(() => _settings.SetSound(alert, _settings.SoundOf(alert) with { Sound = own }));
                        Sounds.Play(own, _settings.SoundVolume);
                    }
                    FillSounds();
                });
                return;
            }
            string name = sound.SelectedIndex > 0 ? (string)sound.SelectedItem! : "";
            Keep(() => _settings.SetSound(alert, _settings.SoundOf(alert) with { Sound = name }));
            Sounds.Play(name, _settings.SoundVolume);
        };
        _sounds.Add((alert, sound));
        Press("▶", 402, y - 1, 52, () => Sounds.Play(_settings.SoundOf(alert).Sound, _settings.SoundVolume));
    }

    private void DrawSound(object? sender, DrawItemEventArgs e)
    {
        var box = (ComboBox)sender!;
        if (e.Index < 0)
            return;
        bool heading = box.Items[e.Index] is Heading, chosen = (e.State & DrawItemState.Selected) != 0 && !heading;
        using (var back = new SolidBrush(chosen ? SystemColors.Highlight : box.BackColor))
            e.Graphics.FillRectangle(back, e.Bounds);
        var area = e.Bounds;
        int indent = heading || e.Index == 0 || (e.State & DrawItemState.ComboBoxEdit) != 0 ? 2 : box.ItemHeight / 2;
        area = Rectangle.FromLTRB(area.Left + indent, area.Top, area.Right, area.Bottom);
        using var bold = heading ? new Font(box.Font, FontStyle.Bold) : null;
        TextRenderer.DrawText(e.Graphics, box.Items[e.Index]!.ToString(), bold ?? box.Font, area, chosen ? SystemColors.HighlightText : heading ? Color.Gray : box.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void FillSounds()
    {
        _filling = true;
        var all = Sounds.General.Cast<object>().Prepend(new Heading("General"))
            .Append(new Heading("Your own")).Concat(Sounds.Own).Append(ImportOwn).ToArray();
        foreach (var (alert, box) in _sounds)
        {
            box.Items.Clear();
            box.Items.Add(None);
            box.Items.AddRange(all);
            box.SelectedIndex = Math.Max(0, box.Items.IndexOf(_settings.SoundOf(alert).Sound));
        }
        _filling = false;
    }

    private void Keep(Action change)
    {
        change();
        _settings.Save();
    }

    /// <summary>Asks for sound files and adds them.</summary>
    /// <returns>The first one's name, if any was added.</returns>
    private string? Import()
    {
        using var dialog = new OpenFileDialog { Title = "Import sounds", Filter = Sounds.FileTypes, Multiselect = true, RestoreDirectory = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return null;
        string? first = null;
        UseWaitCursor = true;
        foreach (var file in dialog.FileNames)
        {
            try
            {
                string added = Sounds.Import(file);
                first ??= added;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"Couldn't import {Path.GetFileName(file)}: {e.Message}", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        UseWaitCursor = false;
        return first;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _tip.Dispose();
    }
}
