param()
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$appRoot = Join-Path $projectRoot '.build\app'
$testRoot = Join-Path $projectRoot '.build\ui-smoke'
$testBin = Join-Path $testRoot 'bin'
$testTemp = Join-Path $testRoot 'tmp'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach ($name in @('Qing.exe', 'Qing.Core.dll', 'logo.ico')) {
    if (!(Test-Path -LiteralPath (Join-Path $appRoot $name))) { throw "Missing $name. Run scripts/build.ps1 first." }
}
New-Item -ItemType Directory -Path $testBin, $testTemp -Force | Out-Null
$priorTemp = $env:TEMP
$priorTmp = $env:TMP
try {
    $env:TEMP = $testTemp
    $env:TMP = $testTemp
    foreach ($name in @('Qing.exe', 'Qing.Core.dll', 'logo.ico')) {
        Copy-Item -LiteralPath (Join-Path $appRoot $name) -Destination $testBin -Force
    }
    $output = Join-Path $testBin 'Qing.UiSmoke.exe'
    & $compiler /nologo /utf8output /target:exe "/out:$output" "/r:$(Join-Path $testBin 'Qing.exe')" "/r:$(Join-Path $testBin 'Qing.Core.dll')" /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'UiSmoke.cs')
    if ($LASTEXITCODE -ne 0) { throw 'UI test compilation failed.' }
    & $output $projectRoot
    if ($LASTEXITCODE -ne 0) { throw "UI test failed with exit code $LASTEXITCODE." }
} finally { $env:TEMP = $priorTemp; $env:TMP = $priorTmp }
