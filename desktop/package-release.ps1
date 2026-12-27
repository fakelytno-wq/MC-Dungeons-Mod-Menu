param([string]$Version='0.5.1')
$ErrorActionPreference='Stop'
if($Version -notmatch '^\d+\.\d+\.\d+$'){throw 'Ungültige Versionsnummer.'}
$projectRoot=Split-Path $PSScriptRoot -Parent
$releaseRoot=Join-Path $projectRoot 'release'
$staging=Join-Path $releaseRoot ('EmeraldForge-'+$Version+'-win-x64')
$stagingDist=Join-Path $staging 'dist'
New-Item -ItemType Directory -Force -Path $stagingDist | Out-Null
$expected=@('README.md','Start-Emerald-Forge.cmd','dist/EmeraldForge.exe','dist/EmeraldForge.ItemBridge.dll')
$existing=@(Get-ChildItem -LiteralPath $staging -Recurse -File)
foreach($file in $existing) {
 $relative=$file.FullName.Substring($staging.Length+1).Replace('\','/')
 if($expected -notcontains $relative){throw ('Unerwartete Datei im Release-Verzeichnis: '+$relative)}
}
foreach($name in @('EmeraldForge.exe','EmeraldForge.ItemBridge.dll')) {
 Copy-Item -LiteralPath (Join-Path $projectRoot ('dist\'+$name)) -Destination (Join-Path $stagingDist $name) -Force
}
foreach($name in @('README.md','Start-Emerald-Forge.cmd')) {
 Copy-Item -LiteralPath (Join-Path $projectRoot $name) -Destination (Join-Path $staging $name) -Force
}
$archive=Join-Path $releaseRoot ('EmeraldForge-'+$Version+'-win-x64.zip')
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $archive -Force
$digest=Get-FileHash -LiteralPath $archive -Algorithm SHA256
[IO.File]::WriteAllText(($archive+'.sha256'),($digest.Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($archive)+[Environment]::NewLine),[Text.UTF8Encoding]::new($false))
Write-Output $archive
