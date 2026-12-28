using System.ComponentModel;
using System.Diagnostics;

namespace MiniMon;

/// <summary>Which temperatures there are, and how to get the processor's: Windows keeps that one from programs without an administrator's rights.</summary>
internal sealed partial class MainForm
{
    // ---- those there are none of -----------------------------------------------------------

    private static readonly GridItem[] Temperatures = { GridItem.GpuTemp, GridItem.RamTemp, GridItem.CpuTemp };

    private readonly bool[] _without = new bool[Temperatures.Length]; // as far as is known
    private readonly int?[] _missed = new int?[Temperatures.Length];  // how many readings in a row, once there has been one
    private long? _readingSince;
    private volatile bool _sensorsOpen; // all but the memory's, which take a while to find

    /// <summary>Whether this is a temperature (or its peak) that the PC doesn't give. A ready-made profile with pictures shows another value large then, and not a dash.</summary>
    private bool IsMissing(GridItem item) => Array.IndexOf(Temperatures, item switch
    {
        GridItem.GpuTop => GridItem.GpuTemp, GridItem.RamTop => GridItem.RamTemp, GridItem.CpuTop => GridItem.CpuTemp, _ => item,
    }) is int which and >= 0 && _without[which];

    /// <summary>What a ready-made profile arranges.</summary>
    private Func<GridItem, bool> ArrangedIn(string profile) => ReadyMade.HasPictures(profile) ? item => IsInWindow(item) && !IsMissing(item) : IsInWindow;

    /// <summary>At the start it's as it was last time: so it isn't arranged twice each time.</summary>
    private void RememberMissing()
    {
        for (int i = 0; i < Temperatures.Length && ReadyMade.HasPictures(_settings.ReadyProfile); i++)
            _without[i] = _settings.Look.Grid.BoxOf(Temperatures[i]) is null;
    }

    /// <summary>That there is one is known at once. That there's none, as soon as the sensors are open, and for the memory after a while: those take time to start.</summary>
    /// <param name="opened">Whether the sensors were open when these were read.</param>
    private void LookForTemperatures(View view, bool opened)
    {
        const int longGone = 30; // readings: one can fail now and then
        long now = Environment.TickCount64;
        bool changed = false;
        for (int i = 0; i < Temperatures.Length; i++)
        {
            int? value = Temperatures[i] switch { GridItem.GpuTemp => view.Levels.GpuTemp, GridItem.RamTemp => view.Levels.RamTemp, _ => view.Levels.CpuTemp };
            _missed[i] = value is not null ? 0 : _missed[i] + 1;
            bool none = value is null && (_without[i] || (_missed[i] is int missed ? missed > longGone
                : opened && Temperatures[i] != GridItem.RamTemp || now - (_readingSince ??= now) > 20_000));
            changed |= none != _without[i];
            _without[i] = none;
        }
        if (changed && ReadyMade.HasPictures(_settings.ReadyProfile))
            ReadoutChanged();
    }

    // ---- the processor's -------------------------------------------------------------------

    /// <summary>Why there's no CPU temperature, where the user can do something about it.</summary>
    private enum Needs { Nothing, Rights, Driver }

    private Needs? _toGetSensors;

    private Needs CpuTempNeeds => !IsMissing(GridItem.CpuTemp) || !IsShown(GridItem.CpuTemp) ? Needs.Nothing : SensorNeeds;

    /// <summary>What the CPU's temperature needs, and the motherboard's own sensors with it.</summary>
    private Needs SensorNeeds => _toGetSensors ??= !SensorReader.HasDriver ? Needs.Driver
        : OrdinaryRights.IsElevated ? Needs.Nothing // it has all it could have: this processor doesn't tell
        : OrdinaryRights.CanRise ? Needs.Rights : Needs.Driver;

    /// <summary>What it's called in the menu to get them.</summary>
    private string SensorsText => !LacksSensors ? "Show the CPU temperature…" : CpuTempNeeds == Needs.Nothing ? "Show all fans…" : "Show the CPU temperature and all fans…";

    /// <summary>First in the menu, while there's no CPU temperature: starts MiniMon again as administrator, or says what's needed. With the line below it.</summary>
    private IEnumerable<ToolStripItem> BuildCpuTempItems()
    {
        var item = new ToolStripMenuItem("Show the CPU temperature…");
        var line = new ToolStripSeparator();
        void Sync()
        {
            _toGetSensors = null; // the driver may have been installed since the last time
            item.Visible = line.Visible = CpuTempNeeds != Needs.Nothing || LacksSensors;
            item.Text = SensorsText;
            item.ToolTipText = SensorNeeds == Needs.Rights
                ? "Windows only lets programs with administrator rights read that.\nMiniMon starts again with those: answer Yes when Windows asks."
                : "That needs a driver, PawnIO, and MiniMon to run as administrator.\nThis opens the page that says how.";
        }
        item.Click += (_, _) => GetSensors();
        item.OwnerChanged += (_, _) =>
        {
            if (item.Owner is ToolStripDropDown menu)
                menu.Opening += (_, _) => Sync();
        };
        item.Visible = line.Visible = false;
        return new ToolStripItem[] { item, line };
    }

    internal void GetSensors()
    {
        if (SensorNeeds == Needs.Rights)
            StartElevated();
        else
            Updates.Open("https://github.com/valbergProd/MiniMon#cpu-and-ram-temperatures");
    }

    /// <summary>MiniMon again, with an administrator's rights: Windows asks the user first. This one closes when the other is there, which waits for it.</summary>
    private void StartElevated()
    {
        string exe = Environment.ProcessPath!;
        try
        {
            using var next = Process.Start(new ProcessStartInfo(exe, $"{Program.AfterArgument} {Environment.ProcessId}") { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(exe) });
        }
        catch (Win32Exception)
        {
            return; // the user said no
        }
        Close();
    }

    /// <summary>What to say where the CPU's temperature would be, if it can be had.</summary>
    private string? CpuTempHint(Point p) => CpuTempNeeds != Needs.Nothing && _readout.IsAt(p - (Size)_readoutOrigin, LookColor.CpuLabel, PicturePart.Cpu)
        ? NoCpuTemp : null;

    private string NoCpuTemp => $"No CPU temperature: Windows only lets programs with administrator rights read it.\nRight-click and choose \"{SensorsText.TrimEnd('…')}\".";
}
