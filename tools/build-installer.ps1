<#
.SYNOPSIS
  Builds installer-out\MiniMonSetup.exe: MiniMon published, and installer\MiniMon.iss made with Inno Setup 6
  (https://jrsoftware.org/isinfo.php, which must be installed).

  -Test makes one that leaves a running MiniMon alone, for trying the installer while MiniMon runs.
#>
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'installer-out\app'

dotnet publish (Join-Path $root 'src\MiniMon\MiniMon.csproj') -c Release -o $app -nologo -v q
if ($LASTEXITCODE) { throw 'MiniMon was not built.' }
$version = (Get-Item (Join-Path $app 'MiniMon.exe')).VersionInfo.ProductVersion.Split('+')[0]

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
          "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is needed: https://jrsoftware.org/isinfo.php' }
$defines = @("/DAppVersion=$version", "/DSource=$app")
if ($Test) { $defines += '/DTEST' }
& $iscc /Q @defines (Join-Path $root 'installer\MiniMon.iss')
if ($LASTEXITCODE) { throw 'The installer was not built.' }
Get-Item (Join-Path $root 'installer-out\MiniMonSetup.exe') | Select-Object Name, Length, LastWriteTime
