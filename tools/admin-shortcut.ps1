<#
.SYNOPSIS
  Creates (or with -Remove, deletes) a desktop shortcut that starts MiniMon as administrator
  without a UAC prompt, via a scheduled task with "Run with highest privileges".

  Must be run elevated once; that is the only UAC prompt. Run it from a normal PowerShell and it
  re-launches itself elevated, passing your user name and desktop path along so the task and the
  shortcut belong to you even if a different admin account approves the prompt.

  Uses MiniMon.exe next to this script (as in a downloaded release), otherwise the repository's
  publish\MiniMon.exe, unless -Exe names another path.
#>
param(
    [switch]$Remove,
    [string]$User = "$env:USERDOMAIN\$env:USERNAME",
    [string]$Desktop = [Environment]::GetFolderPath('Desktop'),
    [string]$Exe = $(if (Test-Path (Join-Path $PSScriptRoot 'MiniMon.exe')) { Join-Path $PSScriptRoot 'MiniMon.exe' }
                     else { Join-Path $PSScriptRoot '..\publish\MiniMon.exe' })
)
$ErrorActionPreference = 'Stop'
$TaskName = 'MiniMon (admin)'
$Shortcut = Join-Path $Desktop 'MiniMon (admin).lnk'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"",
                 '-User', "`"$User`"", '-Desktop', "`"$Desktop`"", '-Exe', "`"$Exe`"")
    if ($Remove) { $argList += '-Remove' }
    $p = Start-Process powershell.exe -Verb RunAs -ArgumentList $argList -Wait -PassThru
    exit $p.ExitCode
}

try {
    # The app used to be called MiniTemp: remove its task and shortcut so only one remains.
    Unregister-ScheduledTask -TaskName 'MiniTemp (admin)' -Confirm:$false -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $Desktop 'MiniTemp (admin).lnk') -ErrorAction SilentlyContinue

    if ($Remove) {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
        Remove-Item $Shortcut -ErrorAction SilentlyContinue
        exit 0
    }

    $Exe = (Resolve-Path $Exe).Path
    $action = New-ScheduledTaskAction -Execute $Exe -WorkingDirectory (Split-Path $Exe)
    $principal = New-ScheduledTaskPrincipal -UserId $User -LogonType Interactive -RunLevel Highest
    # No 72-hour time limit (the default would kill MiniMon), keep running on battery,
    # never start a second copy. Priority 7 = below-normal process, out of the way of games.
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries `
        -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -Priority 7
    Register-ScheduledTask -TaskName $TaskName -Action $action -Principal $principal -Settings $settings `
        -Description 'Starts MiniMon elevated so CPU/DIMM temperatures can be read (needs PawnIO).' -Force | Out-Null

    $shell = New-Object -ComObject WScript.Shell
    $lnk = $shell.CreateShortcut($Shortcut)
    $lnk.TargetPath = Join-Path $env:SystemRoot 'System32\schtasks.exe'
    $lnk.Arguments = "/run /tn `"$TaskName`""
    $lnk.IconLocation = "$Exe,0"
    $lnk.WindowStyle = 7   # minimized: hides the brief schtasks console flash
    $lnk.Description = 'MiniMon as administrator (no UAC prompt)'
    $lnk.Save()
    exit 0
}
catch {
    Write-Error $_
    exit 1
}
