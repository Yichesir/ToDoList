param([string]$SetupPath)
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$SetupPath) { $SetupPath = Join-Path $projectRoot 'release\ToDoList-1.1.2-Setup.exe' }
$testRoot = Join-Path $projectRoot ('.build\installer-test-' + [Guid]::NewGuid().ToString('N'))
$target = Join-Path $testRoot 'Qing'
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
function Assert([bool]$Condition, [string]$Message) { if (!$Condition) { throw $Message } }
function Run-Setup([string]$Destination, [switch]$Uninstall, [int]$Expected = 0) {
    $processInfo = New-Object Diagnostics.ProcessStartInfo
    $processInfo.FileName = $SetupPath
    $processInfo.Arguments = '--silent --install-dir "' + $Destination + '"'
    if ($Uninstall) { $processInfo.Arguments += ' --uninstall' }
    $processInfo.UseShellExecute = $false
    $processInfo.CreateNoWindow = $true
    $processInfo.RedirectStandardError = $true
    $processInfo.EnvironmentVariables['TEMP'] = $testRoot
    $processInfo.EnvironmentVariables['TMP'] = $testRoot
    $process = [Diagnostics.Process]::Start($processInfo)
    $errorOutput = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    $exitCode = $process.ExitCode
    $process.Dispose()
    Assert ($exitCode -eq $Expected) "Setup exit $exitCode (expected $Expected): $errorOutput"
}
Run-Setup $target
foreach ($filename in @('Qing.exe','Qing.Core.dll','Qing.Mcp.exe','logo.ico','.qing-install','Qing-Setup.exe')) {
    Assert (Test-Path -LiteralPath (Join-Path $target $filename)) "Missing installed file: $filename"
}
$dataDirectory = Join-Path $target 'data'
New-Item -ItemType Directory -Path $dataDirectory | Out-Null
[IO.File]::WriteAllText((Join-Path $dataDirectory 'keep.txt'), 'preserve-user-data')
[IO.File]::WriteAllText((Join-Path $target 'personal.txt'), 'preserve-extra-files')
Run-Setup $target
Assert ([IO.File]::ReadAllText((Join-Path $dataDirectory 'keep.txt')) -eq 'preserve-user-data') 'Repair damaged data'
$locked = [IO.File]::Open((Join-Path $target 'Qing.Core.dll'), [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
try { Run-Setup $target -Expected 1 } finally { $locked.Dispose() }
Assert (Test-Path -LiteralPath (Join-Path $target 'Qing.exe')) 'Locked repair damaged existing installation'
Run-Setup $target -Uninstall
Assert (!(Test-Path -LiteralPath (Join-Path $target 'Qing.exe'))) 'Uninstall left app executable'
Assert ([IO.File]::ReadAllText((Join-Path $dataDirectory 'keep.txt')) -eq 'preserve-user-data') 'Uninstall damaged data'
Assert ([IO.File]::ReadAllText((Join-Path $target 'personal.txt')) -eq 'preserve-extra-files') 'Uninstall damaged extra files'
Run-Setup $target
Assert ([IO.File]::ReadAllText((Join-Path $dataDirectory 'keep.txt')) -eq 'preserve-user-data') 'Reinstall damaged data'
Run-Setup $target -Uninstall
Run-Setup $testRoot -Expected 1
Run-Setup $testRoot -Uninstall -Expected 1
Run-Setup $projectRoot -Expected 1
Run-Setup ([IO.Path]::GetFullPath((Join-Path $projectRoot '..\Qing-outside-must-not-exist'))) -Expected 1
Run-Setup (Join-Path $projectRoot '..\TodoList-escape\Qing') -Expected 1
$junctionTarget = Join-Path $testRoot 'junction-target'
New-Item -ItemType Directory -Path $junctionTarget | Out-Null
$junction = Join-Path $testRoot 'junction'
New-Item -ItemType Junction -Path $junction -Target $junctionTarget | Out-Null
Run-Setup (Join-Path $junction 'Qing') -Expected 1
Assert (!(Test-Path -LiteralPath (Join-Path $junctionTarget 'Qing'))) 'Installer followed a junction'
Write-Output 'PASS: install, repair, locked-file rejection, uninstall/reinstall/data preservation, unowned-directory rejection, root/outside/traversal/junction rejection.'
Write-Output "Test artifacts: $testRoot"
