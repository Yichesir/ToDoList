param([string]$Version = '1.1.2')
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$buildRoot = Join-Path $projectRoot '.build'
$appRoot = Join-Path $buildRoot 'app'
$releaseRoot = Join-Path $projectRoot 'release'
$tempRoot = Join-Path $buildRoot 'tmp'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '需要 Windows 自带的 .NET Framework 4.8 编译器。此脚本不会安装系统环境。' }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version 必须为 x.y.z' }
foreach ($directory in @($buildRoot, $appRoot, $releaseRoot, $tempRoot)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$priorTemp = $env:TEMP
$priorTmp = $env:TMP
$env:TEMP = $tempRoot
$env:TMP = $tempRoot
function Invoke-Compiler([string[]]$CompilerArguments) {
    & $compiler /nologo /optimize+ /platform:anycpu /utf8output @CompilerArguments
    if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
}
try {
    $assemblyInfo = Join-Path $buildRoot 'AssemblyInfo.cs'
    $assemblyText = @"
[assembly: System.Reflection.AssemblyTitle("ToDoList")]
[assembly: System.Reflection.AssemblyProduct("ToDoList")]
[assembly: System.Reflection.AssemblyDescription("轻量本地待办与专注工具")]
[assembly: System.Reflection.AssemblyVersion("$Version.0")]
[assembly: System.Reflection.AssemblyFileVersion("$Version.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$Version")]
"@
    [IO.File]::WriteAllText($assemblyInfo, $assemblyText, (New-Object Text.UTF8Encoding $false))
    $configSource = Join-Path $buildRoot 'Setup.BuildInfo.cs'
    [IO.File]::WriteAllText($configSource, "internal static partial class BuildInfo { internal const string Version = `"$Version`"; }", (New-Object Text.UTF8Encoding $false))
    $corePath = Join-Path $appRoot 'Qing.Core.dll'
    $iconPath = Join-Path $projectRoot 'assets\logo.ico'
    $manifestPath = Join-Path $projectRoot 'src\app.manifest'
    if (!(Test-Path -LiteralPath $iconPath)) { throw '缺少 assets/logo.ico，请先准备品牌图标。' }
    Invoke-Compiler @('/target:library', "/out:$corePath", '/r:System.Web.Extensions.dll', (Join-Path $projectRoot 'src\Core.cs'), $assemblyInfo)
    $uiSources = @('Program.cs', 'MainForm.cs', 'Dialogs.cs', 'ModernUI.cs', 'Widgets.cs', 'Preferences.cs', 'UpdateClient.cs', 'RuntimeWorkspace.cs') | ForEach-Object { Join-Path $projectRoot "src\$_" }
    Invoke-Compiler (@('/target:winexe', "/out:$(Join-Path $appRoot 'Qing.exe')", "/win32icon:$iconPath", "/win32manifest:$manifestPath", "/resource:$(Join-Path $projectRoot 'assets\logo-small.png'),Qing.Logo", "/r:$corePath", '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Web.Extensions.dll', $assemblyInfo, $configSource) + $uiSources)
    Invoke-Compiler @('/target:exe', "/out:$(Join-Path $appRoot 'Qing.Mcp.exe')", "/r:$corePath", '/r:System.Web.Extensions.dll', (Join-Path $projectRoot 'src\Mcp.cs'), $assemblyInfo)
    Copy-Item -LiteralPath $iconPath -Destination (Join-Path $appRoot 'logo.ico') -Force
    $configText = '<?xml version="1.0" encoding="utf-8"?><configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup><runtime><gcServer enabled="false" /></runtime></configuration>'
    [IO.File]::WriteAllText((Join-Path $appRoot 'Qing.exe.config'), $configText, (New-Object Text.UTF8Encoding $false))
    [IO.File]::WriteAllText((Join-Path $appRoot 'Qing.Mcp.exe.config'), $configText, (New-Object Text.UTF8Encoding $false))
    foreach ($doc in @('USAGE.txt', 'LICENSE')) {
        $source = Join-Path $projectRoot $doc
        if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination $appRoot -Force }
    }
    $zipPath = Join-Path $buildRoot 'payload.zip'
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zipStream = [IO.File]::Open($zipPath, [IO.FileMode]::CreateNew)
    $archive = New-Object IO.Compression.ZipArchive($zipStream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($filename in @('Qing.exe', 'Qing.Core.dll', 'Qing.Mcp.exe', 'Qing.exe.config', 'Qing.Mcp.exe.config', 'logo.ico', 'USAGE.txt', 'LICENSE')) {
            $source = Join-Path $appRoot $filename
            if (Test-Path -LiteralPath $source) { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $source, $filename, [IO.Compression.CompressionLevel]::Optimal) | Out-Null }
        }
    } finally { $archive.Dispose(); $zipStream.Dispose() }
    $setupInfo = Join-Path $buildRoot 'Setup.AssemblyInfo.cs'
    $setupMetadata = $assemblyText.Replace('AssemblyTitle("ToDoList")', 'AssemblyTitle("ToDoList Installer")')
    [IO.File]::WriteAllText($setupInfo, $setupMetadata, (New-Object Text.UTF8Encoding $false))
    $setupPath = Join-Path $releaseRoot "ToDoList-$Version-Setup.exe"
    $setupArguments = @('/target:winexe', "/win32icon:$iconPath", "/win32manifest:$manifestPath", '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.IO.Compression.dll', "/resource:$zipPath,Qing.Payload", "/resource:$(Join-Path $projectRoot 'assets\logo-small.png'),Qing.Logo", (Join-Path $projectRoot 'src\Setup.cs'), (Join-Path $projectRoot 'src\ModernUI.cs'), (Join-Path $projectRoot 'src\RuntimeWorkspace.cs'), $configSource)
    Invoke-Compiler (@("/out:$setupPath") + $setupArguments + @($setupInfo))
    $hash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $releaseRoot 'SHA256SUMS.txt'), "$hash  $([IO.Path]::GetFileName($setupPath))`n", (New-Object Text.UTF8Encoding $false))
    Write-Output "构建成功：$setupPath"
    Write-Output "安装包大小：$([math]::Round((Get-Item -LiteralPath $setupPath).Length / 1KB, 1)) KiB"
    Write-Output "SHA256：$hash"
} finally { $env:TEMP = $priorTemp; $env:TMP = $priorTmp }
