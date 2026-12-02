$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot = Join-Path $projectRoot '.build\state-tests\bin'
$tempRoot = Join-Path $projectRoot '.build\state-tests\tmp'
New-Item -ItemType Directory -Force -Path $testRoot,$tempRoot | Out-Null
$priorTemp=$env:TEMP
$priorTmp=$env:TMP
try {
    $env:TEMP=$tempRoot
    $env:TMP=$tempRoot
    foreach($name in @('Qing.exe','Qing.Core.dll','Qing.exe.config','logo.ico')) {
        Copy-Item -LiteralPath (Join-Path $projectRoot ".build\app\$name") -Destination (Join-Path $testRoot $name) -Force
    }
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $output=Join-Path $testRoot 'StateTests.exe'
    & $compiler /nologo /utf8output /target:exe "/out:$output" "/r:$(Join-Path $testRoot 'Qing.exe')" "/r:$(Join-Path $testRoot 'Qing.Core.dll')" /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'StateTests.cs')
    if($LASTEXITCODE -ne 0){throw 'State test compile failed'}
    & $output $projectRoot
    if($LASTEXITCODE -ne 0){throw 'State tests failed'}
} finally {$env:TEMP=$priorTemp;$env:TMP=$priorTmp}
