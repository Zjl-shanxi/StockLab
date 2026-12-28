# 启动本机 Android 模拟器，并把当前 APK 直接安装后打开（手动测试用）
#
# 用法：
#   powershell -ExecutionPolicy ByPass -File scripts\run-android-emulator.ps1
#   powershell -ExecutionPolicy ByPass -File scripts\run-android-emulator.ps1 -Avd probe29 -ColdBoot
#   powershell -ExecutionPolicy ByPass -File scripts\run-android-emulator.ps1 -SkipInstall
#
# 说明：
#   - 默认启动带窗口的 probe34（Android 14），不是无头模式；可直接用鼠标 / 键盘手动操作。
#   - 安装使用 adb install -r，保留模拟器里的 App 数据和登录配置。
#   - 如果签名冲突（INSTALL_FAILED_UPDATE_INCOMPATIBLE），先 adb uninstall com.stocklab.deviation 再重跑。
param(
    [string]$Avd = "probe34",
    [string]$Apk = (Join-Path (Split-Path -Parent $PSScriptRoot) "dist\JaSeq 持仓统筹.apk"),
    [switch]$ColdBoot,
    [switch]$SkipInstall
)

$ErrorActionPreference = "Stop"
$androidRoot = "D:\Android\Sdk"
$emulator = Join-Path $androidRoot "emulator\emulator.exe"
$adb = Join-Path $androidRoot "platform-tools\adb.exe"

if (-not (Test-Path $emulator)) { throw "找不到模拟器：$emulator" }
if (-not (Test-Path $adb)) { throw "找不到 adb：$adb" }

function Wait-Booted {
    param([string]$Adb, [int]$Seconds = 240)
    & $Adb wait-for-device | Out-Null
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $boot = (& $Adb shell getprop sys.boot_completed 2>$null | Out-String).Trim()
        if ($boot -eq "1") { return $true }
        Start-Sleep -Seconds 2
    }
    return $false
}

$running = & $adb devices |
    Select-Object -Skip 1 |
    Where-Object { $_ -match '^emulator-\d+\s+device$' } |
    Select-Object -First 1

if (-not $running) {
    Write-Host "==> 启动模拟器 $Avd（会弹出安卓窗口，首次启动可能稍慢）" -ForegroundColor Cyan
    $emuArgs = @("-avd", $Avd, "-no-boot-anim", "-netdelay", "none", "-netspeed", "full")
    if ($ColdBoot) { $emuArgs += "-no-snapshot-load" }
    Start-Process -FilePath $emulator -ArgumentList $emuArgs | Out-Null
} else {
    Write-Host "==> 模拟器已在运行：$($running.Trim())" -ForegroundColor Cyan
}

Write-Host "==> 等待模拟器启动完成…"
if (-not (Wait-Booted -Adb $adb)) { throw "模拟器在 4 分钟内没有启动完成；可查看 emulator 窗口或重试 -ColdBoot" }
Write-Host "==> 模拟器已就绪" -ForegroundColor Green

if (-not $SkipInstall) {
    if (-not (Test-Path $Apk)) { throw "找不到 APK：$Apk（先运行 scripts\build-android-release.ps1）" }

    # adb install 对中文文件名不总是友好，先复制到 ASCII 路径再安装
    $installApk = Join-Path $env:TEMP "stocklab-emulator.apk"
    Copy-Item -LiteralPath $Apk -Destination $installApk -Force
    Write-Host "==> 安装 APK：$Apk"
    $installOutput = & $adb install -r $installApk 2>&1 | Out-String
    Write-Host ($installOutput.Trim())
    if ($installOutput -match "INSTALL_FAILED_UPDATE_INCOMPATIBLE") {
        throw "模拟器里旧包的签名不同：先执行 adb uninstall com.stocklab.deviation，再重新运行本脚本。"
    }
    if ($installOutput -notmatch "Success") { throw "APK 安装失败" }
}

$activity = (& $adb shell cmd package resolve-activity --brief com.stocklab.deviation | Select-Object -Last 1 | Out-String).Trim()
if ([string]::IsNullOrWhiteSpace($activity)) { throw "模拟器里还没有安装 com.stocklab.deviation（不要加 -SkipInstall 重跑）" }

Write-Host "==> 打开 JaSeq 持仓统筹"
& $adb shell am force-stop com.stocklab.deviation | Out-Null
& $adb shell am start -W -n $activity | Select-Object -Last 5

Write-Host ""
Write-Host "已就绪：直接在弹出的模拟器窗口里手动点按即可。" -ForegroundColor Green
Write-Host "后续改了代码：重新运行 scripts\build-android-release.ps1 打包，再照常运行本脚本即可（不用重启模拟器、不用加参数）："
Write-Host "  powershell -ExecutionPolicy ByPass -File scripts\run-android-emulator.ps1"
Write-Host "看日志：& '$adb' logcat -s JaSeq:I AndroidRuntime:E"
Write-Host "截图：  & '$adb' shell screencap -p /sdcard/s.png; & '$adb' pull /sdcard/s.png .\\s.png"
