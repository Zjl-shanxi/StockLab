# 构建 Android APK
# 前置：
#   1) dotnet workload install android
#   2) 安装 Android SDK（API 34+）与 JDK 17，并设置 ANDROID_HOME / JAVA_HOME
# 用法：pwsh scripts/build-android.ps1 [-Configuration Release]

param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

Write-Host "==> 构建 Android ($Configuration)" -ForegroundColor Cyan
dotnet build (Join-Path $root "src\StockLab.Android\StockLab.Android.csproj") -c $Configuration

Write-Host "==> 产物（APK）：" -ForegroundColor Green
Get-ChildItem (Join-Path $root "src\StockLab.Android\bin\$Configuration") -Recurse -Filter *.apk -ErrorAction SilentlyContinue |
    Select-Object -ExpandProperty FullName
