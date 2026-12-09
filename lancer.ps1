# Compile et lance l'aim trainer. Utilise "-Editeur" pour ouvrir le projet dans Godot.
param([switch]$Editeur)

$godot = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages" -Recurse -Filter "Godot_v4*_mono_win64.exe" -ErrorAction SilentlyContinue |
    Select-Object -First 1 -ExpandProperty FullName
if (-not $godot) { Write-Error "Godot 4 .NET introuvable."; exit 1 }

Set-Location $PSScriptRoot
dotnet build AimTrainer.sln -v q
if ($LASTEXITCODE -ne 0) { exit 1 }

if ($Editeur) { & $godot --editor --path . } else { & $godot --path . }
