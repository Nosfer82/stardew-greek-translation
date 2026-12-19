# Copies the built mod (dll, manifest, fonts, translations) into the game's Mods folder. The game must be closed.
# Usage: .\deploy.ps1 -GameDir "C:\...\Stardew Valley"     (or set the STARDEW_DIR environment variable)
param([string]$GameDir = $env:STARDEW_DIR)
$ErrorActionPreference = "Stop"
if (-not $GameDir -or -not (Test-Path "$GameDir\Mods")) { throw "Give the game folder with -GameDir or STARDEW_DIR (SMAPI must be installed there)." }
$p = $PSScriptRoot
$m = Join-Path $GameDir "Mods\StardewGreek"
if (Test-Path "$m\translations") { Remove-Item "$m\translations" -Recurse -Force }
New-Item -ItemType Directory -Force "$m\assets", "$m\translations" | Out-Null
Copy-Item "$p\greek-mod\manifest.json", "$p\greek-mod\GreekTranslation.dll" $m -Force
Copy-Item "$p\greek-mod\assets\*" "$m\assets" -Force
Copy-Item "$p\text-el\*" "$m\translations" -Recurse -Force
$n = (Get-ChildItem "$m\translations" -Recurse -File).Count
"Installed: $n translation files -> $m"
