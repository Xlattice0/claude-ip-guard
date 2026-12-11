$ErrorActionPreference = "Stop"

$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $projectDir "src"
$outExe = Join-Path $projectDir "ClaudeIPGuard.exe"
$icoPath = Join-Path $srcDir "app_icon.ico"
$moeBgPath = Join-Path $srcDir "moe_bg.jpg"

$fwDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpfDir = Join-Path $fwDir "WPF"
$csc = Join-Path $fwDir "csc.exe"

if (-not (Test-Path $csc)) {
    throw "未找到 Windows 内置 C# 编译器: $csc"
}

$sources = Get-ChildItem -Path $srcDir -Filter "*.cs" | ForEach-Object { $_.FullName }

$refs = @(
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Runtime.Serialization.dll",
    "/r:System.Xml.dll",
    "/r:System.Xaml.dll",
    "/r:$(Join-Path $wpfDir 'WindowsBase.dll')",
    "/r:$(Join-Path $wpfDir 'PresentationCore.dll')",
    "/r:$(Join-Path $wpfDir 'PresentationFramework.dll')"
)

Write-Host "正在编译单文件原生程序: $outExe ..." -ForegroundColor Cyan

Get-Process -Name "ClaudeIPGuard" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 200

$iconArgs = @()
if (Test-Path $icoPath) {
    $iconArgs += "/win32icon:$icoPath"
    $iconArgs += "/res:$icoPath,ClaudeIPGuard.app_icon.ico"
}
if (Test-Path $moeBgPath) {
    $iconArgs += "/res:$moeBgPath,ClaudeIPGuard.moe_bg.jpg"
}

& $csc /nologo /target:winexe /optimize+ /platform:anycpu /utf8output "/out:$outExe" @iconArgs @refs @sources

if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

$fileInfo = Get-Item $outExe
Write-Host ("编译成功！文件大小: {0:N1} KB -> {1}" -f ($fileInfo.Length / 1KB), $fileInfo.FullName) -ForegroundColor Green
