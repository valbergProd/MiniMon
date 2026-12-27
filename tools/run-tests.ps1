<#
.SYNOPSIS
  Runs the tests in tests\ on .NET 8, 10 and 11, each time as on a PC that has only that one.

  MiniMon starts on the newest .NET it finds (RollForward in MiniMon.csproj), so each one gets a temporary folder
  with a copy of that .NET alone. Settings are kept in there too: yours aren't used or changed. A few windows of
  MiniMon's open meanwhile, and close by themselves: leave them alone. Nothing gets out to the internet: where
  MiniMon would search for pictures, a test answers instead.

  -DotNet  the versions to run on; one that this PC doesn't have is skipped
  -All     one that this PC doesn't have is an error (for .github\workflows\release.yml)
  -Exe     a published MiniMon.exe, which is then started on each of them as well, and has to open a picture
  -Only    just these: LayoutCheck, PictureCheck, Probe, HeatCheck, MiniMon.exe, Pictures (the last two need -Exe)
#>
param([int[]]$DotNet = @(8, 10, 11), [switch]$All, [string]$Exe, [string[]]$Only)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$name = "minimon-tests-$PID"
$work = Join-Path ([IO.Path]::GetTempPath()) $name
$administrator = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
if ($Exe) { $Exe = (Resolve-Path $Exe).Path }
if (Get-Process MiniMon, MiniMon.HeatCheck -ErrorAction SilentlyContinue) {
    throw 'MiniMon is running, and there can be only one: close it first (right-click it and choose Exit).'
}

Add-Type -Namespace MiniMonTests -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, [Out] int[] edges);
[DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
[DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr window);
[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
[DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int process);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string title);

// A process's MiniMon window. (Its MainWindowHandle can be one that Windows itself adds, where there's no taskbar.)
public static IntPtr Of(int process)
{
    IntPtr window = IntPtr.Zero;
    while ((window = FindWindowEx(IntPtr.Zero, window, null, "MiniMon")) != IntPtr.Zero)
    {
        int owner;
        GetWindowThreadProcessId(window, out owner);
        if (owner == process && IsWindowVisible(window))
            break;
    }
    return window;
}
'@

# Copies the newest 8.0.x, say, out of one of .NET's folders on this PC, and returns which one that is.
$installed = dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft\.WindowsDesktop\.App \S+ \[(.+)\]$' } |
    ForEach-Object { Split-Path (Split-Path $Matches[1]) } | Select-Object -First 1
function Copy-Newest([string]$Folder, [int]$Major, [string]$To) {
    $newest = Get-ChildItem "$installed\$Folder" -Directory | Where-Object { $_.Name -match "^$Major\.\d+\.\d+$" } |
        Sort-Object { [version]$_.Name } | Select-Object -Last 1
    if ($newest) {
        New-Item -ItemType Directory "$To\$Folder" | Out-Null
        Copy-Item $newest.FullName "$To\$Folder" -Recurse
        $newest.Name
    }
}

# Each test begins with MiniMon's standard settings, whatever the one before did with them.
function Reset-Settings {
    if (Test-Path "$here\user") { Remove-Item "$here\user" -Recurse -Force }
    New-Item -ItemType Directory "$here\user\AppData\Roaming\MiniMon" | Out-Null
    [IO.File]::WriteAllText("$here\user\AppData\Roaming\MiniMon\settings.ini", "CheckUpdates=False`r`n")
}

# Starts a program that finds only the .NET, the settings and the temporary files in $here, and no way out to the internet.
function Start-Here([string]$File, [string]$Arguments, [switch]$Read) {
    $start = [Diagnostics.ProcessStartInfo]::new($File, $Arguments)
    $start.UseShellExecute = $false
    $start.WorkingDirectory = "$here\temp"
    $start.RedirectStandardOutput = $start.RedirectStandardError = $Read
    $with = $start.EnvironmentVariables
    $with['DOTNET_ROOT'] = $with['DOTNET_ROOT_X64'] = "$here\dotnet"
    $with['TEMP'] = $with['TMP'] = "$here\temp"
    $with['USERPROFILE'] = "$here\user"
    $with['APPDATA'] = "$here\user\AppData\Roaming"
    $with['LOCALAPPDATA'] = "$here\user\AppData\Local"
    $with['HTTP_PROXY'] = $with['HTTPS_PROXY'] = 'http://127.0.0.1:9' # nobody is there
    $with['NO_PROXY'] = '127.0.0.1' # a test's own server
    $with['DOTNET_DISABLE_GUI_ERRORS'] = '1' # no message that waits for a click if it can't start
    [Diagnostics.Process]::Start($start)
}

# One that prints what it does, and ends with 0 if all is well.
function Test-Program([string]$File) {
    $process = Start-Here $File -Read
    $printed = $process.StandardOutput.ReadToEndAsync()
    $errors = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(300000)) { $process.Kill(); throw 'it still runs after 5 minutes' }
    if ($process.ExitCode) { throw "exit code $($process.ExitCode)`n$($printed.Result)$($errors.Result)" }
    if ($printed.Result -notmatch "(?m)^On \.NET $([regex]::Escape($core))\s*$") { throw "it didn't run on .NET $core`n$($printed.Result)" }
    if ($printed.Result -match 'would change your settings') { throw 'it left out what needs settings of its own, though it has them here' }
}

