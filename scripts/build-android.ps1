# 构建 Android APK（Avalonia）
#
# 前置（本机已就绪）：
#   - dotnet workload: android（34.0.145）
#   - Android SDK: D:\Android\Sdk（含 platforms\android-34、build-tools\34.0.0）
#   - JDK 17: D:\Tools\jdk-17
#   项目内已配好回退：默认 SDK 缺 API34 时自动用 D:\Android\Sdk
#
# 用法：
#   pwsh scripts/build-android.ps1                 # Release（默认，产出 -Signed.apk）
#   pwsh scripts/build-android.ps1 -Configuration Debug
#
# 发布到应用商店：需要用正式 keystore 重新签名（默认是 Android Debug 证书）。
#   生成 keystore：
#     keytool -genkeypair -v -keystore stocklab.jks -alias stocklab ^
#       -keyalg RSA -keysize 2048 -validity 10000 -storepass 你的密码 -keypass 你的密码
#   构建时指定：
#     dotnet publish src/StockLab.Android/StockLab.Android.csproj -c Release -f net10.0-android ^
#       -p:AndroidKeyStore=true -p:AndroidSigningKeyStore=stocklab.jks ^
#       -p:AndroidSigningKeyAlias=stocklab -p:AndroidSigningKeyPass=你的密码 ^
#       -p:AndroidSigningStorePass=你的密码

param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not $env:JAVA_HOME -and (Test-Path "D:\Tools\jdk-17")) {
    $env:JAVA_HOME = "D:\Tools\jdk-17"
}

Write-Host "==> 发布 Android ($Configuration)" -ForegroundColor Cyan
dotnet publish (Join-Path $root "src\StockLab.Android\StockLab.Android.csproj") `
    -c $Configuration -f net10.0-android

Write-Host "==> 产物（APK）：" -ForegroundColor Green
Get-ChildItem (Join-Path $root "src\StockLab.Android\bin\$Configuration\net10.0-android") -Recurse -Filter *.apk -ErrorAction SilentlyContinue |
    Sort-Object Length -Descending |
    Select-Object -First 4 |
    ForEach-Object { "{0}  {1:N1} MB" -f $_.FullName, ($_.Length / 1MB) }
