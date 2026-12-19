# Compiles the mod against the game's own DLLs (needs a .NET SDK, and SMAPI installed in the game folder).
# Usage: .\build.ps1 -GameDir "C:\...\Stardew Valley"     (or set the STARDEW_DIR environment variable)
param([string]$GameDir = $env:STARDEW_DIR)
$ErrorActionPreference = "Stop"
if (-not $GameDir -or -not (Test-Path "$GameDir\StardewModdingAPI.dll")) { throw "Give the game folder with -GameDir or STARDEW_DIR (SMAPI must be installed there)." }
$sdk = (dotnet --list-sdks | Select-Object -Last 1)
if ($sdk -notmatch '^(\S+) \[(.+)\]$') { throw "No .NET SDK found." }
$csc = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$names = "StardewModdingAPI", "Stardew Valley", "StardewValley.GameData", "MonoGame.Framework", "BmFont", "System.Private.CoreLib",
         "System.Runtime", "System.Collections", "netstandard", "System.Linq", "System.Runtime.Extensions"
$refs = $names | ForEach-Object { "-r:$GameDir\$_.dll" }
$mod = Join-Path $PSScriptRoot "greek-mod"
dotnet $csc -nologo -nostdlib -noconfig -target:library -optimize -deterministic "-pathmap:$PSScriptRoot=." -langversion:10 -nullable:disable "-out:$mod\GreekTranslation.dll" $refs "$mod\src\ModEntry.cs"
if ($LASTEXITCODE -ne 0) { throw "Compile failed." }
"Built: $mod\GreekTranslation.dll"
