<#
.SYNOPSIS
  The next release's version and notes, for .github\workflows\release.yml. Publishes nothing: run it to see what the next one would be.

  The version is the one in src\MiniMon\MiniMon.csproj if that hasn't been released, and otherwise the last one
  released with its last number one higher. The notes are the README's changelog for that version, or what the
  commits since the last release say. They end with the .NET it needs, from what MiniMon.csproj is built for:
  MiniMon looks for that sentence before it updates (Updates.NeedsIn), so leave it as it is.

  -Notes  where the notes are written
  -Last   the last release's tag, instead of the newest one in git
#>
param([string]$Notes, [string]$Last)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
[Console]::OutputEncoding = [Text.Encoding]::UTF8 # what git writes

if (git -C $root tag --points-at HEAD --list 'v*') {
    Write-Output 'This commit is released already.'
    return
}
if (-not $Last) {
    $Last = git -C $root tag --list 'v*' --sort=-version:refname | Where-Object { $_ -match '^v\d+\.\d+\.\d+$' } | Select-Object -First 1
}
$project = [IO.File]::ReadAllText("$root\src\MiniMon\MiniMon.csproj")
$wanted = [version]([regex]::Match($project, '<Version>([\d.]+)</Version>').Groups[1].Value)
$dotnet = [regex]::Match($project, '<TargetFramework>net(\d+\.\d+)-windows').Groups[1].Value
if (-not $dotnet) { throw 'MiniMon.csproj doesn''t say which .NET it is built for.' }
$released = if ($Last) { [version]$Last.TrimStart('v') } else { [version]'0.0.0' }
$version = if ($wanted -gt $released) { $wanted } else { [version]::new($released.Major, $released.Minor, $released.Build + 1) }

$readme = [IO.File]::ReadAllText("$root\README.md") -replace "`r`n", "`n"
$section = [regex]::Match($readme, "<summary><b>$([regex]::Escape("$version"))</b></summary>\s*(.*?)\s*</details>", 'Singleline')
$new = if ($section.Success) { $section.Groups[1].Value }
else {
    $range = if ($Last) { "$Last..HEAD" } else { 'HEAD' }
    (git -C $root log $range --no-merges --format=%s -- src installer tools/admin-shortcut.ps1 | ForEach-Object { "- $_" }) -join "`n"
}
if (-not $new) { $new = '- Small changes.' }
$new = $new -replace '\]\(#', '](https://github.com/valbergProd/MiniMon#' # to the README's own sections
$text = @"
## What's new

$new

## Download

**[MiniMonSetup.exe](https://github.com/valbergProd/MiniMon/releases/download/v$version/MiniMonSetup.exe)** installs MiniMon, and what it needs. If you have MiniMon, it offers this update by itself: right-click it and choose **Update available**.

Needs .NET $dotnet or newer: the installer gets it if it's missing.
"@
if ($Notes) { [IO.File]::WriteAllText($Notes, $text) }
if ($env:GITHUB_OUTPUT) { "version=$version" | Out-File $env:GITHUB_OUTPUT -Append -Encoding utf8 }
Write-Output "Next release: $version (the last one: $Last)"
Write-Output $text
