namespace MiniMon;

/// <summary>Records how the chosen games run (see <see cref="GameSessions"/>): Settings → Game sessions.</summary>
internal sealed partial class MainForm
{
    private SessionRecorder? _session;
    private SessionsForm? _sessions; // while it's open
    private int _lastInFront; // the last process looked at

    /// <summary>After each reading: whether a chosen game has started or ended. It's noticed when it's in front, so nothing needs to be searched for.</summary>
    private void WatchGames(Readings r)
    {
        if (_session is not null)
        {
            _session.Add(r);
            if (_session.HasEnded)
                EndSession();
            return;
        }
        if (!_settings.RecordGames || _settings.Games.Count == 0)
            return;
        GetWindowThreadProcessId(GetForegroundWindow(), out int pid);
        if (pid == 0 || pid == _lastInFront)
            return;
        _lastInFront = pid;
        if (SessionRecorder.ProgramOf(pid) is not string program || !_settings.Games.Contains(Path.GetFileName(program), StringComparer.OrdinalIgnoreCase))
            return;
        _session = SessionRecorder.TryStart(pid, program);
        _fpsFailed = false;
        UpdateFps(); // frames are counted now, whether they're shown or not
    }

    /// <summary>Keeps what's been recorded, if it's anything.</summary>
    /// <param name="closing">MiniMon is: frames are no longer counted, whatever the settings say.</param>
    private void EndSession(bool closing = false)
    {
        if (_session is null)
            return;
        var session = _session.Finish(_settings.GpuName);
        _session.Dispose();
        _session = null;
        _lastInFront = 0;
        if (!closing)
            UpdateFps();
        if (session.Seconds < SessionRecorder.Shortest)
            return;
        bool kept = GameSessions.Add(session);
        _sessions?.Reload();
        _tray?.Tell(session.Game, kept ? SessionsForm.Summary(session) : $"{SessionsForm.Summary(session)}\nThis session couldn't be saved: MiniMon can't write to its file of sessions just now.");
    }

    private void ShowSessions()
    {
        if (_sessions is not null)
        {
            _sessions.Activate();
            return;
        }
        _sessions = new SessionsForm(_settings, _scale) { Icon = Icon, TopMost = _settings.HoverOver };
        _sessions.GamesChanged += () =>
        {
            _lastInFront = 0; // one that's already running counts, too
            _settings.Save();
        };
        _sessions.FormClosed += (_, _) => _sessions = null;
        _sessions.Show(this);
    }
}
