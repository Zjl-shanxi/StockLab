# ********************************************
#  ScriptName：      run-desktop.ps1
#  CreateTime：      2026-12-01  12:20
#  CreateAuthor：    DeepSeek
#  UpdateTime：      2026-12-01  12:22
#  UpdateAuthor：    DeepSeek
# ********************************************

<#
.SYNOPSIS
    干净重建并启动桌面端，确保跑的是最新代码。

.DESCRIPTION
    排查「改了代码但界面没变」最有效的方式：先杀掉可能残留的旧实例，
    再清 obj（Avalonia 的 XAML 编译缓存就在这里面），重新编译、解除文件锁定，然后启动。

.PARAMETER Theme
    可选：dark / light，强制以指定主题启动。

.PARAMETER NoLaunch
    只编译不启动。
#>
[CmdletBinding()]
param(
    [ValidateSet('dark', 'light')]
    [string]$Theme,

    [switch]$NoLaunch
)

# 优先用本机的 .NET 10 SDK（Program Files 里只装了 8/9/11）
$dotnet = if (Test-Path "D:\dotnet10\dotnet.exe") { "D:\dotnet10\dotnet.exe" } else { "dotnet" }
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$bin = Join-Path $root 'src\StockLab.Desktop\bin\Debug\net10.0'
$exe = Join-Path $bin 'JaSeq 持仓统筹.exe'

Write-Host '== 1/4 结束可能残留的旧实例 ==' -ForegroundColor Cyan
Get-Process -Name 'JaSeq 持仓统筹' -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "  关闭 PID $($_.Id)"
    $_ | Stop-Process -Force
}
Start-Sleep -Milliseconds 500

Write-Host '== 2/4 清理 XAML 编译缓存（obj）==' -ForegroundColor Cyan
Get-ChildItem (Join-Path $root 'src') -Directory -Filter obj -Recurse -ErrorAction SilentlyContinue |
    ForEach-Object { Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host '  已清理 src\**\obj（不删 bin、不删 Settings）'

Write-Host '== 3/4 重新编译 ==' -ForegroundColor Cyan
Push-Location $root
try {
    & $dotnet build (Join-Path $root 'src\StockLab.Desktop\StockLab.Desktop.csproj') -v minimal --nologo
}
finally {
    Pop-Location
}

if (-not (Test-Path $exe)) {
    throw "编译产物不存在：$exe"
}

Get-ChildItem (Join-Path $bin '*.exe') | Unblock-File -ErrorAction SilentlyContinue

# 窗口标题里的 BUILD 时间戳取自 exe 的最后写入时间，用于肉眼核对跑的是不是最新产物
$stamp = (Get-Item $exe).LastWriteTime.ToString('MM-dd HH:mm')

Write-Host "== 4/4 启动（exe 时间 $stamp）==" -ForegroundColor Cyan

if ($NoLaunch) {
    Write-Host '  已跳过启动'
    return
}

$arguments = @()
if ($Theme) {
    $arguments += @('--theme', $Theme)
}

# 用 CreateProcess 启动（UseShellExecute=false）：不经过 Shell 的完整性级别 / 区域检查，
# 可绕过「目录被设为低完整性（Low Mandatory Level）」时弹出的「无法验证发布者」警告。
# 注意：那只针对本脚本启动；双击 exe 在目录层面就会被拦，根因需按 README 用
# icacls <目录> /setintegritylevel (OI)(CI)Medium 修正。此处仅作兜底。
$psi = [System.Diagnostics.ProcessStartInfo]::new($exe)
$psi.WorkingDirectory = $bin
$psi.UseShellExecute = $false
if ($arguments.Count -gt 0) {
    $psi.Arguments = ($arguments -join ' ')
}
[void][System.Diagnostics.Process]::Start($psi)
Write-Host "  已启动。窗口标题应包含「BUILD $stamp」；若标题不符，说明启动的不是这个 exe。"
