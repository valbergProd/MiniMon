<#
.SYNOPSIS
  Runs the tests in tests\ on .NET 8, 10 and 11, each time as on a PC that has only that one.

  MiniMon starts on the newest .NET it finds (RollForward in MiniMon.csproj), so each one gets a temporary folder
  with a copy of that .NET alone. Settings are kept in there too: yours aren't used or changed. A few windows of
  MiniMon's open meanwhile, and close by themselves.

  -DotNet  the versions to run on; one that this PC doesn't have is skipped
  -All     one that this PC doesn't have is an error (for .github\workflows\release.yml)
  -Exe     a published MiniMon.exe, which is then started on each of them as well
#>
param([int[]]$DotNet = @(8, 10, 11), [switch]$All, [string]$Exe)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$name = "minimon-tests-$PID"
$work = Join-Path ([IO.Path]::GetTempPath()) $name
if ($Exe) { $Exe = (Resolve-Path $Exe).Path }
if (Get-Process MiniMon, MiniMon.HeatCheck -ErrorAction SilentlyContinue) {
    throw 'MiniMon is running, and there can be only one: close it first (right-click it and choose Exit).'
}

Add-Type -Namespace MiniMonTests -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, [Out] int[] edges);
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

# Starts a program that finds only the .NET, the settings and the temporary files in $here.
function Start-Here([string]$File, [string]$Arguments, [switch]$Read) {
    $start = [Diagnostics.ProcessStartInfo]::new($File, $Arguments)
    $start.UseShellExecute = $false
    $start.WorkingDirectory = "$here\temp"
    $start.RedirectStandardOutput = $Read
    $with = $start.EnvironmentVariables
    $with['DOTNET_ROOT'] = $with['DOTNET_ROOT_X64'] = "$here\dotnet"
    $with['TEMP'] = $with['TMP'] = "$here\temp"
    $with['USERPROFILE'] = "$here\user"
    $with['DOTNET_DISABLE_GUI_ERRORS'] = '1' # no message that waits for a click if it can't start
    [Diagnostics.Process]::Start($start)
}

# One that prints what it does, and ends with 0 if all is well.
function Test-Program([string]$File) {
    $process = Start-Here $File -Read
    $printed = $process.StandardOutput.ReadToEndAsync()
    if (-not $process.WaitForExit(300000)) { $process.Kill(); throw 'it still runs after 5 minutes' }
    if ($process.ExitCode) { throw "exit code $($process.ExitCode)`n$($printed.Result)" }
    if ($printed.Result -notmatch "(?m)^On \.NET $([regex]::Escape($core))\s*$") { throw "it didn't run on .NET $core`n$($printed.Result)" }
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
        if (-not [MiniMonTests.Window]::IsWindowEnabled($window)) { throw 'a message is open in front of it' }
        (Start-Here $File '--exit').WaitForExit()
        if (-not $process.WaitForExit(10000)) { throw 'it didn''t close when it was asked to' }
        if ($process.ExitCode) { throw "exit code $($process.ExitCode)" }
    }
    finally {
        if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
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

function Get-Width {
    $edges = [int[]]::new(4)
    [MiniMonTests.Window]::GetWindowRect($window, $edges) | Out-Null
    $edges[2] - $edges[0]
}

$failed = 0
function Test([string]$What, [scriptblock]$Do) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try { & $Do; $result = 'passed' }
    catch { $result = "FAILED: $($_.Exception.Message)"; $script:failed++ }
    Write-Output ('.NET {0,-8} {1,-12} {2,3:0} s  {3}' -f $core, $What, $clock.Elapsed.TotalSeconds, $result)
}

try {
    foreach ($test in 'LayoutCheck', 'Probe', 'HeatCheck') {
        dotnet build "$root\tests\MiniMon.$test" -c Release -o "$work\$test" -nologo -v q
        if ($LASTEXITCODE) { throw "$test was not built." }
    }
    foreach ($major in $DotNet) {
        $here = "$work\$major"
        $core = Copy-Newest 'shared\Microsoft.NETCore.App' $major "$here\dotnet"
        $desktop = Copy-Newest 'shared\Microsoft.WindowsDesktop.App' $major "$here\dotnet"
        if (-not ($core -and $desktop -and (Copy-Newest 'host\fxr' $major "$here\dotnet"))) {
            if ($All) { throw "This PC doesn't have the .NET $major Desktop Runtime." }
            Write-Output ".NET $major isn't on this PC: skipped."
            continue
        }
        New-Item -ItemType Directory "$here\temp", "$here\user\AppData\Roaming\MiniMon" | Out-Null
        [IO.File]::WriteAllText("$here\user\AppData\Roaming\MiniMon\settings.ini", "CheckUpdates=False`r`n")
        $settings = (Start-Here 'powershell.exe' '-NoProfile -Command "[Environment]::GetFolderPath(''ApplicationData'')"' -Read).StandardOutput.ReadToEnd().Trim()
        if ($settings -notlike "*\$name\$major\user\*") { throw "The tests would use the settings in $settings." }

        Test 'LayoutCheck' { Test-Program "$work\LayoutCheck\MiniMon.LayoutCheck.exe" }
        Test 'Probe' { Test-Program "$work\Probe\MiniMon.Probe.exe" }

        # Too hot: a warning comes beside the readings, so the window gets wider. Cooler: it goes again.
        Test 'HeatCheck' {
            $temperature = "$work\HeatCheck\heat-test.txt"
            [IO.File]::WriteAllText($temperature, 'gpu=60')
            Test-Window "$work\HeatCheck\MiniMon.HeatCheck.exe" {
                $cool = Get-Width
                [IO.File]::WriteAllText($temperature, 'gpu=95')
                Wait-Until 'it warned at 95 degrees' { (Get-Width) -gt $cool }
                $hot = Get-Width
                [IO.File]::WriteAllText($temperature, 'gpu=60')
                Wait-Until 'the warning went at 60 degrees' { (Get-Width) -lt $hot }
            }
        }

        if ($Exe) {
            Test 'MiniMon.exe' {
                Test-Window $Exe {}
                if (Test-Path "$here\temp\.net") { throw "it unpacks files to %TEMP%: $((Get-ChildItem "$here\temp\.net" -Recurse -File).Name)" }
            }
        }
    }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
if ($failed) { throw "$failed of the tests failed." }
