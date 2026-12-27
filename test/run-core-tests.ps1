$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot -Parent
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach($test in @('ForgeActionsTests','ForgeItemCreationTests')) {
 $arguments=New-Object 'System.Collections.Generic.List[string]'
 foreach($flag in @('/nologo','/target:exe','/platform:x64','/unsafe+','/codepage:65001',('/out:"'+(Join-Path $PSScriptRoot ($test+'.exe'))+'"'),'/reference:System.Web.Extensions.dll')){$arguments.Add($flag)}
 foreach($source in @('LiveMemory.cs','ForgeReader.cs','ForgeActions.cs','ForgeItemCreation.cs',('test\'+$test+'.cs'))){$arguments.Add('"'+(Join-Path $projectRoot $source)+'"')}
 foreach($resource in @('items','localized-items','enchantments','localized-enchantments')){$arguments.Add('/resource:"'+(Join-Path $projectRoot ('data\'+$resource+'.json'))+'",data.'+$resource+'.json')}
 $response=Join-Path $PSScriptRoot ($test+'.rsp')
 [IO.File]::WriteAllLines($response,$arguments,[Text.UTF8Encoding]::new($true))
 & $compiler ('@'+$response)
 if($LASTEXITCODE -ne 0){throw "Kompilierung fehlgeschlagen: $test"}
 & (Join-Path $PSScriptRoot ($test+'.exe')) | Select-Object -Last 3
 if($LASTEXITCODE -ne 0){throw "Test fehlgeschlagen: $test"}
}
