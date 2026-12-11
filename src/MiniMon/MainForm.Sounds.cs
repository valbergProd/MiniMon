namespace MiniMon;

/// <summary>Settings → Sound alerts (see <see cref="SoundAlerts"/>).</summary>
internal sealed partial class MainForm
{
    private readonly SoundAlerts _alerts;
    private SoundAlertsForm? _soundAlerts; // while it's open

    private void ShowSoundAlerts()
    {
        if (_soundAlerts is not null)
        {
            _soundAlerts.Activate();
            return;
        }
        _soundAlerts = new SoundAlertsForm(_settings, _scale) { Icon = Icon, TopMost = _settings.HoverOver };
        _soundAlerts.FormClosed += (_, _) => _soundAlerts = null;
        _soundAlerts.Show(this);
    }
}
