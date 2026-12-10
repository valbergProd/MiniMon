<img src="docs/icon.png" width="64" align="right" alt="MiniMon icon">

# MiniMon

MiniMon is a tiny Windows hardware monitor that shows GPU, CPU and RAM temperature, load and memory use in a small window that hovers on top of your windows. It has a dropdown menu that shows running processes with CPU and RAM usage per process and "End task" available by right-clicking.
It's built to run with almost no overhead. The dropdown menu only does any work while it's open: when it's closed, MiniMon doesn't read the running processes at all and forgets the last list, so it takes no CPU time from your games or other programs.

[Download MiniMon.exe](https://github.com/valbergProd/MiniMon/releases/download/v1.3.0/MiniMon.exe).

![MiniMon](docs/screenshot.png)

![MiniMon with the process list open and the menu for ending an app](docs/processes.png)

## Getting started

1. [Download `MiniMon.exe`](https://github.com/valbergProd/MiniMon/releases/download/v1.3.0/MiniMon.exe). It's a single portable file: no installer, nothing to set up.
2. Run it. If the [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) isn't installed, Windows offers to download it.
3. The file isn't code-signed, so Windows SmartScreen may warn the first time. Choose *More info* → *Run anyway*.

GPU temperature, load and VRAM, CPU load and RAM use work right away. CPU and RAM temperatures need administrator rights and a driver; see [CPU and RAM temperatures](#cpu-and-ram-temperatures).

## What it shows

| Row | Temperature | Top | Load | Memory | Free |
|---|---|---|---|---|---|
| GPU | GPU core | highest in the chosen period | GPU load, as Task Manager shows it | dedicated VRAM: used / total GB (percent) | free VRAM in GB |
| RAM | hottest memory module | highest in the chosen period | | system RAM: used / total GB (percent) | free RAM in GB |
| CPU | CPU package | highest in the chosen period | total CPU load | frames per second of the app in front, with **Show FPS** on | |

- Values are color-coded with the same thresholds for °C and %: under 50 green, 50–80 yellow, over 80 red. Top temperatures are gray.
- `—` means a reading isn't available right now. MiniMon never shows a made-up value like `0°C`.
- GPU load uses Windows' GPU engine counters, like Task Manager: the busiest engine (3D, copy, video, ...) of your graphics card. The driver's own "utilization" figure is a different metric that often reads 100% at partial load, so MiniMon only falls back to it when those counters aren't available.
- It refreshes every 2 seconds. The columns are fixed, so values don't jump around as they change.
- Hide any reading you don't want with **Readings** in Settings. Rows and columns with nothing left to show disappear.
- Drag the window wide and low to get everything on one long line. MiniMon uses the rows or the line, whichever gives the larger text in the window's current shape.

## Overheat warning

When a component goes above 90 °C, MiniMon grows to the side with a panel showing that component's temperature in large red numbers, labeled in a corner ("gpu", "cpu" or "ram"). Each overheating component gets its own panel, added further out in a row. Panels go to the left; when there's no room left on the screen, the next one goes on the right. A panel stays until its component is back under 88 °C, so a temperature hovering around 90 doesn't make it flicker.

## Process list

The thin arrow just below MiniMon's window opens a list of running processes; the window grows downward to show it. The arrow stays where it is, now pointing up, and closes the list again. Near the bottom of the screen, where there's no room for the list below, the arrow sits above the window instead and the list opens upward. It sits outside the window, so the window itself takes no extra room for it.

- CPU and memory (private working set) per app, updated every 2 seconds. Processes are grouped like Task Manager's Processes tab, so the numbers match it: a Store app's processes are one row, and so are a program and the copies it starts (a browser's tabs: "chrome (12)").
- Click a column header (Name, CPU, Memory) to sort by it; click it again to reverse. Sorted by memory by default.
- Type in the search field, which hangs below the window's bottom-left corner while the list is open, to filter by name; Esc clears it. Scroll with the mouse wheel or the thin scroll bar.
- Right-click a row to end it, with all its processes. Critical Windows processes and MiniMon itself are protected.

Processes are only read while the list is open, so the closed list costs nothing. The list's sort and whether it was open are remembered. Turn the whole feature off (or on) with **Process list** in Settings.

## FPS counter

Turn on **Show FPS** in Settings to see the frame rate of the app in front (your game) next to CPU, as "144 FPS". **FPS overlay** adds a small "144 FPS" counter in a corner of your choice over the game itself. The overlay only appears over a window that fills its screen (a full-screen or borderless game), clicks go straight through it, and it never takes the focus.

- MiniMon counts the frames each program hands to Windows to show, the same way PresentMon does, from Windows' own event tracing. Nothing is injected into or hooked into the game.
- Direct3D 9, 10, 11 and 12 games are counted from their own present calls. Vulkan and OpenGL games are counted from the graphics kernel's events instead.
- It updates twice a second and shows the frames of the last second. `— FPS` means the app in front isn't drawing frames, or Windows didn't let MiniMon read them: if it always shows `— FPS`, run MiniMon as administrator (see [CPU and RAM temperatures](#cpu-and-ram-temperatures)).
- Both are off by default. With both off, MiniMon doesn't trace anything.

## Status message

Turn on **Status message** in Settings for one line that sums up the whole PC:

| Message | When |
|---|---|
| WE GOOD | none of the below |
| FEELSGOODMAN | GPU or CPU load from 50%, a temperature from 70 °C, or VRAM or RAM use from 75% |
| WE COOKIN | GPU or CPU load from 80%, a temperature from 80 °C, or VRAM or RAM use from 90% |
| WTF IS GOING ON TURN ME OFF | a component is overheating (see [Overheat warning](#overheat-warning)) |

Loads are averaged over about ten seconds, so a short spike doesn't change the message. The window gets wider or narrower to fit the message. You can change the wording and colors in **Appearance…**.

## Appearance

**Appearance…** in Settings opens a panel where you can change how MiniMon looks. Pick something in the list, then a color. Every change shows at once; **Save** keeps it, and closing the panel with unsaved changes asks first.

- **Colors:** every reading, the GPU, RAM and CPU names, top temperatures, FPS, the status messages, background, text outline, frame, the arrow, and the gear. A reading is colored automatically by its value unless you give it a color of its own.
- **Automatic colors:** the low, medium and high colors, and the limits between them.
- **All text:** font, size (50–200%; the window grows or shrinks with it), bold, shadow, and an outline of 1–3 px. With the background see-through, an outline keeps the text readable over anything.
- **Window:** a frame of 1–5 px, and rounded corners.
- **Transparency** (Minimal design): the background, up to 100%, under **Background**; all text, up to 80%, under **Font**. The open process list keeps some background so it stays readable.
- **Arrow:** eight types (triangle, hollow triangle, chevron, double chevron, tab, line, dots or dot), and any width and height.
- **Gear** (Minimal design): eight types (gear, solid gear, menu lines, dots, vertical dots, sliders, ring or dot), and its size.
- **One text:** every reading, name and message can have its own font, weight, italics, size (50–200%) and outline, or none. GPU and CPU load are in italics unless you turn that off.
- **Hardware names:** show the name of the hardware itself instead of GPU, RAM or CPU (under its **Name**), such as *NVIDIA GeForce RTX 4090*. **Shorten** makes it *RTX 4090*, or you can write your own.
- **Frame setup:** puts the text in a grid of boxes. Start from a ready-made setup, then use **Edit boxes…** to choose the rows and columns, what goes in each box, and how wide it is. You can also change the lines, fill color, padding, gap, corners and alignment.
- **Graphs:** small graphs of the latest values, beside or behind the numbers. Off by default. Choose a style (smooth line, step, bars or filled area), how far back they go (30 seconds, 2 minutes or 10 minutes), which readings have one, and their size and opacity. Their color goes from cool to hot with the value. Hold the mouse over a graph to see the value and the time.
- **Profiles:** **Save profile** keeps the whole look under a name, transparency included. Switch between profiles here or with **Profiles** in Settings. **Export…** writes the look to a JSON or config (.ini) file you can share, and **Import…** adds such files to your profiles.
- **Design:** *Minimal* (dark, no title bar, the default) or *Classic* (gray, with a title bar).
- **Themes:** ready-made looks to start from. **Reset all** brings back the standard look, with a solid background.

## Settings

Click the ⚙ (or right-click anywhere in the window):

- **Readings:** shows or hides each reading: GPU temperature and load, VRAM used and free, RAM temperature, used and free, CPU temperature and load. All shown by default. The overheat warning still works for a hidden temperature.
- **Top temp:** shows or hides the "(…°C top)" values, and their period: last 24h, 12h, 6h or 3h.
- **Temperature unit:** °C (the default) or °F. The color limits are always in °C.
- **Status message:** sums up how the PC is doing in one line; see [Status message](#status-message). Off by default.
- **Process list:** shows or removes the process list and its arrow. On by default (the list starts closed).
- **Show FPS:** the frame rate of the app in front, next to CPU. Off by default.
- **FPS overlay:** *Off* (the default), or the corner (*Top left*, *Top right*, *Bottom left*, *Bottom right*) for the small FPS counter over full-screen games.
- **Appearance…:** the design, and your own colors, font, outline and more; see [Appearance](#appearance).
- **Profiles:** switches between the looks you've saved.
- **Hover over:** keeps MiniMon above all other windows, including games running in borderless or windowed fullscreen. On by default.
- **Exit**

Drag the window anywhere to move it, and drag its edges to resize it; the text scales with it. MiniMon remembers its position, size and settings.

## CPU and RAM temperatures

Windows only lets programs read CPU and memory-module temperatures with administrator rights and a hardware-access driver:

1. Install [PawnIO](https://pawnio.eu/), the driver MiniMon's sensor library uses. MiniMon never installs drivers itself.
2. Run MiniMon as administrator (right-click → *Run as administrator*).

To skip the UAC prompt every time, download [`admin-shortcut.ps1`](https://github.com/valbergProd/MiniMon/releases/download/v1.3.0/admin-shortcut.ps1), put it next to `MiniMon.exe`, and run it once:

```powershell
powershell -ExecutionPolicy Bypass -File .\admin-shortcut.ps1
```

It asks for administrator rights once, then creates a scheduled task and a *MiniMon (admin)* desktop shortcut that start MiniMon as administrator without a prompt. After that, starting `MiniMon.exe` normally also switches to admin mode by itself. To undo it, run the script again with `-Remove`.

RAM temperature only appears if your memory modules have a thermal sensor. Most DDR5 modules do, and some DDR4 modules do.

## Light on resources

MiniMon is meant to run while you play:

- NVIDIA temperature and memory come straight from the driver (NVML) instead of polling every sensor on the card; GPU load is one read of Windows' engine counters (under 1 ms).
- Sensors are read on one low-priority background thread, and the window only repaints when a value changes.
- Hardware that isn't needed is never polled. Memory-module temperatures are read every 10 seconds, since the bus they share with RGB software (such as Corsair iCUE) shouldn't be kept busy.
- Typically under 0.5% of one CPU core and about 25–40 MB of memory.
- The FPS counter only runs while **Show FPS** or the overlay is on. Windows filters its events down to one or two per frame before they reach MiniMon; with a 170 FPS app in front, all of MiniMon used about 0.6% of one CPU core.

## Limitations

- A game in exclusive fullscreen can't be covered by any window, the FPS overlay included. Use the game's borderless or windowed-fullscreen mode, or put MiniMon on a second monitor.
- AMD and Intel GPUs are read through LibreHardwareMonitor, and what's available depends on the card and driver.
- Top temperatures are tracked in 10-minute steps and saved once an hour and on exit, so a crash can lose up to the last hour of peaks.

## Build from source

Requires the .NET 8 SDK on Windows.

```powershell
dotnet publish src\MiniMon\MiniMon.csproj -c Release -o publish
```

`tests\MiniMon.Probe` prints every sensor MiniMon finds and what it reads on your PC (`--gpuload` compares GPU load methods, `--processes` prints the process list as MiniMon groups it). `tests\MiniMon.LayoutCheck` checks that the table's columns fit at 100% and 150% display scaling. `tests\MiniMon.HeatCheck` is MiniMon built so temperatures can be set from a `heat-test.txt` file next to the exe (lines like `gpu=95`), to try the overheat warning without heating real hardware. `tools\make-icon.ps1` regenerates the icon.

## Third-party software

The published `MiniMon.exe` includes these libraries:

| Library | License | Source |
|---|---|---|
| LibreHardwareMonitorLib | MPL-2.0 | [github.com/LibreHardwareMonitor/LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) |
| RAMSPDToolkit-NDD | MPL-2.0 | [github.com/Blacktempel/RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit) |
| DiskInfoToolkit | MPL-2.0 | [github.com/Blacktempel/DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit) |
| HidSharp | Apache-2.0 | [software.seekye.com/hidsharp](https://software.seekye.com/hidsharp) |
| System.Management, System.IO.Ports | MIT | [github.com/dotnet/runtime](https://github.com/dotnet/runtime) |

The MPL-2.0 libraries are used unmodified; their source code is available at the links above.

## License

Copyright (c) 2026 valbergProd. All rights reserved. The source code is published for viewing only. You're welcome to download and use `MiniMon.exe` for free for your own use, but not to copy, modify or redistribute the code or the program. See [LICENSE](LICENSE).
