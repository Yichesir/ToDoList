param([ValidateRange(1, 30)][int]$SampleSeconds = 10)
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$appRoot = Join-Path $projectRoot '.build\app'
$tempRoot = Join-Path $projectRoot '.build\tmp'
New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
$results = @()
foreach ($scenario in @('hidden', 'foreground', 'widgets-idle', 'widgets-running')) {
    $dataPath = Join-Path $projectRoot ('.build\perf-' + $scenario + '-' + [Guid]::NewGuid().ToString('N'))
    if ($scenario.StartsWith('widgets-')) {
        New-Item -ItemType Directory -Path $dataPath -Force | Out-Null
        $clockState = $null
        if ($scenario -eq 'widgets-running') {
            $clockState = @{ Mode='focus'; Minutes=25; Running=$true; RemainingTicks=[TimeSpan]::FromMinutes(25).Ticks; DeadlineUtcTicks=[DateTime]::UtcNow.AddMinutes(25).Ticks; SessionId=[Guid]::NewGuid().ToString('N') }
        }
        $settings = @{ Version=1; DesktopEnabled=$true; TimerVisible=$true; TimerPinned=$true; DesktopX=80; DesktopY=100; TimerX=460; TimerY=100; Clock=$clockState }
        [IO.File]::WriteAllText((Join-Path $dataPath 'ui.json'), ($settings | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
    }
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = Join-Path $appRoot 'Qing.exe'
    $info.Arguments = '--data-dir "' + $dataPath + '"'
    if ($scenario -ne 'foreground') { $info.Arguments += ' --hidden' }
    $info.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $appRoot
    $info.EnvironmentVariables['TEMP'] = $tempRoot
    $info.EnvironmentVariables['TMP'] = $tempRoot
    $startup = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($info)
    try {
        $ready = $process.WaitForInputIdle(10000)
        $startup.Stop()
        Start-Sleep -Seconds 3
        $process.Refresh()
        $cpuStart = $process.TotalProcessorTime.TotalMilliseconds
        $clock = [Diagnostics.Stopwatch]::StartNew()
        Start-Sleep -Seconds $SampleSeconds
        $clock.Stop()
        $process.Refresh()
        $cpuMs = $process.TotalProcessorTime.TotalMilliseconds - $cpuStart
        $results += [pscustomobject]@{
            Scenario = $scenario
            Ready = $ready
            StartupInputIdleMs = $startup.ElapsedMilliseconds
            SampleSeconds = [Math]::Round($clock.Elapsed.TotalSeconds, 3)
            CpuMilliseconds = [Math]::Round($cpuMs, 3)
            CpuPercentOneCore = [Math]::Round(100 * $cpuMs / $clock.Elapsed.TotalMilliseconds, 4)
            PrivateMiB = [Math]::Round($process.PrivateMemorySize64 / 1MB, 2)
            WorkingSetMiB = [Math]::Round($process.WorkingSet64 / 1MB, 2)
            Threads = $process.Threads.Count
            Handles = $process.HandleCount
            MainWindowHandle = $process.MainWindowHandle.ToInt64()
        }
    } finally {
        # Only this function's own, empty-data benchmark process is terminated.
        if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
}
$json = $results | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $projectRoot '.build\performance.json'), $json, (New-Object Text.UTF8Encoding $false))
Write-Output $json
