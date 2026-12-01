# 构建 Web(WASM) 版
# 前置：dotnet workload install wasm-tools（首次需要联网）
# 用法：pwsh scripts/build-web.ps1

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\web"

Write-Host "==> 发布浏览器版到 $out" -ForegroundColor Cyan
dotnet publish (Join-Path $root "src\StockLab.Browser\StockLab.Browser.csproj") `
    -c Release `
    -o $out

Write-Host "==> 本地预览（任选其一）：" -ForegroundColor Green
Write-Host "    python -m http.server 8099 --directory `"$out`""
Write-Host "    npx serve `"$out`""
Write-Host "    然后浏览器打开 http://127.0.0.1:8099/"
