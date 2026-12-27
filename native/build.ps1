param([string]$Compiler='')
$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Force -Path (Join-Path $projectRoot 'dist') | Out-Null
if(-not $Compiler){$Compiler=Join-Path $projectRoot 'tools\zig-x86_64-windows-0.14.1\zig.exe'}
if(-not(Test-Path -LiteralPath $Compiler)){throw 'Portablen Zig 0.14.1 bereitstellen oder -Compiler angeben. Siehe native/README.md.'}
$env:ZIG_GLOBAL_CACHE_DIR=Join-Path $projectRoot 'tools\zig-cache'
& $Compiler cc -target x86_64-windows-gnu -shared -fms-extensions -O2 -Wall -Wextra -o (Join-Path $projectRoot 'dist\EmeraldForge.ItemBridge.dll') (Join-Path $PSScriptRoot 'ForgeItemBridge.c') -luser32
if($LASTEXITCODE -ne 0){throw 'Native Item-Erweiterung konnte nicht gebaut werden.'}
