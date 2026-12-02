$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot = Join-Path $projectRoot ('.build\tests\core-' + [Guid]::NewGuid().ToString('N'))
$tempRoot = Join-Path $testRoot 'tmp'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw 'The existing .NET Framework compiler was not found. No environment will be installed.'
}
New-Item -ItemType Directory -Force -Path $testRoot, $tempRoot | Out-Null
$previousTemp = $env:TEMP
$previousTmp = $env:TMP
$env:TEMP = $tempRoot
$env:TMP = $tempRoot
try {
    $testExecutable = Join-Path $testRoot 'CoreTests.exe'
    & $compiler /nologo /utf8output /optimize+ /target:exe "/out:$testExecutable" /r:System.Web.Extensions.dll (Join-Path $projectRoot 'src\Core.cs') (Join-Path $projectRoot 'tests\CoreTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Core test compilation failed: $LASTEXITCODE" }
    & $testExecutable (Join-Path $testRoot 'data')
    if ($LASTEXITCODE -ne 0) { throw "Core tests failed: $LASTEXITCODE" }
    Write-Output "Isolated test artifacts: $testRoot"
} finally {
    $env:TEMP = $previousTemp
    $env:TMP = $previousTmp
}
