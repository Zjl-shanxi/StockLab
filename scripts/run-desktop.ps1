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

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$bin = Join-Path $root 'src\StockLab.Desktop\bin\Debug\net8.0'
$exe = Join-Path $bin 'StockLab.Desktop.exe'

Write-Host '== 1/4 结束可能残留的旧实例 ==' -ForegroundColor Cyan
Get-Process -Name 'StockLab.Desktop' -ErrorAction SilentlyContinue | ForEach-Object {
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
    dotnet build StockLab.sln -v minimal --nologo
}
finally {
    Pop-Location
}

if (-not (Test-Path $exe)) {
    throw "编译产物不存在：$exe"
}

Get-ChildItem (Join-Path $bin '*.exe') | Unblock-File -ErrorAction SilentlyContinue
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

Start-Process -FilePath $exe -WorkingDirectory $bin -ArgumentList $arguments
Write-Host "  已启动。窗口标题应包含「BUILD $stamp」；若标题不符，说明启动的不是这个 exe。"