# A MiniMon: when its window is there, something is done with it, and it's closed as the installer does that.
function Test-Window([string]$File, [scriptblock]$Do) {
    $process = Start-Here $File
    try {
        Wait-Until 'its window opened' { [MiniMonTests.Window]::Of($process.Id) -ne 0 }
        $window = [MiniMonTests.Window]::Of($process.Id)
        $runtime = ($process.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' }).FileName
        if ($runtime -notlike "*\$name\$major\dotnet\*") { throw "it runs on $runtime" }
        Start-Sleep 5 # the first readings
        & $Do
        if (-not [MiniMonTests.Window]::IsWindow($window)) { throw 'its window is gone: it closed, or somebody closed it' }
        if (-not [MiniMonTests.Window]::IsWindowEnabled($window)) { throw 'a message is open in front of it' }
        (Start-Here $File '--exit').WaitForExit()
        if (-not $process.WaitForExit(10000)) { throw 'it didn''t close when it was asked to' }
        if ($process.ExitCode) { throw "exit code $($process.ExitCode)" }
    }
    finally {
        if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
    }
}

# For the temperatures MiniMon starts itself again, as administrator. That one waits until the first has closed, and then it opens.
function Test-Again([string]$File) {
    $script:next = $null
    try {
        Test-Window $File {
            $script:next = Start-Here $File "--after $($process.Id)"
            Start-Sleep 2
            if ($next.HasExited -or [MiniMonTests.Window]::Of($next.Id) -ne 0) { throw 'the one that takes its place didn''t wait for it to close' }
        }
        $process = $next
        Wait-Until 'its window opened, after the one before it had closed' { [MiniMonTests.Window]::Of($next.Id) -ne 0 }
        (Start-Here $File '--exit').WaitForExit()
        if (-not $next.WaitForExit(10000)) { throw 'the second one didn''t close when it was asked to' }
    }
    finally {
        if ($next -and -not $next.HasExited) { $next.Kill(); $next.WaitForExit() }
    }
}

function Wait-Until([string]$What, [scriptblock]$Is) {
    for ($i = 0; $i -lt 300; $i++) {
        if ($process.HasExited) { throw ('it ended before {0}: exit code 0x{1:X8}' -f $What, $process.ExitCode) }
        if (& $Is) { return }
        Start-Sleep -Milliseconds 200
    }
    throw "a minute went by before $What"
}

# A published MiniMon.exe opens a picture of the user's own, in the program it closes off for that (it ends with 4 if that didn't start).
function Test-Picture([string]$File) {
    Add-Type -AssemblyName System.Drawing
    $picture = [Drawing.Bitmap]::new(400, 300)
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $graphics.Clear([Drawing.Color]::White)
    $graphics.FillRectangle([Drawing.Brushes]::SteelBlue, 50, 80, 300, 140)
    $graphics.Dispose()
    $picture.Save("$here\temp\card.png")
    $picture.Dispose()
    $finder = Start-Here $File "--pictures `"$here\pictures`" `"`" open card `"$here\temp\card.png`""
    if (-not $finder.WaitForExit(60000)) { $finder.Kill(); throw 'opening a picture took more than a minute' }
    (Start-Here $File '--forget').WaitForExit()
    if ($finder.ExitCode -eq 4 -and $administrator) { return } # it may not start then, but MiniMon never starts it with those rights
    if ($finder.ExitCode) { throw "opening a picture ended with $($finder.ExitCode)" }
    $found = Get-Content "$here\pictures\found.json" -Raw | ConvertFrom-Json
    if ("$($found.parts.card.pictures.width) x $($found.parts.card.pictures.height)" -ne '300 x 140') { throw "the picture wasn't cut out: $(Get-Content "$here\pictures\found.json" -Raw)" }
}

function Test-Unpacked {
    if (Test-Path "$here\temp\.net") { throw "it unpacks files to %TEMP%: $((Get-ChildItem "$here\temp\.net" -Recurse -File).Name)" }
}

function Get-Edges { # left, top, right and bottom
    $edges = [int[]]::new(4)
    if (-not [MiniMonTests.Window]::GetWindowRect($window, $edges)) { throw 'its window is gone: it closed, or somebody closed it' }
    $edges
}

function Get-Width {
    $edges = Get-Edges
    $edges[2] - $edges[0]
}

$tested = $failed = 0
function Test([string]$What, [scriptblock]$Do) {
    if ($Only -and $What -notin $Only) { return }
    $script:tested++
    Reset-Settings
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try { & $Do; $result = 'passed' }
    catch { $result = "FAILED: $($_.Exception.Message)"; $script:failed++ }
    Write-Output ('.NET {0,-8} {1,-12} {2,3:0} s  {3}' -f $core, $What, $clock.Elapsed.TotalSeconds, $result)
}

try {
    foreach ($test in 'LayoutCheck', 'PictureCheck', 'Probe', 'HeatCheck' | Where-Object { -not $Only -or $_ -in $Only }) {
        dotnet build "$root\tests\MiniMon.$test" -c Release -o "$work\$test" -nologo -v q
        if ($LASTEXITCODE) { throw "$test was not built." }
    }
    foreach ($major in $DotNet) {
        $here = "$work\$major"
        # The program that opens pictures is closed off. It can read what's in Program Files, as .NET is, but not here.
        icacls (New-Item -ItemType Directory "$here\dotnet") /grant '*S-1-15-2-1:(OI)(CI)RX' /q | Out-Null
        $core = Copy-Newest 'shared\Microsoft.NETCore.App' $major "$here\dotnet"
        $desktop = Copy-Newest 'shared\Microsoft.WindowsDesktop.App' $major "$here\dotnet"
        if (-not ($core -and $desktop -and (Copy-Newest 'host\fxr' $major "$here\dotnet"))) {
            if ($All) { throw "This PC doesn't have the .NET $major Desktop Runtime." }
            Write-Output ".NET $major isn't on this PC: skipped."
            continue
        }
        New-Item -ItemType Directory "$here\temp" | Out-Null
        Reset-Settings
        $settings = (Start-Here 'powershell.exe' '-NoProfile -Command "[Environment]::GetFolderPath(''ApplicationData'')"' -Read).StandardOutput.ReadToEnd().Trim()
        if ($settings -notlike "*\$name\$major\user\*") { throw "The tests would use the settings in $settings." }

        Test 'LayoutCheck' { Test-Program "$work\LayoutCheck\MiniMon.LayoutCheck.exe" }
        Test 'PictureCheck' { Test-Program "$work\PictureCheck\MiniMon.PictureCheck.exe" }
        Test 'Probe' { Test-Program "$work\Probe\MiniMon.Probe.exe" }

        # Too hot: a warning comes beside the readings, so the window gets wider. Cooler: it goes again.
        # And a look of the user's own has the same window again after one of MiniMon's, which needs another. This one has a frame.
        Test 'HeatCheck' {
            $settings = "$here\user\AppData\Roaming\MiniMon"
            [IO.File]::AppendAllText("$settings\settings.ini", "ShowStatus=False`r`nPictures=False`r`n")
            New-Item -ItemType Directory "$settings\profiles" | Out-Null
            [IO.File]::WriteAllText("$settings\profiles\Mine.ini", "Design=Minimal`nColor.Border=#FF8000`nLook.Border=3`nLook.BackgroundEdges=6|6|6|6`nLook.TextSize=80")
            $temperature = "$work\HeatCheck\heat-test.txt"
            [IO.File]::WriteAllText($temperature, 'gpu=60')
            Test-Window "$work\HeatCheck\MiniMon.HeatCheck.exe" {
                $cool = Get-Width
                [IO.File]::WriteAllText($temperature, 'gpu=95')
                Wait-Until 'it warned at 95 degrees' { (Get-Width) -gt $cool }
                $hot = Get-Width
                [IO.File]::WriteAllText($temperature, 'gpu=60')
                Wait-Until 'the warning went at 60 degrees' { (Get-Width) -lt $hot }
                [IO.File]::WriteAllText($temperature, "gpu=60`nlook=Mine")
                Start-Sleep 3
                $mine = "$(Get-Edges)"
                [IO.File]::WriteAllText($temperature, "gpu=60`nlook=Showcase")
                Wait-Until 'Showcase had a window of its own' { "$(Get-Edges)" -ne $mine }
                Start-Sleep 3
                [IO.File]::WriteAllText($temperature, "gpu=60`nlook=Mine")
                Start-Sleep 3
                if ("$(Get-Edges)" -ne $mine) { throw "a look of the user's own had the window $mine, and after another look $(Get-Edges)" }
            }
        }

        if ($Exe) {
            Test 'MiniMon.exe' { Test-Again $Exe; Test-Unpacked }
            Test 'Pictures' { Test-Picture $Exe; Test-Unpacked }
        }
    }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
if ($failed) { throw "$failed of the tests failed." }
if (-not $tested) { throw 'Nothing was tested.' }
