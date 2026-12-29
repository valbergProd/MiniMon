<img src="docs/icon.png" width="64" align="right" alt="MiniMon icon">

# MiniMon

**A highly customizable hardware monitor for Windows that runs light.**

![MiniMon standard, the look MiniMon starts with, as one see-through line over a night sky: GPU in blue, RAM in purple and CPU in yellow with their temperature, load and free memory, then the network speed and MEDIUM LOAD](docs/standard.png)

MiniMon shows temperature, load and memory use for your GPU, CPU and RAM in a small window that can hover over everything else. Above is **MiniMon standard**, the look it starts with.

- **Highly customizable:** every number, color, font, graph and frame in it is yours to change. Or pick a finished design and change nothing at all.
- **Runs light:** typically under 0.5% of one CPU core and about 25–40 MB of memory. [More](#why-its-so-light)

**[Download the installer](https://github.com/valbergProd/MiniMon/releases/latest/download/MiniMonSetup.exe)** - Installer includes PawnIO and .NET

## New in 2.0.0

- **Photos of your own hardware:** MiniMon finds your graphics card, memory, processor, drives and motherboard on the internet, makes the photos' background transparent, and gives them the color of their temperature. [More](#pictures-of-your-hardware)
- **Hardware:** a finished design with those photos and the names of your parts. Right-click MiniMon → **Profiles** → **Hardware**. Drag the window's edges, and the photos rearrange themselves: all on one line, in rows, or below each other. In a small window, each part still has its photo and its temperature.
- **Circuit:** another finished design, with your whole PC on its own motherboard. Dots run between the parts, faster the busier they are, and your fans turn at their real speed. [More](#circuit)
- **Your hardware in 3D:** models of your parts that you can turn to any angle, let spin, or let tumble at random, with an outline, a glow, or both. [More](#in-3d-with-a-glow)
- **Five darker sounds** for the alerts: Deep drone, Funeral bell, Heartbeat, Growl and Abyss.
- **Runs on newer .NET:** MiniMon uses the newest .NET your PC has, and its installer gets .NET 10. If you're still on .NET 8, which Microsoft no longer fixes, a line in the right-click menu shows where to get the new one. [More](#updates)

And in 1.8.4:

- **New finished designs:** eight clean ones with bold names, narrow numbers and thin lines replace the twelve old ones. [More](#start-with-a-finished-design)

And in 1.8.3:

- **Unlock with the mouse:** hold it over a locked MiniMon, and click **Unlock**.
- **Stylish dividers:** ten new designs for what's between GPU, RAM and CPU, such as lightsabers, lightning, flames and swords, some taller than MiniMon itself. Choose their width, height and color, and where you want one, also between the extra values. [More](#dividers)
- **Place text by the pixel:** the sliders that move a name, a value or the status message now have **−** and **+** for one pixel at a time, and a box to type the exact number in.
- **More sounds** to choose from for the alerts, such as a doorbell, a gong and a smoke detector.
- **Your own sounds:** import almost any sound file, right from the list of sounds.
- **The window outline follows the background** when you make that larger or smaller.
- **Save to profile:** one click in **Appearance…** saves the look to the profile you've selected.

And in 1.8.2:

- **Put each name where you want it:** sliders move only the text *GPU*, *RAM* or *CPU*, left, right, up or down. The numbers and everything else stay where they are.
- **Network speed in KB/s** below 1 MB/s, so it no longer says 0.0 when there's only a little traffic.
- **Small fix for graphs:** they always show when you turn them on, and a style picked under **Graphs** changes every graph, also one that had its own style.

And in 1.8.1:

- **Finished designs:** right-click MiniMon → **Profiles**, and pick one. Each arranges itself around the readings you show, and your own look is kept. [More](#start-with-a-finished-design)
- **A simpler menu:** just the profiles and the basics, until you check **Advanced MiniMon**. Then you have everything.
- **Updates in the menu:** **Update available** lights up when there's a new version: click it to see what's new, and update. MiniMon checks every time it starts, and then every hour. [More](#updates)
- **Move the status message** left, right, up or down, and change the look of all four messages at once.
- **No names:** hide GPU, RAM and CPU, or the hardware's names, and leave only the numbers.
- **"Status:" is a module:** drag it where you like, and give it a color of its own.
- **Plainer status messages** from the start: LOW LOAD, MEDIUM LOAD, HEAVY LOAD and WARNING. Any you've written yourself stay.
- **Fixed:** you can type a name of your own for the hardware without losing the text field after every letter.

The version before it brought the [game overlay](#the-game-overlay), extra nerdy monitoring, hotkeys and more: see the [changelog](#changelog).

## Make it look exactly how you want

Start with a finished design, or build your own from nothing. Whatever you can see in MiniMon, you can change.

### Start with a finished design

Right-click MiniMon, open **Profiles** and pick one: **Hardware** has [pictures of your hardware](#pictures-of-your-hardware), **Circuit** has [your PC on its own motherboard](#circuit), **3D Models - Load rotation and load color** has your graphics card, memory and processor [in 3D](#in-3d-with-a-glow), **MiniMon standard**, **Crisp**, **Mono**, **Ice**, **Redline**, **Paper** and **Clear** are one line each, **Stack** has a row for each component, and **Panel** has a column for each. A new MiniMon starts as **MiniMon standard**. **Plain** is the look without a design, with a solid background. That's all the setup there is. Show or hide a reading, and the design arranges itself around what's left.

![Eight of the designs: Crisp, Mono, Ice, Redline, Paper, Clear, Stack and Panel](docs/profiles.png)

Want to change something about it? Check **Advanced MiniMon** in the same menu, and everything below is yours. Save your looks as profiles of your own to switch between them with two clicks, or export one to a file and share it.

<img src="docs/menu.png" width="680" alt="The right-click menu with the basics and the finished designs, and the same menu with Advanced MiniMon on">

### Or change everything yourself

Choose **Appearance…**, pick something in the list and change it. You see the result at once, and nothing is kept until you press **Save**.

<img src="docs/appearance.png" width="420" align="right" alt="The Appearance window, with the color, font, size, outline and place of everything about the GPU">

- **Colors:** every number, name and background, or a ready-made theme. Numbers change color with their value, unless you turn that off for all of them or just one.
- **Text:** any font on your PC, with the size, weight, italics and outline you like: for all text, for one component, or for just one number.
- **Names and numbers:** show *RTX 4090* instead of *GPU*, a name of your own, or none at all, and choose how each value is written.
- **Status message:** one line that sums up how your PC is doing, in your own words.
- **Transparency:** from solid to nothing but the text, which can adapt to what's behind it.
- **Place:** move the name of the GPU, RAM or CPU, or the status message, on its own, and choose how close all values are to each other.
- **Frames:** around the window or any text in it, with their own thickness, color and corners.
- **Arrow and gear:** 21 arrows, from a chevron to cat ears, and eight gears. Or no gear at all: right-click MiniMon for the settings.
- **Any shape of window:** the text fills it, in rows, on one long line, side by side or below each other.
- **Show less:** hide any reading you don't need, and choose °C or °F.

<br clear="right">

### Take it apart

Check **Release** for a number, a graph or a whole component, and it moves out of MiniMon into a window of its own. Drag it anywhere and resize it: modules click into place next to each other and to MiniMon, and once they're snapped together they move as one, whichever of them you drag, and share one frame. Double-click one to free it from the others, and right-click it for its frame or to put it back.

![MiniMon with a temperature, three graphs and the status message released and snapped together below it](docs/modules.png)

### Choose your graphs

25 styles of small graphs of the latest values: lines, bars, speedometers, flames, a skyline and more. Put them beside, above, below or behind the numbers, along an edge of the window, or on their own. Hold the mouse over one to see the value and the time.

![All 25 graph styles](docs/graphs.png)

### Arrange it in boxes

**Frame setup → Edit boxes…** is where you build your own grid: choose the rows and columns, click a box to pick what's in it, and drag boxes to swap them.

<img src="docs/frame-setup.png" width="560" alt="The Frame setup window">

## What else it does

<img src="docs/processes.png" width="300" align="right" alt="MiniMon with the process list open">

- **Processes:** the thin arrow opens a list of running apps with their CPU, VRAM and memory use. Right-click one to end it.
- **Game overlay:** FPS, temperatures, graphs or anything else MiniMon reads, over your game, full-screen or in a window. Each game can have its own.
- **Extra nerdy monitoring:** watts, clocks, hot spot, fan, SSD, network, 1% low and frame time.
- **Lock and hotkeys:** let clicks go through MiniMon, or hide it all with a key.
- **Game sessions:** a summary and graphs of each time you play a game you've chosen, and what changed between two of them.
- **Overheat warning:** a component above 90 °C is shown in large red numbers.
- **Sound alerts:** a sound of your choice for each component and each status message.
- **Top temperatures:** the highest of the last 3 to 24 hours.
- **Logging:** the readings every 5 seconds, in a file for Excel.
- **Updates:** MiniMon tells you when there's a new version, and updates itself with one click.
- **Tray:** out of the way, with the numbers a hover away.

<br clear="right">

### The game overlay

Choose **Game overlay → Show over games** in Settings, and the game you're playing gets a small readout in a corner. Clicks go straight through it, and it never takes the focus.

- **Shows** and **Extra nerdy monitoring** are the values in it. It starts with just the FPS.
- **Appearance…** has the same choices as MiniMon's own window: colors, text, transparency, outline, boxes and graphs. The overlay is on the screen while you change it. **Where it is** sets the corner, the distance from it and how the values are arranged. An arrangement too wide for the game gives way to one that fits.
- **Overlay profile** is for the game that was in front, or for all games if none was. Choose **A new one for …** to give it an overlay of its own; the rest go on sharing one.
- **Over a game in a window,** it sits in a corner of that window and follows it. A game is one Windows itself has recognized (the Game Bar keeps a list), one you've chosen under **Game sessions…**, or one you've marked: bring the game to the front, then check **Show over …** in the same menu; unchecked, it's never over that app. It's there only for what may be a game, not for browsers and the like. Only an app that draws its own frames counts, so a game's launcher doesn't get one. Turn off **Also over games in a window** to have it over full-screen games only.

FPS, 1% low and frame time need MiniMon to run as administrator. The 1% low is the slowest hundredth of the frames in the last 30 seconds. A game in exclusive fullscreen can't be covered: use its borderless or windowed-fullscreen mode.

## Your hardware in pictures

MiniMon can show the hardware itself, too: photos of your parts, models of them in 3D, or your whole PC on its motherboard.

### Pictures of your hardware

Pick the **Hardware** design, and MiniMon gets photos of your hardware from the internet. The first time, that takes a minute or two. Until a photo is there, and for what there's none of, it draws your hardware itself.

![The Hardware design while a game runs: pictures of the graphics card, the memory, the processor, an SSD and a hard disk, each above its name and readings. The graphics card and the processor are red, the memory is amber and the drives are green, up to their load or to how full they are](docs/hardware.png)

- **It knows what you have:** your graphics card, often down to the model, your memory, your processor, up to four drives and your motherboard. In a laptop, it's the laptop.
- **The real thing, or the closest to it:** if there's no picture of your exact model, you get the one that looks most like it, and MiniMon says so.
- **Ready to use:** it makes the background of a picture transparent, and sizes it to fit.
- **They show your readings:** the color goes from cool to hot with the temperature, and rises with the load. A drive's rises as it fills up.
- **In any shape:** drag the window's edges, and they rearrange themselves. A wide window has all of them on one line, a tall one has them below each other.
- **Small, too:** as the window gets smaller, the names go first, then all but the main value of each part, and last what's below them all, such as the status message. What's left stays large enough to read.
- **Not the right one?** Choose **Hardware pictures…** in the right-click menu, and pick another of those it found, search with words of your own, or use your own photo.
- **In your own design, too:** check **Show HW image** under GPU, RAM, CPU or a drive in **Appearance…**. How large it is, its color, outline and glow are under **HW image** right there.

MiniMon only searches once you show pictures, and what it sends is the names of your parts. [What exactly, to whom, and how to turn it off](#hardware-pictures)

### In 3D, with a glow

Every picture can be a model instead, and have an outline and a glow, each part in its own way. Here it's the design **3D Models - Load rotation and load color**: each model turns faster the more its part has to do.

![3D models of a graphics card, memory and a processor that turn, the busy graphics card fastest and the processor slowest, each with an outline and a glow in the color of its load: red, amber and green](docs/models.gif)

- **From any angle:** drag the model in **Appearance…** → **GPU** → **3D model**, or set how it's turned, tilted and rolled to the degree.
- **Let it spin:** as slow or fast as you like, either way around. The fans of a graphics card turn too, faster the more it has to do.
- **Faster with load:** check it for a part, and its model spins faster the busier that part is: slowly when it's idle, and at the speed you set at 100%. Memory goes by how much is in use, a drive by its activity, and the motherboard by the processor or the graphics card, whichever is busier.
- **Randomize:** it tumbles in random directions and at random speeds, and changes both at random times.
- **A model or your photo:** **3D model** is one that MiniMon makes of your kind of part. **The picture in 3D** gives your photo the thickness of the real thing.
- **Outline and glow:** either one or both, as wide and as bright as you want, in the color of the reading or one of your own. **Outline color by load** and **Glow color by load** give them the color of the load instead, for a drive of its activity: a model by temperature with a glow by load shows both at once.
- **Automatic color:** the whole model goes from cool to hot with the temperature or the load of its part: choose which under **Coloring**. The motherboard goes by the processor or the graphics card, whichever is hotter or busier. If you like, it's in color only up to the load, like a gauge, always in one color, or in its own.
- **All at once, or each on its own:** what you change under **Hardware pictures** goes for all of them, and under a part just for that one. **Same as all pictures** takes that back.

### Circuit

Pick the **Circuit** design, and you see your whole PC on its own motherboard, at work.

![The Circuit design while a game runs, moving: dots run along the lines between the processor, the memory, the graphics card and the drives on a motherboard, faster to the busier ones, and four fans turn beside it](docs/circuit.gif)

- **Every part in its place:** the processor, the memory, the graphics card and up to four drives, each in the color of its temperature and up to its load. The memory is in the slots that yours is in.
- **See what's busy:** the more a part has to do, the faster the dots run to it. At the sockets on the left is what the network brings in and sends out.
- **Your fans:** up to eight, each turning at its real speed. Give them names, such as *Front* and *Rear*, and hide those you don't need. While the graphics card's fan is among them, the fans in the photo of your card turn too, if it shows them from the front.
- **The board's own temperatures:** the chipset's and the power stage's (VRM), if yours has sensors for them.
- **Where yours has them:** MiniMon can't tell from a photo where the slots on your motherboard are, so it starts with where they usually are. Choose **Motherboard settings…** in the right-click menu, and drag each part to its place, or a corner to make it larger or smaller.
- **As large as you like:** under **Look**, **Size of the parts** makes all of them larger or smaller at once, from half to three times their size.
- **Texts of your own:** under **Text**, choose all texts or just one, and give it a font, a style, a size, a color, an outline with a width and a color, and a background that hides as much of what's behind it as you like, in any color, or none at all. Larger texts make nothing else larger: the board, the parts and the fans stay as they are. Beside the board, the window makes just enough room for them to be read whole.
- **Outline and glow:** under **Pictures**, the motherboard and each part can have an outline and a glow, with a width and a color, and you choose what a part's picture is colored by. A part's picture looks the same here as in **Appearance**.
- **The background:** under **Look**, choose how see-through the window's background is and its color, or turn it off. **Frame** is the line around the window: set it to 0 to have none. It goes with the background, too: it fades as the last of the background does, and with the background turned off, the frame is off. **The motherboard's picture is shown** takes the board itself away, so only the parts and the lines between them are left.
- **Feel it get warmer:** check **A part shakes when it goes up a level**, and a part shakes for a second when it gets to medium or to high, just as its color gets there.
- **In your own design, too:** check **Live motherboard** under **Hardware pictures** → **Which ones** in **Appearance…**.

The motherboard's fans and its own temperatures need the same as [the processor's temperature](#cpu-and-ram-temperatures). Without that, there's just the graphics card's fan. The board is the photo of your motherboard if that was taken straight from above, or else a drawing of one its size. It only moves while it can be seen, which takes about 2% of one processor core.

## Get started

1. [Download `MiniMonSetup.exe`](https://github.com/valbergProd/MiniMon/releases/latest/download/MiniMonSetup.exe) and run it. If Windows SmartScreen warns you (the file isn't code-signed), choose *More info* → *Run anyway*.
2. Choose what it should do: start MiniMon with Windows, install PawnIO, and let MiniMon run as administrator without a UAC prompt. The last two are what [CPU and RAM temperatures](#cpu-and-ram-temperatures) need. The last one isn't checked from the start, because it's less safe: without it, right-click MiniMon → **Show the CPU temperature…** when you want them, and Windows asks.
3. That's it. MiniMon runs on Microsoft's .NET Desktop Runtime. If your PC doesn't have version 10 or newer, the installer gets [version 10](https://dotnet.microsoft.com/download/dotnet/10.0/runtime) from Microsoft.

Drag the window to move it, and drag its edges to resize it; the text follows. The settings are behind the ⚙, or right-click anywhere. They start with the basics: profiles, and what to show. Check **Advanced MiniMon** for everything else in this README.

<details>
<summary><b>What the installer does</b></summary>

- It installs MiniMon for you only, in *%LOCALAPPDATA%\Programs\MiniMon*, without administrator rights, so MiniMon can update itself there. It adds MiniMon to the Start menu, and if you like to the desktop and to what starts with Windows.
- **.NET** is only downloaded if your PC doesn't have the .NET Desktop Runtime 10 or newer. It comes from Microsoft, and its own setup asks for administrator rights.
- **PawnIO** (only offered if it isn't installed) is downloaded from [its official release](https://pawnio.eu/) when you install, and installed by its own setup, which asks for administrator rights.
- **Run as administrator without a UAC prompt** (not checked from the start) asks for administrator rights once, and sets up a scheduled task that starts MiniMon as administrator (see below). MiniMon started as usual then hands over to it by itself. It's less safe than answering the prompt: MiniMon is in a folder that programs can change without administrator rights, so one that puts itself in `MiniMon.exe`'s place is started as administrator too, and Windows doesn't ask.
- A MiniMon that runs is closed first, and started again when the installer is done.
- **Uninstall** it under *Settings → Apps*. That removes MiniMon, its shortcuts, its scheduled task and the pictures it has of your hardware, and leaves your settings in *%APPDATA%\MiniMon*.

</details>

Or without installing: [download `MiniMon.exe`](https://github.com/valbergProd/MiniMon/releases/latest/download/MiniMon.exe) and run it. If Windows says it needs .NET, get the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0/runtime) (x64, under *Run desktop apps*). The .NET 8 that Windows offers works too, but gets no more security fixes. CPU and RAM temperatures then need [one more step](#cpu-and-ram-temperatures).

## CPU and RAM temperatures

Windows only lets programs read CPU and memory-module temperatures with administrator rights and a hardware-access driver. The same goes for the motherboard's fans and its own temperatures, which are on the [live motherboard](#circuit). The installer can set up both. Without it:

1. Install [PawnIO](https://pawnio.eu/), the driver MiniMon's sensor library uses. MiniMon itself never installs drivers.
2. Run MiniMon as administrator: right-click it → **Show the CPU temperature…**, or right-click `MiniMon.exe` → *Run as administrator*.

To skip the UAC prompt every time, download [`admin-shortcut.ps1`](https://github.com/valbergProd/MiniMon/releases/latest/download/admin-shortcut.ps1), put it next to `MiniMon.exe`, and run it once:

```powershell
powershell -ExecutionPolicy Bypass -File .\admin-shortcut.ps1
```

It asks for administrator rights once, then creates a scheduled task and a *MiniMon (admin)* desktop shortcut that start MiniMon as administrator without a prompt. After that, starting `MiniMon.exe` normally also switches to admin mode by itself. To undo it, run the script again with `-Remove`.

RAM temperature only appears if your memory modules have a thermal sensor. Most DDR5 modules do, and some DDR4 modules do.

## Good to know

<details>
<summary><b>What the numbers mean</b></summary>

| Row | Temperature | Top | Load | Memory | Free |
|---|---|---|---|---|---|
| GPU | GPU core | highest in the chosen period | GPU load, as Task Manager shows it | dedicated VRAM: used / total GB (percent) | free VRAM in GB |
| RAM | hottest memory module | highest in the chosen period | | system RAM: used / total GB (percent) | free RAM in GB |
| CPU | CPU package | highest in the chosen period | total CPU load | frames per second of the app in front, with **Show FPS** on | |

- Values are color-coded with the same thresholds for °C and %: under 50 green, 50–80 yellow, over 80 red. Top temperatures are gray. The colors and limits can be changed in **Appearance…**, and the color coding turned off.
- `—` means a reading isn't available right now. MiniMon never shows a made-up value like `0°C`.
- GPU load uses Windows' GPU engine counters, like Task Manager: the busiest engine (3D, copy, video, ...) of your graphics card. The driver's own "utilization" figure is a different metric that often reads 100% at partial load, so MiniMon only falls back to it when those counters aren't available.
- It refreshes every 2 seconds. The columns are fixed, so values don't jump around as they change.
- Hide any reading you don't want with **Readings** in Settings. Rows and columns with nothing left to show disappear.
- The text follows the window's size and shape. MiniMon arranges it the way that gives the largest text: in rows, on one long line in a wide and low window, with GPU, RAM and CPU side by side, or with the values below each other in a tall and narrow one. What room is left goes between the rows and columns. With a **Frame setup**, your boxes stay as you made them, and grow to fill the window.

</details>

<details>
<summary><b>The status message</b></summary>

Turn on **Status message** in Settings for one line that sums up the whole PC:

| Message | When |
|---|---|
| LOW LOAD | none of the below |
| MEDIUM LOAD | GPU or CPU load from 50%, a temperature from 70 °C, or VRAM or RAM use from 75% |
| HEAVY LOAD | GPU or CPU load from 80%, a temperature from 80 °C, or VRAM or RAM use from 90% |
| WARNING | a component is overheating |

Loads are averaged over about ten seconds, so a short spike doesn't change the message. The window gets wider or narrower to fit the message. You can change the wording and colors in **Appearance…**.

</details>

### Dividers

![MiniMon ten times, with neon tubes, lightsabers, lightning, flames, racing stripes, gems, swords, DNA, star flares and rainbows between GPU, RAM and CPU](docs/dividers.png)

Under **All text → Dividers** in **Appearance…**, choose what's between the values when they're all on one line: a thin line, nothing, or one of ten designs. To begin with there's one before each component, each group of extra values and the status message; under **A divider before**, check or uncheck any value to have one there or not. Set the width and height by the pixel, or let the height follow the background; some of the designs go beyond it. Each has colors of its own until you pick one.

<details>
<summary><b>Everything in Appearance</b></summary>

- **Colors:** every reading, the GPU, RAM and CPU names, top temperatures, FPS, the status messages, background, text outline, frame, the arrow, and the gear. A reading is colored automatically by its value unless you give it a color of its own.
- **Automatic colors:** the low, medium and high colors, and the limits between them. Turn them off for all values with **Automatic colors for all values** under **Font**, or for one value on its page; a value that isn't colored by its value has the color of other text, or one you pick for it.
- **All text:** font, size (50–200%; the window grows or shrinks with it), **Spacing** (how close the values are to each other, 0–200%), bold, shadow, and an outline of 1–12 px. With the background see-through, an outline keeps the text readable over anything.
- **All of one component:** click a heading in the list (**GPU**, **RAM**, **CPU**, one of your drives, **SSD** or **Network**) to change the font, weight, size, outline and color of everything about it, and to move its name left, right, up or down: only the name moves, not its values. The SSD and the network have no name, so there it's the value that moves. What one text has of its own comes first.
- **Window:** an outline of 1–50 px (1–5 px in the Classic design), and rounded corners. The background can be made larger or smaller on every side, by the pixel, and the outline always follows it; the outline can have some pixels more or less of its own (Minimal design). These, and **Frame setup**, are the MiniMon window's only: released modules have frames of their own.
- **Transparency** (Minimal design): the background, up to 100%, under **Background**; all text, up to 80%, under **Font**. The open process list keeps some background so it stays readable.
- **Adapt text and frame to what's behind the window**, under **Background**: with a see-through background, MiniMon looks at what's behind it about once a second, and makes its text, frame, arrow and gear lighter or darker so they can be told apart from it. It only looks at the colors; nothing of your screen is saved.
- **Arrow:** 21 types, from triangles and chevrons to a star, a heart, lightning, plus and minus, or cat ears, and any width and height.
- **Gear** (Minimal design): eight types (gear, solid gear, menu lines, dots, vertical dots, sliders, ring or dot) or **None**, its size, and where it is, by the pixel. Without a gear, right-click MiniMon for the settings.
- **One text:** every reading, name and message can have its own font, weight, italics, size (50–200%) and outline, or none. GPU and CPU load are in italics unless you turn that off. **Written as** is how a value is written: with or without decimals, its unit, and for memory GB or percent. **Frame…** opens a small window for a frame around that text only: thickness, color (a standard gray unless you pick one), rounded corners, and how much larger or smaller than the text it is on each side. **Reset** brings back the text's standard look.
- **Hardware names:** show the name of the hardware itself instead of GPU, RAM or CPU (under its **Name**), such as *NVIDIA GeForce RTX 4090*. **Shorten** makes it *RTX 4090*, or you can write your own. In the **Hardware** design, a graphics card has the name of its model, if MiniMon knows it, such as *ASUS TUF Gaming GeForce RTX 4090 OG OC*. Uncheck **Show the name** to have just the values.
- **Frame setup:** puts the text in a grid of boxes. Start from a ready-made setup, then use **Edit boxes…** to choose the rows and columns, what goes in each box, and how wide it is. You can also change the lines, fill color, padding, gap, corners and alignment.
- **Hardware pictures:** **Which ones** has a box for each part. **HW image** is how all of them look: their size, whether they're colored by temperature, by load, in one color or not at all, how strongly, and whether only up to the load, like a gauge. Their outline and their glow have a width and a color, which can also go by the load, and the glow a strength. **3D model** is for turning them and letting them spin, and has the coloring, too: see [In 3D, with a glow](#in-3d-with-a-glow). GPU, RAM, CPU, each drive and the motherboard have both pages, too, for a look of their own, and **Show HW image** turns each on or off. A drive's or the motherboard's picture brings its name and readings along. Check **Goes along when it's released** to have a picture in a released window, too.
- **Where the pictures go:** **Rearrange them when I resize the window**, under **Which ones**, puts as many side by side as gives the largest pictures and text, and leaves out names and smaller values in a small window, as in the **Hardware** design. **Live motherboard** puts all the parts on the motherboard's picture, as in [**Circuit**](#circuit). They're boxes in the frame setup, so **Edit boxes…** puts them where you like. See [Hardware pictures](#hardware-pictures).
- **Drives and motherboard:** each drive in your PC is in the list as **SSD C:**, **HDD D:** and so on, with its temperature, its activity (how much of the time it's busy) and its used and free space. They're shown where you give them a box: check their picture under **Hardware pictures** → **Which ones**, or use **Edit boxes…**. Their space is colored by how full the drive is: low up to the **High above** limit, high from halfway between that and full. That's from 80% and 90%, unless you've changed the limit.
- **Graphs and modules:** see [below](#graphs-and-modules).
- **Profiles:** **Save as…** keeps the whole look under a name, transparency included. Switch between profiles here or with **Profiles** in Settings. **Save to profile** saves to the one that's selected, without asking; so does **Save** while one is in use. **Export…** writes the look to a JSON or config (.ini) file you can share, and **Import…** adds such files to your profiles.
- **Design:** *Minimal* (dark, no title bar, the default) or *Classic* (gray, with a title bar).
- **Themes:** ready-made looks to start from. **Reset all** brings back the look without a design, which has a solid background (**Plain** in **Profiles**).

</details>

<a id="graphs-and-modules"></a>
<details>
<summary><b>Graphs and modules</b></summary>

Graphs are off by default. Turn them on under **Graphs** in **Appearance…**:

- **Where:** right of, left of, above, below or behind the number, behind the whole row, along the top or bottom of the window, or at its left or right side.
- **Style:** smooth line, step, bars, filled area, neon glow, LED equalizer, dot matrix, sound wave, heat strip, horizon, oscilloscope, heartbeat, lollipops, candlesticks, mountain ridges, radar clock, night skyline, flames, digital rain, ring gauge, speedometer, liquid tank, thermometer, LED meter or waffle. Each reading can have a style of its own.
- **Which readings** have one, how far back they go (30 seconds, 2 minutes or 10 minutes), their size, line and opacity. Drag a graph's right or bottom edge to resize it.
- **Color:** from cool to hot with the value, or all in one color.
- Hold the mouse over a graph to see whose it is, the value and the time.
- **Off** turns off every graph, also those that are released. **Reset** brings back the standard style, time, size and colors; where they are, and which readings have one, stay.

A module is a part of MiniMon in a window of its own:

- **Release** one on a reading's page in **Appearance…**: the number (**Release the number**), its graph (**Release its graph**) or the whole component (**Release all of GPU**, and so on). The **?** beside it sums up how modules work.
- Drag it anywhere, and resize it at its edges: the text follows, in one line or several.
- One that gets larger or smaller by itself, such as the status message when the status changes, grows away from MiniMon, and what's snapped on its other side moves along, so nothing overlaps and no gap is left.
- With **Snappy modules** on, modules click into place next to each other and to MiniMon.
- Modules that are snapped together, to each other or to MiniMon, move as one: drag any of them, or MiniMon, and the rest come along.
- **Double-click** one (or right-click it and choose **Free from the others**) to free it: it moves a little away from the others, and can be dragged on its own.
- With **Module physics** on, they come to rest with a little glide or bounce when you drop them, and stop at what they meet.
- Right-click one for **Frame…**: a frame with the same choices as the window's (thickness, color, rounded corners, and size on each side). A module isn't affected by **Window → Window outline** or **Frame setup**, which are the MiniMon window's.
- Modules that are snapped together share one frame around them all, with no lines where they meet. Changing it on one changes it on all of them, and a module that's snapped to a framed group gets the group's frame. Check **Its own frame, not the group's** in a module's **Frame…** window for a frame around that one only.
- Right-click one to put it back, or to put them all back.

</details>

<details>
<summary><b>Everything in Settings</b></summary>

- **Readings:** shows or hides each reading: GPU temperature and load, VRAM used and free, RAM temperature, used and free, CPU temperature and load. A new MiniMon starts without VRAM used, RAM temperature and RAM used: tick them here to see them. The overheat warning still works for a hidden temperature.
- **Extra nerdy monitoring:** GPU hot spot, GPU memory temperature, power, clocks and fan speed, CPU power and clock, SSD temperature (the warmest drive), network speed, 1% low and frame time. Only the network speed is on in a new MiniMon, and they're only read while they're shown somewhere. The CPU's, and the frames, need MiniMon to run as administrator. Choose them here or under **Extra nerdy monitoring** in Appearance. With a frame setup, they get boxes of their own below the rest.
- **Top temp:** shows or hides the "(…°C top)" values, and their period: last 24h, 12h, 6h or 3h. Hidden in a new MiniMon.
- **Temperature unit:** °C (the default) or °F. The color limits are always in °C.
- **Status message:** sums up how the PC is doing in one line. On in a new MiniMon. **Status message → Label** in **Appearance…** adds a word such as "Status:" to all of them, with its own color, font, outline and frame if you like. It's released from the start: drag it where you like, and it snaps to the rest like any module. Uncheck **Release the label** to have it beside the message. In the overlay, it's placed with numbers.
- **Sound alerts…:** a sound when a component gets too hot, and for each status message. Off until you choose a sound.
- **Process list:** shows or removes the process list and its arrow. On by default (the list starts closed).
- **Show FPS:** the frame rate of the app in front, next to CPU. Off by default.
- **Game overlay:** MiniMon's values over your game: what it shows, which corner, what it looks like, and a profile for each game. Off by default. See [The game overlay](#the-game-overlay).
- **Game sessions…:** which games to record, and how they ran.
- **Appearance…:** the design, and your own colors, font, outline and more.
- **Profiles:** the twelve designs MiniMon comes with and **Plain**, the look without one, and below them the looks you've saved. A look of your own that you haven't saved is kept as **My look** when you pick another, and each of yours has the same window again when you come back to it.
- **Hardware pictures…:** which photos of your hardware MiniMon shows, and whether it gets any from the internet. See [Hardware pictures](#hardware-pictures).
- **Motherboard settings…:** where each part is on your motherboard, what's shown on it and how large, how each text and each picture on it looks, its background, whether a part shakes when it gets to the next level, and what your fans are called. It's in the menu while MiniMon shows a live motherboard, as in [**Circuit**](#circuit).
- **Advanced MiniMon:** off, the menu has the profiles and the basics. On, it has everything. Turning it off changes nothing you've set up. If you had MiniMon before 1.8.1, it's on.
- **Hover over:** keeps MiniMon above all other windows, including games running in borderless or windowed fullscreen. On by default.
- **Lock (clicks go through):** MiniMon and its modules stay where they are, and clicks go to what's below them. To unlock, hold the mouse over MiniMon and click **Unlock**, press the hotkey, or right-click MiniMon's icon by the clock.
- **Hotkeys…:** the keys that show or hide the game overlay (Ctrl+Shift+F9) or all of MiniMon (Ctrl+Shift+F10), and lock or unlock it (Ctrl+Shift+F11). They work in any program. Click one and press others, or choose **None**.
- **Snappy modules:** released parts of MiniMon click into place next to each other. On by default.
- **Module physics:** they have a little weight when you drop them. On by default.
- **Logging:** starts and stops a log file, and opens or changes the folder it's in.
- **Tray icon:** always shows MiniMon's icon by the clock, and whether it shows the highest temperature or the highest load.
- **Minimize to tray:** leaves only that icon. Click it to bring MiniMon back, or right-click it for **Restore** and **Exit**.
- **Update available:** updates MiniMon, and shows what's new. Greyed out, with **No new updates available**, when you have the newest. See [Updates](#updates).
- **.NET 8 is outdated: get .NET 10…:** only there if that's what MiniMon runs on. It opens Microsoft's page for the new one. See [Updates](#updates).
- **Exit**

</details>

<a id="hardware-pictures"></a>
<details>
<summary><b>Hardware pictures</b></summary>

**Hardware pictures…** in the right-click menu has everything about them: the switch, and for each part what's searched for and the pictures to choose from.

- **Where they come from:** MiniMon asks the product database [UPCitemdb](https://www.upcitemdb.com/) for your graphics card, memory, drives and motherboard, or your laptop, and gets the pictures from the shops listed there. For the processor it gets a free photo from [Wikimedia Commons](https://commons.wikimedia.org/), as shops show the box it comes in. MiniMon knows good ones of about 30 processors, and shows who took them.
- **Which graphics card it is:** Windows only knows the chip. The card also has a number for its model, which MiniMon looks up in two open lists: the one [OpenRGB](https://github.com/CalcProgrammer1/OpenRGB) keeps, and the [PCI ID Project's](https://github.com/pciutils/pciids). Together they know about four in ten of the cards made since 2018. For the others, it searches for the maker and the chip.
- **If there's none of yours:** MiniMon takes the closest. First that's another of the same line or brand, then of the same kind, and if no shop has one, a free photo: of the processor with the nearest number for the same socket, of a card with as many fans, of memory with or without a heat spreader, of an M.2 SSD or of a motherboard. The window then says **Similar**. Only if that can't be had either, there's MiniMon's own drawing.
- **Drives and the motherboard:** they say themselves what they are. Drives often only have the number they're ordered by; MiniMon knows what many of those are sold as, such as *Kingston KC3000* for *SKC3000D2048G*. USB drives aren't shown. The motherboard of a finished PC often has only its maker's own number, which no shop knows: that one is drawn.
- **What's sent:** the search words you see in the window, such as *ASUS TUF Gaming GeForce RTX 4090 OG*, and that it's MiniMon asking. The database gets the words for all your parts from the same address, so it can tell that they're in one PC. The two lists are fetched whole and looked through on your PC, so nobody learns your card's number. Like any website, those it asks see your internet address. No serial numbers, and nothing else about you or your PC.
- **When:** once for each part, as soon as you show pictures or open **Hardware pictures…**, and when you have something new in your PC. As long as you do neither, nothing is searched for. The pictures are kept in *%LOCALAPPDATA%\MiniMon\Pictures*. **More…** and **Search** ask again. The database answers a limited number of searches a day; if it can't be asked, MiniMon tries again later by itself.
- **Not the one you want?** Pick another, change the search words (leave them empty to get MiniMon's own back), or use your own photo (PNG or JPEG). Your choice stays until you change it.
- **To turn it off,** uncheck **Get pictures of my hardware from the internet**: it stops at once, and draws your hardware again. Your own photos stay. **Delete found pictures** removes all that came from the internet.
- **Kept apart:** the pictures are fetched by a process with ordinary rights, also when MiniMon runs as administrator, and each is opened in another that can't reach your files or the internet. (Where Windows can't start that one, as with a .NET that isn't in *Program Files*, the first one opens them.)
- **Not to share:** they belong to the shops and makers they come from, and are for your own screen. A profile you export has none of them in it.

</details>

<a id="updates"></a>
<details>
<summary><b>Updates</b></summary>

MiniMon asks GitHub for the latest release whenever it starts, and then every hour. When there's a newer version, a small window says so, with what's new, and the right-click menu has **Update available**. The window doesn't take the focus, and waits while a game or film fills the screen.

- **Update now** downloads the new `MiniMon.exe`, checks it against the size and checksum GitHub has for it, puts it in place of the one that runs, and starts it, as administrator if MiniMon ran as administrator. Your settings stay as they are.
- **Skip this version** waits for the next one; **Later** asks again next time MiniMon starts.
- Uncheck **Check for updates automatically** in that window to only ask yourself: the menu then has **Check for updates…** instead.
- **.NET** isn't part of an update: MiniMon runs on the newest .NET Desktop Runtime your PC has. If that's one Microsoft no longer fixes, such as .NET 8, the right-click menu has a line that opens Microsoft's page for .NET 10. MiniMon works as before until you install it. Then the same line says **Restart to use .NET 10**.
- If a new version needs a newer .NET than your PC has, MiniMon says so, and **Update now** is **Get .NET …** until you've installed that.
- Only GitHub is asked for updates, and nothing is sent but the version you run. If MiniMon can't write to its own folder, such as in *Program Files*, get the new version from the release page instead.

</details>

<details>
<summary><b>Sound alerts</b></summary>

Choose the sounds under **Sound alerts…** in Settings. There are none until you do.

- **Components:** a sound when the GPU, RAM or CPU gets hotter than a limit you set (85 °C for the GPU and CPU and 70 °C for RAM, to begin with). It's played once, and not again until the component has cooled a few degrees, or every minute if you turn on **Repeat every minute while it's too hot**.
- **Status message:** a sound of its own for each of the four messages, played when the message changes.
- **General sounds:** 27, from a ping, a chime or a doorbell to a siren, a smoke detector and a red alert, and dark ones such as a funeral bell and a growl.
- **Your own:** pick **Import your own…** in a list, or **Import sounds…**. WAV, MP3, WMA, AIFF, FLAC, M4A, AAC and AMR work, and the sound in an MP4 or MKA. Windows can't read OGG, Opus or AC3: convert those first. Of a file that has to be converted, the first two minutes are kept.
- ▶ plays one, and there's one volume for all.

</details>

<details>
<summary><b>Game sessions</b></summary>

Under **Game sessions…** in Settings, add the games you want to follow. MiniMon notices when one is started, and when you close the game it keeps a short summary:

- average FPS, 1% low (the slowest hundredth of the time) and the lowest second,
- the highest GPU and CPU temperatures, and the GPU load,
- how long you played, and which graphics driver you had,
- graphs of the FPS and the temperatures from start to end. Hold the mouse over them to see the values.

Select two sessions to see their graphs on top of each other and what changed between them, such as *FPS 80 → 98 (+22%)*, and write a note on each about the settings you used. **Save as table…** saves them for Excel.

Sessions under a minute aren't kept, and those from before 1.8.0 have no graphs. FPS is counted while the game is in front. It needs MiniMon to run as administrator, and so does the CPU temperature (see [CPU and RAM temperatures](#cpu-and-ram-temperatures)). Everything stays on your PC.

</details>

<details>
<summary><b>Logging</b></summary>

**Logging → Start logging** in Settings writes the readings to a file until you choose **Stop and save log file**: temperatures, loads, memory use, and FPS when it's being counted.

- A row every 5 seconds, with the average since the last one. A whole day takes less than 1 MB.
- Each row is saved at once, so a crash loses nothing. It may be what you're looking for.
- The files are tables (CSV) that open straight in Excel. They're in *MiniMon logs* in your Documents: **Open log folder** takes you there, and with **Change log folder…** new ones are saved somewhere else.

</details>

<details>
<summary><b>The tray</b></summary>

**Minimize to tray** in Settings leaves only a small icon by the clock. It shows the highest temperature or the highest load, whichever you choose under **Tray icon**, in green, yellow or red.

- Hold the mouse over it to see *GPU: 62°C (45%) | CPU: 58°C (22%) | RAM: 14.2 GB*.
- Click it to bring MiniMon back, or right-click it for **Restore** and **Exit**. Starting MiniMon again also brings it back.
- Alerts, logging and game sessions go on while it's there. If MiniMon is closed there, that's where it starts next time.
- **Tray icon → Always show** keeps the icon there when MiniMon is on the screen, too.

</details>

<details>
<summary><b>The process list</b></summary>

The thin arrow just below MiniMon's window opens a list of running processes; the window grows downward to show it. The arrow stays where it is, now pointing up, and closes the list again. Near the bottom of the screen, where there's no room for the list below, the arrow sits above the window instead and the list opens upward. It sits outside the window, so the window itself takes no extra room for it.

- CPU and memory (private working set) per app, updated every 2 seconds. Processes are grouped like Task Manager's Processes tab, so the numbers match it: a Store app's processes are one row, and so are a program and the copies it starts (a browser's tabs: "chrome (12)").
- VRAM is the graphics card's own memory each app uses, Task Manager's "Dedicated GPU memory". In a narrow window the column is left out, to make room for the names.
- Click a column header (Name, CPU, Memory) to sort by it; click it again to reverse. Sorted by memory by default.
- Type in the search field, which hangs below the window's bottom-left corner while the list is open, to filter by name; Esc clears it. Scroll with the mouse wheel or the thin scroll bar.
- Right-click a row to end it, with all its processes. Critical Windows processes and MiniMon itself are protected.

Processes are only read while the list is open, so the closed list costs nothing. The list's sort and whether it was open are remembered. Turn the whole feature off (or on) with **Process list** in Settings.

</details>

<details>
<summary><b>The FPS counter</b></summary>

Turn on **Show FPS** in Settings to see the frame rate of the app in front (your game) next to CPU, as "144 FPS". To see it over the game, use the [game overlay](#the-game-overlay).

- MiniMon counts the frames each program hands to Windows to show, the same way PresentMon does, from Windows' own event tracing. Nothing is injected into or hooked into the game.
- Direct3D 9, 10, 11 and 12 games are counted from their own present calls. Vulkan and OpenGL games are counted from the graphics kernel's events instead.
- It updates twice a second and shows the frames of the last second. `— FPS` means the app in front isn't drawing frames, or Windows didn't let MiniMon read them: if it always shows `— FPS`, run MiniMon as administrator (see [CPU and RAM temperatures](#cpu-and-ram-temperatures)).
- Both are off by default. With both off, MiniMon doesn't trace anything, except while it records a game session.

</details>

<details>
<summary><b>The overheat warning</b></summary>

When a component goes above 90 °C, MiniMon grows to the side with a panel showing that component's temperature in large red numbers, labeled in a corner ("gpu", "cpu" or "ram"). Each overheating component gets its own panel, added further out in a row. Panels go to the left; when there's no room left on the screen, the next one goes on the right. A panel stays until its component is back under 88 °C, so a temperature hovering around 90 doesn't make it flicker. If the temperature can't be read while a panel is shown, the panel stays too, with the last temperature that was read. Its label says how long ago that was ("gpu last", then "gpu 20 s ago", "gpu 3 min ago"; "gpu?" where there's little room). It goes away when a new reading is under 88 °C.

</details>

<a id="why-its-so-light"></a>
<details>
<summary><b>Why it's so light</b></summary>

MiniMon is meant to run while you play:

- NVIDIA temperature and memory come straight from the driver (NVML) instead of polling every sensor on the card; GPU load is one read of Windows' engine counters (under 1 ms).
- Sensors are read on one low-priority background thread, and the window only repaints when a value changes.
- Hardware that isn't needed is never polled. Memory-module temperatures are read every 10 seconds, since the bus they share with RGB software (such as Corsair iCUE) shouldn't be kept busy.
- Typically under 0.5% of one CPU core and about 25–40 MB of memory, also with pictures of your hardware. A picture is only colored again when its reading has changed. [**Circuit**](#circuit) takes more: about 2% of one core while it can be seen moving, and about 55 MB of memory. [Models that spin](#in-3d-with-a-glow) take 1 to 3% of one core if it's one, and 5 to 40% if it's five that glow, the more the larger they are and the busier your PC is, and up to 50 MB of memory more. Covered, minimized, standing still, or while Windows is locked, they take next to nothing.
- The FPS counter only runs while **Show FPS** or the overlay is on, or a game session is being recorded. Windows filters its events down to one or two per frame before they reach MiniMon; with a 170 FPS app in front, all of MiniMon used about 0.6% of one CPU core.

</details>

<details>
<summary><b>Limitations</b></summary>

- A game in exclusive fullscreen can't be covered by any window, the game overlay included. Use the game's borderless or windowed-fullscreen mode, or put MiniMon on a second monitor.
- AMD and Intel GPUs are read through LibreHardwareMonitor, and what's available depends on the card and driver.
- Top temperatures are tracked in 10-minute steps and saved once an hour and on exit, so a crash can lose up to the last hour of peaks.

</details>

## Changelog

<details>
<summary><b>2.0.1</b></summary>

- **Fixed:** a component that was too hot, and whose temperature then couldn't be read, looked as if it had cooled down: the warning disappeared at once, and the status message went back to the one for low load. Now the warning stays with the last temperature that was read, and says how long ago that was ("gpu 2 min ago"), until a new reading is under 88 °C. An alert's sound isn't repeated for a temperature that nobody has read.
- **Fixed:** changes in **Appearance…** that weren't saved were gone without a question when you chose another profile or design in the right-click menu, chose the same profile again, or imported one. MiniMon now asks whether to save them first, as it does when you close the window. The game overlay's Appearance asks too.
- **Fixed:** **Save** said **Saved** when the profile couldn't be written. MiniMon now says why, and what you changed stays in the window, to try again or to save as another profile.
- **Fixed:** dropping your changes to a finished design such as **Hardware** took away its check mark in **Profiles**, and it no longer arranged itself.
- **Fixed:** a game that ended while you were writing a note on another session wasn't kept.
- **Fixed:** with a damaged or missing list of pictures, a search or **Delete found pictures** could delete your own photos from MiniMon's folder. It now deletes only pictures it knows it has fetched.
- **Fixed:** if another program had the settings open when MiniMon started, MiniMon started with the standard settings and later saved those over yours. Now it says so, and writes nothing until it's started again.
- **Safer saving:** settings, profiles and game sessions are written to a new file that then takes the old one's place, and the one from before is kept beside it (*.bak*). If the PC loses power in the middle, there's the old file or the new one, never half of one. Sessions that can't be read are put aside as *sessions.damaged.json*.
- **The installer asks first:** **Run MiniMon as administrator without a UAC prompt** is no longer checked from the start, and says what it costs: MiniMon is in a folder that programs can change without administrator rights, so one that puts itself in `MiniMon.exe`'s place would be started as administrator, and Windows wouldn't ask. Without it, right-click MiniMon → **Show the CPU temperature…** when you want the CPU and RAM temperatures, and Windows asks.

</details>

<details>
<summary><b>2.0.0</b></summary>

- **Pictures of your hardware:** **Hardware pictures…** in the right-click menu gets pictures of your graphics card, memory, processor, drives and motherboard from the internet, or of your laptop. MiniMon looks up which model your graphics card is, and searches for just that. If there's no picture of your exact hardware, you get the one that looks most like it. It makes their background transparent and sizes them to fit. Pick another one, search with your own words, or use a photo of your own. It begins once you show pictures, sends no more than the names of your parts, and can be turned off.
- **In the color of their readings:** cool to hot by temperature, and only up to the load, like a gauge. Or by load, in one color of your choice, or in their own: see **Hardware pictures** in **Appearance…**.
- **Each in its own way:** GPU, RAM, CPU, each drive and the motherboard have **HW image** and **3D model** under them in **Appearance…**, and **Show HW image** turns each on or off. Size, coloring, outline, glow, and whether it goes along when it's released: for all of them, or for each on its own.
- **Outline and glow:** around the shape of the picture. Each has its own width and color, or one that goes by the load, the glow has a strength, and you can use both at once.
- **3D models:** of your graphics card, memory, processor, drives and motherboard, or your photo as thick as the real thing. Turn them to any angle, let them spin at up to 60 turns a minute either way, faster with the load of the part if you like, in the color of its temperature or load, or press **Randomize**: then they tumble in random directions and at random speeds, and change both at random times.
- **Five darker alert sounds:** Deep drone, Funeral bell, Heartbeat, Growl and Abyss.
- **Your drives and your motherboard:** up to four drives with their name, temperature, activity, and used and free space, and the motherboard with its name. The **Hardware** design has the drives, and any look can have both: check them under **Hardware pictures**, or put them in boxes yourself.
- **Hardware,** a new finished design: photos of your graphics card, memory, processor and drives, each with its name and readings. What there's no photo of, MiniMon draws itself.
- **Pictures in any shape:** drag the edges of a window with the **Hardware** design, and its parts rearrange themselves: all on one line, in rows, or below each other. In a small window the names go first, then all but the main value of each part, and last the status message and the like. A look of your own can do that too: see **Hardware pictures** in **Appearance…**.
- **Circuit,** another new finished design: your PC on its own motherboard. Each part is in its place, in the color of its temperature, with lines and moving dots between them, what the network does, your fans at their real speed, and the temperatures of the chipset and the power stage. **Live motherboard…** in the right-click menu is for dragging the parts to where yours are, naming the fans, and choosing what's shown.
- **3D Models - Load rotation and load color,** a third new finished design: your graphics card, memory and processor in 3D. Each turns faster the more it has to do, with an outline and a glow in the color of its load.
- **MiniMon standard,** a fourth: one large, see-through line with its values close together, thin lines between its parts, and a color for each name. A new MiniMon starts as this one, and shows what it was made for: temperatures, loads, free memory, network speed and the status message. The rest is in **Readings**, **Top temp** and **Extra nerdy monitoring**. If you had MiniMon already, it looks as you left it and shows what it did. The look it started with before, which had that name in **Profiles**, is **Plain** now, and is listed with the designs.
- **Show the CPU temperature…** is first in the right-click menu if MiniMon could show it, but runs without administrator rights: it starts again with them. As long as there's no temperature, the **Hardware** design shows the load large instead.
- **SSD temperature from more drives:** some NVMe drives, such as Kingston's KC3000, don't answer when Windows asks how warm they are. MiniMon now gets it from their own health report. A hard disk that's asleep is left asleep.
- **Narrower windows:** with the **Process list** switched on, a window can now be as narrow as its readings are. It's only wider while the list is open.
- **Tidier names:** a processor called *AMD Ryzen 5 2600 Six-Core* or *AMD FX -8350 Eight-Core* before is now *AMD Ryzen 5 2600* and *AMD FX-8350*.
- **Back to your own look:** after you've tried a finished design, your own look has the same window again. Before, a look on one line could come back as a table in the window of the other design.
- **All the way to the top of the screen:** a look with a background smaller than its window can be dragged right up to the screen's edge. Before, Windows moved it a little down again when you let go, and left a gap above it.
- **Runs on newer .NET:** MiniMon uses the newest .NET Desktop Runtime your PC has, from .NET 8 up. Before, it only ran on .NET 8, which got its last security fixes in November 2026.
- **The installer gets .NET 10,** if your PC doesn't have that or a newer one.
- **Still on .NET 8?** An update can't bring a new .NET, so the right-click menu then has a line that opens Microsoft's page for .NET 10. MiniMon works as before until you install it, and the same line then restarts MiniMon to use it.
- **Updates look at .NET first:** if a later version of MiniMon needs a newer .NET than your PC has, MiniMon says so before it updates. You're never left with one that can't start.
- **Nothing more in your temporary folder:** MiniMon put two files there that it never used, 1.6 MB for each version. Those of earlier versions are still in `%TEMP%\.net\MiniMon`: you can delete that folder.

</details>

<details>
<summary><b>1.8.4</b></summary>

- **New finished designs:** Crisp, Mono, Ice, Redline, Paper, Clear, Stack and Panel, with bold names, narrow numbers and thin lines between. They replace the twelve from before. If you use one of those, it stays as it looks until you pick another.
- **Extra values stay on the line:** in a design that's one line, the network speed and up to three hardware values go on the line with the rest, not below it.

</details>

<details>
<summary><b>1.8.3</b></summary>

- **Unlock with the mouse:** a locked MiniMon could only be unlocked with the hotkey or from its icon by the clock, which Windows often hides. Now, hold the mouse over MiniMon or one of its modules, and click **Unlock**.
- **Dividers:** a page of their own under **All text** in **Appearance…**, with ten designs (neon tube, lightsaber, lightning, flames, racing stripes, gem, sword, DNA, star flare and rainbow), width, height and color. Some go beyond the background.
- **Dividers anywhere:** choose which values have a divider before them.
- **Dividers for extra nerdy monitoring, too:** on one line, the extra values have dividers before those of the GPU, the CPU, the SSD and the network.
- **Pixel by pixel:** the sliders for left, right, up and down have **−** and **+** at their ends (hold one down to go on), and a box with the number, to type it in. The number is now real pixels on your screen; before, it followed the size of the text, so it may say something else than it did, but nothing has moved. **Spacing** has them too, in percent.
- **Download and upload closer or further apart:** **Network** in **Appearance…** has a **Distance** slider, by the pixel too. What comes after them on the line follows.
- **The sliders for a name are on its own page, too:** click **Name** under **GPU**, **RAM** or **CPU**.
- **More sound alerts:** eight more sounds. The list has MiniMon's under **General**, and those you've imported under **Your own**.
- **Import almost any sound file:** also AIFF, FLAC, M4A, AAC and more, from the list of sounds itself.
- **Save to profile** in **Appearance…** saves the look to the selected profile, without asking for a name. **Save profile** is now called **Save as…**.
- **The window outline follows the background** when that's made larger or smaller. Before, you had to change both. If you'd given both a size of their own, the outline's is set back to the background's.
- **Dividers follow the background:** the thin lines between the components kept their height when you made the background larger or smaller in pixels, so they stuck out of a small one. Now they follow it, in the overlay too.

</details>

<details>
<summary><b>1.8.2</b></summary>

- **Sliders that move just the name:** click **GPU**, **RAM** or **CPU** in **Appearance…** and move its name left, right, up or down. Its values, and everything else, stay where they are. **SSD** and **Network** have no name: there the value moves. The sliders replace the spacing slider each of them had; the one for all text is still under **All text → Font**. Spacing that was set for just one of them no longer applies.
- **Network speed in KB/s** below 1 MB/s. It was always in MB/s, so a little traffic was shown as 0.0.
- **Small fix for graphs: they show when you turn them on.** Turning graphs on did nothing if no value was chosen to have one, and neither did a graph style or **Release its graph** for one value while graphs were off. Now you see the graph right away.
- **Small fix for graphs: one style for all.** A style picked under **Graphs** is now for every graph, also one that had a style of its own. Pick another one for a single value afterwards if you want it to differ.

</details>

<details>
<summary><b>1.8.1</b></summary>

- **The status label** ("Status:") is a module now: drag it where you like, and it snaps to the rest. It has a page of its own in **Appearance…**, with its own color.
- **No names:** hide GPU, RAM and CPU, or the hardware's names, under each one's **Name** in **Appearance…**.
- **Game overlay:** browsers, chat apps and the like are no longer taken for something that may be a game, and the menu is clearer.
- **Twelve finished designs:** right-click MiniMon → **Profiles**: Slate, Cards, Daylight, Terminal, Neon, Clear, Zen, Cockpit, Ember, Blueprint, Bubblegum and Skyline. Each arranges itself around the readings you show, and your own look is kept.
- **A simpler menu:** just the profiles and the basics, until you check **Advanced MiniMon**.
- **Update available** in the right-click menu: click it to see what's new, and update. It's greyed out when there's nothing new. MiniMon now checks every time it starts, and then every hour.
- **Plainer status messages** from the start: LOW LOAD, MEDIUM LOAD, HEAVY LOAD and WARNING. Any you've written yourself stay.
- **Spacing for each component:** click **GPU**, **RAM**, **CPU** or **Network** in **Appearance…** to choose how close its values are.
- **All status messages at once:** click **Status message** to change them together, and move the message left, right, up or down with two sliders.
- **Fixed:** typing a name of your own for the hardware no longer loses the text field after every letter.

</details>

<details>
<summary><b>1.8.0</b></summary>

- **A real game overlay:** put any reading over your game, with graphs, in the corner and arrangement you like. It has an **Appearance** window of its own, with the same choices as MiniMon's.
- **An overlay for each game:** a profile of its own for one game, while the rest share one.
- **Extra nerdy monitoring:** GPU hot spot, memory temperature, power, clocks and fan, CPU power and clock, SSD temperature, network speed, 1% low and frame time. Off until you choose them.
- **Video memory per app:** the process list has a VRAM column.
- **Lock:** clicks go straight through MiniMon to what's below it.
- **Hotkeys** that work in games: show or hide the overlay (Ctrl+Shift+F9) or all of MiniMon (Ctrl+Shift+F10), and lock it (Ctrl+Shift+F11). Change them under **Hotkeys…**.
- **Graphs in Game sessions:** FPS and temperatures through the whole session, and two sessions on top of each other.
- **FPS over games in a window,** not just full-screen ones.
- **All of the GPU at once:** click **GPU**, **RAM**, **CPU**, **SSD** or **Network** in **Appearance…** to change the font, size and color of everything about it.
- **Spacing:** a slider for how close the values are to each other, under **All text → Font**.
- **Text that fills the window:** MiniMon arranges it to suit the window's shape.
- **"Status:"** or a word of your own beside the status messages, placed where you like.
- **Thicker outlines:** up to 50 px around the window, and 12 px around text. **Window → Frame** is now called **Window outline**.

</details>

<details>
<summary><b>1.7.0</b></summary>

- **Installer:** `MiniMonSetup.exe` installs MiniMon, and can install PawnIO and let MiniMon run as administrator, which is what CPU and RAM temperatures need. It gets the .NET Desktop Runtime too, if it's missing.
- **Updates:** MiniMon tells you when there's a new version, with what's new, and updates itself with one click.

**From 1.6.0:** [download 1.7.0](https://github.com/valbergProd/MiniMon/releases/latest) once, or run the installer: from then on, MiniMon tells you itself.

</details>

<details>
<summary><b>1.6.0</b></summary>

- **Modules move as one:** modules that are snapped together move together, whichever of them you drag, MiniMon too. Double-click one to free it.
- **One frame around a group:** snapped modules share one frame, with no lines where they meet. Any module can have a frame of its own instead.
- **Frames of their own:** right-click a module, or press **Frame…** on a text's page in **Appearance…**, for a frame with its own thickness, color, corners and size on each side.
- **Reset** for each text, and for the graphs.
- **Automatic colors** can be turned off for all values, or for one.
- **No gear:** choose **None**, and right-click MiniMon for the settings.
- **A ? beside Release** explains how modules work, when you hold the mouse over it.
- **The released status message** gets wider or narrower with each status, away from MiniMon, and what's snapped to it moves along.

Fixed:

- **Graphs set to Off** now also hide the graphs that are released.
- **A released status message** no longer grows into the MiniMon window when the status changes.
- **Modules** no longer take the MiniMon window's frame (**Window → Frame**, its edges included) or its **Frame setup** boxes.
- **Modules keep their size** after a restart: with a see-through background they came back a little smaller.
- **A thrown module** no longer lands on top of another window.

</details>

Earlier versions are on the [releases page](https://github.com/valbergProd/MiniMon/releases).

## Build from source

Requires the .NET SDK 8 or newer, on Windows.

```powershell
dotnet publish src\MiniMon\MiniMon.csproj -c Release -o publish
```

`tests\MiniMon.Probe` prints every sensor MiniMon finds and what it reads on your PC (`--gpuload` compares GPU load methods, `--processes` prints the process list as MiniMon groups it). `tests\MiniMon.LayoutCheck` checks that the table's columns fit at 100% and 150% display scaling, however the values are written, how modules snap, and that adapted colors stay readable. `tests\MiniMon.HeatCheck` is MiniMon built so temperatures can be set from a `heat-test.txt` file next to the exe (lines like `gpu=95`), to try the overheat warning without heating real hardware. `tests\MiniMon.PictureCheck` checks the pictures of the hardware: what's searched for, how they're cut out and colored, and that what opens them is closed off. It answers MiniMon's searches itself, and asks nobody else. `tools\run-tests.ps1` runs all four on .NET 8, 10 and 11, or those of them your PC has, each as if it were the only one. `tools\make-icon.ps1` regenerates the icon, and `tools\build-installer.ps1` builds `installer-out\MiniMonSetup.exe` with [Inno Setup 6](https://jrsoftware.org/isinfo.php).

Every change to MiniMon on `main` is built, tested and released by itself (`.github/workflows/release.yml`), with the version in `MiniMon.csproj`, or the next one if that's released already. Started by hand on another branch, it only builds and tests. `tools\next-release.ps1` shows what the next release would be. Its text ends with the .NET that version needs, from the `TargetFramework` in `MiniMon.csproj`, and the exe's description says the same. MiniMon looks at both before it updates.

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

[PawnIO](https://pawnio.eu/) isn't part of MiniMon.exe: the installer downloads its official setup from [its release page](https://github.com/namazso/PawnIO.Setup/releases) when you choose to install it.

## License

Copyright (c) 2026 valbergProd. All rights reserved. The source code is published for viewing only. You're welcome to download and use `MiniMon.exe` for free for your own use, but not to copy, modify or redistribute the code or the program. See [LICENSE](LICENSE).
