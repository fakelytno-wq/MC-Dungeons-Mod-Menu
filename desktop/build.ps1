param([string]$OutputName='EmeraldForge.exe')
$ErrorActionPreference='Stop'
if([IO.Path]::GetFileName($OutputName) -ne $OutputName -or -not $OutputName.EndsWith('.exe')){throw 'OutputName muss ein EXE-Dateiname sein.'}
$projectRoot=if($PSScriptRoot){Split-Path $PSScriptRoot -Parent}else{(Get-Location).Path}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(-not(Test-Path -LiteralPath $compiler)){throw 'Der .NET-Framework-C#-Compiler fehlt.'}
$output=Join-Path $projectRoot 'dist'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$lines=New-Object 'System.Collections.Generic.List[string]'
$lines.Add('/nologo');$lines.Add('/target:winexe');$lines.Add('/platform:x64');$lines.Add('/optimize+');$lines.Add('/unsafe+');$lines.Add('/codepage:65001')
$lines.Add('/out:"'+(Join-Path $output $OutputName)+'"')
$lines.Add('/win32manifest:"'+(Join-Path $projectRoot 'desktop\app.manifest')+'"')
foreach($reference in @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll')){$lines.Add('/reference:'+ $reference)}
foreach($source in @('LiveMemory.cs','ForgeReader.cs','ForgeActions.cs','ForgeItemCreation.cs','desktop\AssemblyInfo.cs','desktop\EmeraldForgeDesktop.cs','desktop\ForgeLanguage.cs','desktop\ForgeWindow.Language.cs','desktop\ForgeWindow.Items.cs')){$lines.Add('"'+(Join-Path $projectRoot $source)+'"')}
foreach($file in @('data/items.json','data/localized-items.json','data/enchantments.json','data/localized-enchantments.json')){
 $full=Join-Path $projectRoot $file
 if(-not(Test-Path -LiteralPath $full)){throw ('Fehlende Metadaten: '+$file)}
 $lines.Add('/resource:"'+$full+'",'+$file.Replace('/','.'))
}
foreach($file in Get-ChildItem -LiteralPath (Join-Path $projectRoot 'assets\items') -Filter '*.png' -File){
 $lines.Add('/resource:"'+$file.FullName+'",assets.items.'+$file.Name)
}
$responsePath=Join-Path $projectRoot 'desktop\build.rsp'
[IO.File]::WriteAllLines($responsePath,$lines,[Text.UTF8Encoding]::new($true))
& $compiler ('@'+$responsePath)
if($LASTEXITCODE -ne 0){throw 'Kompilierung fehlgeschlagen.'}
Write-Output (Join-Path $output $OutputName)
