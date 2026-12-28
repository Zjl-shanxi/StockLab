# 构建桌面版（Windows / macOS / Linux）
# 用法：pwsh scripts/build-desktop.ps1 [-Runtime win-x64] [-SelfContained]

param(
    [string]$Runtime = "win-x64",
    [switch]$SelfContained
)

# 优先用本机的 .NET 10 SDK（Program Files 里只装了 8/9/11）
$dotnet = if (Test-Path "D:\dotnet10\dotnet.exe") { "D:\dotnet10\dotnet.exe" } else { "dotnet" }
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\desktop-$Runtime"

Write-Host "==> 构建桌面版 ($Runtime)" -ForegroundColor Cyan
& $dotnet publish (Join-Path $root "src\StockLab.Desktop\StockLab.Desktop.csproj") `
    -c Release `
    -r $Runtime `
    --self-contained:$SelfContained.IsPresent `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=true `
    -o $out

Write-Host "==> 产物目录：$out" -ForegroundColor Green
Write-Host "    运行：$(Join-Path $out 'JaSeq 持仓统筹.exe')"
Write-Host "    提示：任务栏快捷方式应指向这个 Release 产物（不是 bin\Debug 的旧构建）"
