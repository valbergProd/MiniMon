namespace MiniMon;

/// <summary>Settings → Sound alerts: what to play a sound for, and which.</summary>
internal sealed class SoundAlertsForm : DarkForm
{
    private const string None = "No sound";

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
        Press("Import sounds…", 16, 362, 120, Import);
        Press("Close", 378, 362, 76, Close);
        FillSounds();
    }

    private void AddSound(Alert alert, int y)
    {
        var sound = Choose(206, y, 190);
        sound.SelectedIndexChanged += (_, _) =>
        {
            if (_filling)
                return;
            string name = sound.SelectedIndex > 0 ? (string)sound.SelectedItem! : "";
            Keep(() => _settings.SetSound(alert, _settings.SoundOf(alert) with { Sound = name }));
            Sounds.Play(name, _settings.SoundVolume);
        };
        _sounds.Add((alert, sound));
        Press("▶", 402, y - 1, 52, () => Sounds.Play(_settings.SoundOf(alert).Sound, _settings.SoundVolume));
    }

    private void FillSounds()
    {
        _filling = true;
        var all = Sounds.Standard.Concat(Sounds.Own).Cast<object>().ToArray();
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

    private void Import()
    {
        using var dialog = new OpenFileDialog { Title = "Import sounds", Filter = Sounds.FileTypes, Multiselect = true, RestoreDirectory = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        foreach (var file in dialog.FileNames)
        {
            try { Sounds.Import(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"Couldn't import {Path.GetFileName(file)}: {e.Message}", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        FillSounds();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _tip.Dispose();
    }
}
