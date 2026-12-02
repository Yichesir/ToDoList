param([string]$WorkspaceRoot = '')
$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$package=Join-Path $projectRoot 'release\ToDoList-1.1.2-Setup.exe'
$external=!!$WorkspaceRoot
if(!$WorkspaceRoot){$WorkspaceRoot=Join-Path $projectRoot ('.build\public-release-'+[Guid]::NewGuid().ToString('N'))}
$WorkspaceRoot=[IO.Path]::GetFullPath($WorkspaceRoot).TrimEnd('\')
if(!(Test-Path -LiteralPath $package)){throw 'Build the release first'}
if(Test-Path -LiteralPath $WorkspaceRoot){throw 'Test workspace must not already exist'}
if($WorkspaceRoot -eq [IO.Path]::GetPathRoot($WorkspaceRoot).TrimEnd('\')){throw 'Refusing a volume root'}
for($part=$WorkspaceRoot;$part;$part=[IO.Path]::GetDirectoryName($part)){
    if((Test-Path -LiteralPath $part) -and ((Get-Item -LiteralPath $part -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked workspace refused'}
    if($external -and (Test-Path -LiteralPath (Join-Path $part '.todolist-workspace'))){throw 'External test workspace must be outside a source anchor'}
}
New-Item -ItemType Directory -Path $WorkspaceRoot | Out-Null
if(!$external){[IO.File]::WriteAllText((Join-Path $WorkspaceRoot '.todolist-workspace'),"ToDoList workspace v1`n")}
$localSetup=Join-Path $WorkspaceRoot 'ToDoList-1.1.2-Setup.exe'
Copy-Item -LiteralPath $package -Destination $localSetup
$script:checks=0
function Assert([bool]$condition,[string]$name){if(!$condition){throw $name};$script:checks++;Write-Output ('PASS '+$name)}
function Start-Owned([string]$exe,[string]$arguments){
    $info=New-Object Diagnostics.ProcessStartInfo;$info.FileName=$exe;$info.Arguments=$arguments;$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $info.EnvironmentVariables['TEMP']=$WorkspaceRoot;$info.EnvironmentVariables['TMP']=$WorkspaceRoot
    return [Diagnostics.Process]::Start($info)
}
function Run-Setup([string]$exe,[string]$target,[int]$expected=0,[string]$extra=''){
    $process=Start-Owned $exe ('--silent --install-dir "'+$target+'" '+$extra)
    if(!$process.WaitForExit(20000)){$process.Kill();$process.WaitForExit();$process.Dispose();throw 'Setup timeout'}
    $result=$process.ExitCode;$process.Dispose();Assert ($result -eq $expected) 'installer returns expected outcome'
}
function Stop-Owned([string]$target){Get-Process Qing -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq (Join-Path $target 'Qing.exe')} | ForEach-Object {Stop-Process -Id $_.Id;$_.WaitForExit()}}
function Wait-Log([string]$target,[string]$state){$watch=[Diagnostics.Stopwatch]::StartNew();$log=Join-Path $target '.updates\update.log';while($watch.ElapsedMilliseconds -lt 15000){if((Test-Path -LiteralPath $log) -and [IO.File]::ReadAllText($log).Contains(' '+$state+' ')){return};Start-Sleep -Milliseconds 100};throw 'Update log timeout'}

$target=Join-Path $WorkspaceRoot 'installed\Qing'
Run-Setup $localSetup $target
$marker=Join-Path $target '.qing-install';$markerText=[IO.File]::ReadAllText($marker)
Assert ($markerText.Contains('workspace='+$WorkspaceRoot+"`n") -and $markerText.Contains('installation='+$target+"`n")) 'relocated package persists runtime workspace and installation binding'
$data=Join-Path $WorkspaceRoot 'custom-data';New-Item -ItemType Directory -Path $data | Out-Null
[IO.File]::WriteAllText((Join-Path $data 'qing.json'),'{"Version":1,"Tasks":[],"Goals":[],"FocusSessions":0,"FocusMinutes":0}')
$dataHash=(Get-FileHash -LiteralPath (Join-Path $data 'qing.json')).Hash
Run-Setup (Join-Path $target 'Qing-Setup.exe') $target
Assert ([IO.File]::ReadAllText($marker) -eq $markerText) 'installed repair keeps original runtime workspace'
$cached=Join-Path $target '.updates\probe';New-Item -ItemType Directory -Path $cached -Force | Out-Null
$cachedSetup=Join-Path $cached 'Setup.exe';Copy-Item -LiteralPath $localSetup -Destination $cachedSetup
Run-Setup $cachedSetup $target
Assert ([IO.File]::ReadAllText($marker) -eq $markerText) 'cached installer resolves enclosing installation marker'

$badRoots=@('relative',([IO.Path]::GetPathRoot($WorkspaceRoot)),(Join-Path $WorkspaceRoot 'missing'),(Join-Path $WorkspaceRoot '..'))
foreach($badRoot in $badRoots){[IO.File]::WriteAllText($marker,$markerText.Replace('workspace='+$WorkspaceRoot,'workspace='+$badRoot));Run-Setup $cachedSetup $target 1}
[IO.File]::WriteAllText($marker,$markerText.Replace('installation='+$target,'installation='+(Join-Path $WorkspaceRoot 'different')));Run-Setup $cachedSetup $target 1
[IO.File]::WriteAllText($marker,$markerText+"workspace=$WorkspaceRoot`n");Run-Setup $cachedSetup $target 1
[IO.File]::WriteAllText($marker,$markerText+"installation=$target`n");Run-Setup $cachedSetup $target 1
[IO.File]::WriteAllText($marker,$markerText)
Move-Item -LiteralPath $marker -Destination ($marker+'.disabled')
try{Run-Setup $cachedSetup $target 1}finally{Move-Item -LiteralPath ($marker+'.disabled') -Destination $marker}
$moved=Join-Path $WorkspaceRoot 'moved';New-Item -ItemType Directory -Path $moved | Out-Null
Copy-Item -LiteralPath $marker -Destination $moved
Copy-Item -LiteralPath (Join-Path $target 'Qing-Setup.exe') -Destination $moved
Run-Setup (Join-Path $moved 'Qing-Setup.exe') $moved 1
Assert (Test-Path -LiteralPath (Join-Path $target 'Qing.exe')) 'malformed markers never remove installed application'
$junction=Join-Path $WorkspaceRoot 'linked';New-Item -ItemType Junction -Path $junction -Target $target | Out-Null
Run-Setup $localSetup (Join-Path $junction 'child') 1
$deadTarget=Join-Path $WorkspaceRoot 'dead-target';New-Item -ItemType Directory -Path $deadTarget | Out-Null
$dangling=Join-Path $WorkspaceRoot 'dangling';New-Item -ItemType Junction -Path $dangling -Target $deadTarget | Out-Null
if(!$deadTarget.StartsWith($WorkspaceRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Invalid fixture path'}
Remove-Item -LiteralPath $deadTarget -Force
Run-Setup $localSetup (Join-Path $dangling 'child') 1
Assert (!(Test-Path -LiteralPath $deadTarget)) 'dangling junction target is not created'
Run-Setup $localSetup $WorkspaceRoot 1
Run-Setup $localSetup (Join-Path $WorkspaceRoot '..\escape') 1

# Simulated old caller uses the production UpdateClient and runtime path resolver.
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$priorTemp=$env:TEMP;$priorTmp=$env:TMP
try{
    $env:TEMP=$WorkspaceRoot;$env:TMP=$WorkspaceRoot
    & $compiler /nologo /target:winexe ('/out:'+(Join-Path $target 'Qing.exe')) /r:System.Windows.Forms.dll (Join-Path $projectRoot 'src\UpdateClient.cs') (Join-Path $projectRoot 'src\RuntimeWorkspace.cs') (Join-Path $projectRoot '.build\Setup.BuildInfo.cs') (Join-Path $PSScriptRoot 'PublicUpdateClient.cs')
    if($LASTEXITCODE -ne 0){throw 'Update harness compilation failed'}
}finally{$env:TEMP=$priorTemp;$env:TMP=$priorTmp}
$client=Start-Owned (Join-Path $target 'Qing.exe') ('"'+$localSetup+'" "'+$target+'" "'+$data+'"')
try{
    Assert ($client.WaitForExit(15000) -and $client.ExitCode -eq 0) 'application-driven update validates package and handshakes'
    Wait-Log $target 'success'
    Assert ((Test-Path -LiteralPath (Join-Path $target 'ready.txt')) -and [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $target 'Qing.exe')).FileVersion -eq '1.1.2.0') 'cached updater replaces caller after readiness'
    $watch=[Diagnostics.Stopwatch]::StartNew();$restarted=$null
    while($watch.ElapsedMilliseconds -lt 10000){$restarted=Get-Process Qing -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq (Join-Path $target 'Qing.exe')};if($restarted){break};Start-Sleep -Milliseconds 100}
    Assert ($null -ne $restarted) 'updated application restarts'
}finally{$client.Dispose();Stop-Owned $target}
Assert ((Get-FileHash -LiteralPath (Join-Path $data 'qing.json')).Hash -eq $dataHash) 'update preserves custom data byte-for-byte'
Assert ([IO.File]::ReadAllText($marker) -eq $markerText) 'update preserves workspace binding'

# Failed replacement must leave the old executable and restart it.
$oldHash=(Get-FileHash -LiteralPath (Join-Path $target 'Qing.exe')).Hash
$source=Start-Owned (Join-Path $target 'Qing.exe') ('--hidden --data-dir "'+$data+'"')
if(!$source.WaitForInputIdle(10000)){throw 'Fixture startup failed'}
$locked=[IO.File]::Open((Join-Path $target 'Qing.Core.dll'),[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
$eventName='Local\Qing.Update.Ready.'+[Guid]::NewGuid().ToString('N');$ready=New-Object Threading.EventWaitHandle($false,[Threading.EventResetMode]::ManualReset,$eventName)
try{
    $updater=Start-Owned $cachedSetup ('--silent --install-dir "'+$target+'" --update-pid '+$source.Id+' --restart --data-dir "'+$data+'" --ready-event "'+$eventName+'"')
    Assert ($ready.WaitOne(10000)) 'rollback fixture signals readiness before source exit'
    Stop-Process -Id $source.Id;$source.WaitForExit()
    Assert ($updater.WaitForExit(15000) -and $updater.ExitCode -eq 1) 'occupied library fails update cleanly'
    Wait-Log $target 'failed'
    Assert ((Get-FileHash -LiteralPath (Join-Path $target 'Qing.exe')).Hash -eq $oldHash) 'failed replacement keeps prior executable'
}finally{$locked.Dispose();$ready.Dispose();$source.Dispose();if($updater){$updater.Dispose()};Stop-Owned $target}
Assert ((Get-FileHash -LiteralPath (Join-Path $data 'qing.json')).Hash -eq $dataHash) 'failed update preserves custom data'
Run-Setup $localSetup $target 1 ('--update-pid '+$PID)
Run-Setup (Join-Path $target 'Qing-Setup.exe') $target 0 '--uninstall'
Assert (!(Test-Path -LiteralPath (Join-Path $target 'Qing.exe')) -and (Test-Path -LiteralPath (Join-Path $data 'qing.json'))) 'uninstall retains data'
Run-Setup $localSetup $target
Assert ((Get-FileHash -LiteralPath (Join-Path $data 'qing.json')).Hash -eq $dataHash) 'reinstall preserves custom data'
Write-Output ('PUBLIC_RELEASE_PASS assertions='+$script:checks+' standalone='+$external)
