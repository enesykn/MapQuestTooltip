# Builds MapQuestTooltip.dll next to this script.
# Usage: .\build.ps1 -Game "C:\path\to\Tainted Grail FoA"
param([Parameter(Mandatory = $true)][string]$Game)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $Game 'Fall of Avalon_Data\Managed'
$core = Join-Path $Game 'BepInEx\core'
$sdk = & dotnet --list-sdks | Select-Object -Last 1
if ($sdk -notmatch '^(\S+) \[(.+)\]$') { throw 'No .NET SDK found.' }
$csc = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$refs = @("$core\BepInEx.dll", "$core\0Harmony.dll") +
    (Get-ChildItem "$managed\*.dll" | Select-Object -ExpandProperty FullName)
$rsp = @('/nostdlib+', '/target:library', '/optimize+', '/deterministic+',
    "/out:`"$PSScriptRoot\MapQuestTooltip.dll`"", "`"$PSScriptRoot\Plugin.cs`"") + ($refs | ForEach-Object { "/r:`"$_`"" })
$rspFile = Join-Path $env:TEMP 'MapQuestTooltip.rsp'
$rsp | Set-Content $rspFile -Encoding utf8
& dotnet $csc /nologo /noconfig "@$rspFile"
if ($LASTEXITCODE -ne 0) { throw "Build failed: $LASTEXITCODE" }
Get-FileHash "$PSScriptRoot\MapQuestTooltip.dll" -Algorithm SHA256
