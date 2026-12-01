# 构建桌面版（Windows / macOS / Linux）
# 用法：pwsh scripts/build-desktop.ps1 [-Runtime win-x64] [-SelfContained]

param(
    [string]$Runtime = "win-x64",
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\desktop-$Runtime"

Write-Host "==> 构建桌面版 ($Runtime)" -ForegroundColor Cyan
dotnet publish (Join-Path $root "src\StockLab.Desktop\StockLab.Desktop.csproj") `
    -c Release `
    -r $Runtime `
    --self-contained:$SelfContained.IsPresent `
    -p:PublishSingleFile=false `
    -o $out

Write-Host "==> 产物目录：$out" -ForegroundColor Green
Write-Host "    运行：$(Join-Path $out 'StockLab.Desktop.exe')"
