namespace MiniMon;

/// <summary>The question about the task that starts MiniMon as administrator, for those who have it from before.</summary>
internal sealed partial class MainForm
{
    /// <summary>
    /// Once after the start: what the task costs, and a way out of it. "Keep it" is remembered. Closing the question isn't
    /// an answer, and neither is a task that couldn't be removed: then MiniMon asks again the next time it starts.
    /// </summary>
    private void AskAboutAdminTask()
    {
        // Settings that weren't read keep nothing, so the answer would be forgotten.
        if (_settings.Unread is not null || Environment.ProcessPath is not string program
            || !AdminTask.IsToAsk(OrdinaryRights.IsElevated, _settings.KeepAdminTask, program, AdminTask.Program, AdminTask.OthersCanChange))
            return;
        var page = AdminTask.Notice(program, out var stop, out var keep);
        var answer = TaskDialog.ShowDialog(this, page);
        if (answer == keep)
        {
            _settings.KeepAdminTask = true;
            _settings.Save();
        }
        else if (answer == stop)
        {
            if (AdminTask.Remove(program) is string why)
            {
                MessageBox.Show(this, $"The task couldn't be removed: {why}\n\nNothing is changed, and MiniMon asks again the next time it starts.", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            bool shortcutToo = AdminTask.RemoveShortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            MessageBox.Show(this, AdminTask.Removed(program, shortcutToo), "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
