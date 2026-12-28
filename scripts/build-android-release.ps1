# 生成「个人自用」正式签名的 Android APK（不上架商店）
#
# 说明：
#   - 签名密钥：keystore\stocklab.jks，密码在同目录 keystore-secrets.txt（均不入库）
#   - 包名与密钥不变时，新版本可直接覆盖安装升级
#   - 密钥丢失只能卸载重装，请务必备份 keystore 目录
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File scripts\build-android-release.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\build-android-release.ps1 -Version 1.0.1 -VersionCode 2

param(
    [string]$Version = "",
    [string]$VersionCode = ""
)

# 优先用本机的 .NET 10 SDK（Program Files 里只装了 8/9/11）
$dotnet = if (Test-Path "D:\dotnet10\dotnet.exe") { "D:\dotnet10\dotnet.exe" } else { "dotnet" }
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$ksDir = Join-Path $root "keystore"
$ksPath = Join-Path $ksDir "stocklab.jks"
$secretPath = Join-Path $ksDir "keystore-secrets.txt"

if (-not (Test-Path $ksPath) -or -not (Test-Path $secretPath)) {
    throw "缺少签名密钥：$ksPath 或 $secretPath"
}

$secret = @{}
Get-Content $secretPath | Where-Object { $_ -match '^\s*[^#].*=' } | ForEach-Object {
    $kv = $_ -split '=', 2
    $secret[$kv[0].Trim()] = $kv[1].Trim()
}

if (-not $env:JAVA_HOME -and (Test-Path "D:\Tools\jdk-17")) {
    $env:JAVA_HOME = "D:\Tools\jdk-17"
}

$publishDir = Join-Path $root "src\StockLab.Android\bin\Release\net10.0-android\publish"

# 清掉上次的发布目录：否则增量构建会跳过签名，产出的还是旧签名
if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

$pubArgs = @(
    "publish", (Join-Path $root "src\StockLab.Android\StockLab.Android.csproj"),
    "-c", "Release", "-f", "net10.0-android",
    "-p:AndroidKeyStore=true",
    "-p:AndroidSigningKeyStore=$ksPath",
    "-p:AndroidSigningKeyAlias=$($secret['alias'])",
    "-p:AndroidSigningKeyPass=$($secret['keypass'])",
    "-p:AndroidSigningStorePass=$($secret['storepass'])"
)

if ($Version) {
    $pubArgs += "-p:ApplicationDisplayVersion=$Version"
    # 让托管程序集（Core/UI）的 AssemblyVersion 也跟随发布版本；应用内版本检查仍以 Android package versionName 为准。
    $pubArgs += "-p:Version=$Version"
}
if ($VersionCode) { $pubArgs += "-p:ApplicationVersion=$VersionCode" }

Write-Host "==> 打包并签名（Release）" -ForegroundColor Cyan
& $dotnet @pubArgs

$apk = Get-ChildItem $publishDir -Filter "*-Signed.apk" -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1

if (-not $apk) {
    Write-Host "==> 没找到 APK，请检查上面的构建输出" -ForegroundColor Yellow
    exit 1
}

# 另存一份带中文名的包，方便直接发给朋友
$distDir = Join-Path $root "dist"
New-Item -ItemType Directory -Path $distDir -Force | Out-Null
$distApk = Join-Path $distDir "JaSeq 持仓统筹.apk"
Copy-Item $apk.FullName $distApk -Force

Write-Host "==> APK：" -NoNewline -ForegroundColor Green
Write-Host ("{0}  ({1:N1} MB)" -f $distApk, ((Get-Item $distApk).Length / 1MB))

$signer = Get-ChildItem "D:\Android\Sdk\build-tools" -Recurse -Filter "apksigner.bat" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($signer) {
    $cert = & $signer.FullName verify --print-certs $apk.FullName 2>&1 | Select-String "certificate DN"
    if ($cert) { Write-Host ("==> 签名：" + $cert.Line.Trim()) -ForegroundColor Green }
}
