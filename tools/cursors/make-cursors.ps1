# Draws the cursor set into the cursors folder. Nothing is downloaded, the registry is not touched.
param([string]$Out = (Join-Path $PSScriptRoot '..\..\cursors'))
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path -LiteralPath $Out).ProviderPath
Add-Type -Path (Join-Path $PSScriptRoot 'CursorGen.cs') -ReferencedAssemblies System.Drawing
[MacShellCursors.Generator]::Build($Out)
