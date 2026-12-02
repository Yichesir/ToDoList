$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot = Join-Path $projectRoot '.build\modern-ui'
$tempRoot = Join-Path $testRoot 'tmp'
New-Item -ItemType Directory -Force -Path $testRoot,$tempRoot | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$previousTemp = $env:TEMP
$previousTmp = $env:TMP
try {
    $env:TEMP = $tempRoot
    $env:TMP = $tempRoot
    $output = Join-Path $testRoot 'ModernUiTests.exe'
    & $compiler /nologo /utf8output /target:exe "/out:$output" "/resource:$(Join-Path $projectRoot 'assets\logo-small.png'),Qing.Logo" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll (Join-Path $projectRoot 'src\Core.cs') (Join-Path $projectRoot 'src\ModernUI.cs') (Join-Path $projectRoot 'src\Dialogs.cs') (Join-Path $PSScriptRoot 'ModernUiTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Modern UI tests compilation failed.' }
    & $output $projectRoot
    if ($LASTEXITCODE -ne 0) { throw 'Modern UI tests failed.' }
} finally { $env:TEMP=$previousTemp; $env:TMP=$previousTmp }
