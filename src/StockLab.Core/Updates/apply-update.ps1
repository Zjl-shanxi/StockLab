# StockLab portable update helper (Windows PowerShell 5.1 compatible, ASCII only).
# The running app starts this script hidden, then exits. The script waits for the
# app PID, swaps the portable folder, keeps user data, verifies the new process
# stays alive, and rolls back/restarts the old version if anything fails.

param(
    [Parameter(Mandatory = $true)][int]$WaitPid,
    [Parameter(Mandatory = $true)][string]$InstallDir,
    [Parameter(Mandatory = $true)][string]$StagingDir,
    [Parameter(Mandatory = $true)][string]$ExeName,
    [Parameter(Mandatory = $true)][string]$LogFile
)

$ErrorActionPreference = 'Stop'

function Write-UpdateLog {
    param([string]$Message)
    try {
        $line = '[{0}] {1}{2}' -f (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'), $Message, [Environment]::NewLine
        [IO.File]::AppendAllText($LogFile, $line, [Text.Encoding]::UTF8)
    }
    catch {
        # Logging must never break the update.
    }
}

$installFull = $null
$stagingFull = $null
$backup = $null
$movedOld = $false
$movedNew = $false

try {
    Write-UpdateLog "Updater started. WaitPid=$WaitPid InstallDir=$InstallDir StagingDir=$StagingDir"

    # Wait for the calling app to release its files and single-instance mutex.
    $deadline = (Get-Date).AddSeconds(60)
    while ($true) {
        $running = Get-Process -Id $WaitPid -ErrorAction SilentlyContinue
        if ($null -eq $running) { break }
        if ((Get-Date) -ge $deadline) { throw 'Timed out waiting for the app to exit.' }
        Start-Sleep -Milliseconds 200
    }
    Start-Sleep -Milliseconds 700
    Write-UpdateLog 'The app has exited. Starting the folder swap.'

    $rawInstall = [IO.Path]::GetFullPath($InstallDir)
    $rawStaging = [IO.Path]::GetFullPath($StagingDir)

    if ([string]::IsNullOrWhiteSpace($rawInstall) -or [string]::IsNullOrWhiteSpace($rawStaging)) {
        throw 'InstallDir / StagingDir is empty.'
    }

    $installRoot = [IO.Path]::GetPathRoot($rawInstall)
    $trimmedInstall = $rawInstall.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    if ($trimmedInstall -ieq $installRoot.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)) {
        throw 'Refusing to replace a drive root.'
    }

    $installFull = $trimmedInstall
    $stagingFull = $rawStaging.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)

    if ($installFull -ieq $stagingFull) { throw 'Staging and install directories must differ.' }
    if (-not [string]::Equals([IO.Path]::GetPathRoot($installFull), [IO.Path]::GetPathRoot($stagingFull), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Staging and install directories must be on the same volume.'
    }

    $installPrefix = $installFull + [IO.Path]::DirectorySeparatorChar
    $stagingPrefix = $stagingFull + [IO.Path]::DirectorySeparatorChar
    if ($stagingFull.StartsWith($installPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Staging directory must be outside the install directory.'
    }
    if ($installFull.StartsWith($stagingPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Install directory must be outside the staging directory.'
    }

    if (-not (Test-Path -LiteralPath $installFull -PathType Container)) {
        throw "Install directory does not exist: $installFull"
    }

    $newExe = Join-Path $stagingFull $ExeName
    if (-not (Test-Path -LiteralPath $newExe -PathType Leaf)) {
        throw "The new executable is missing from staging: $newExe"
    }

    $parentDir = [IO.Path]::GetDirectoryName($installFull)
    $leaf = [IO.Path]::GetFileName($installFull)
    if ([string]::IsNullOrWhiteSpace($parentDir) -or [string]::IsNullOrWhiteSpace($leaf)) {
        throw 'Could not determine the parent / leaf name of the install directory.'
    }

    $stamp = (Get-Date).ToString('yyyyMMddHHmmssfff')
    $backup = Join-Path $parentDir ($leaf + '.old-' + $stamp + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
    if (Test-Path -LiteralPath $backup) { throw "Backup path already exists: $backup" }

    # Renaming a directory can stay locked for a few hundred ms after process exit.
    $lastRenameError = 'unknown error'
    for ($attempt = 1; $attempt -le 30; $attempt++) {
        try {
            Move-Item -LiteralPath $installFull -Destination $backup -ErrorAction Stop
            $movedOld = $true
            break
        }
        catch {
            $lastRenameError = $_.Exception.Message
            if ($attempt -lt 30) { Start-Sleep -Milliseconds 500 }
        }
    }
    if (-not $movedOld) { throw "Could not rename the install directory: $lastRenameError" }
    Write-UpdateLog "Old version moved to backup: $backup"

    $newProcess = $null
    $restored = $false
    try {
        Move-Item -LiteralPath $stagingFull -Destination $installFull -ErrorAction Stop
        $movedNew = $true
        Write-UpdateLog "New version moved into place: $installFull"

        # Keep everything that is not part of the new release (Settings, Logs and
        # any custom files the user put in the portable folder).
        $oldItems = @(Get-ChildItem -LiteralPath $backup -Force)
        foreach ($item in $oldItems) {
            $destination = Join-Path $installFull $item.Name
            if (-not (Test-Path -LiteralPath $destination)) {
                Copy-Item -LiteralPath $item.FullName -Destination $destination -Recurse -Force -ErrorAction Stop
                Write-UpdateLog ('Preserved user data: ' + $item.Name)
            }
        }

        $installedExe = Join-Path $installFull $ExeName
        $newProcess = Start-Process -FilePath $installedExe -WorkingDirectory $installFull -PassThru
        Write-UpdateLog ('New version started. PID=' + $newProcess.Id)

        # Catch immediate startup failures (missing runtime, bad build, crash).
        Start-Sleep -Seconds 8
        if ($newProcess.HasExited) {
            throw ('New version exited during its startup check. ExitCode=' + $newProcess.ExitCode)
        }

        Write-UpdateLog 'New version is running. Update completed successfully.'
        try {
            Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction Stop
            Write-UpdateLog 'Previous-version backup removed.'
        }
        catch {
            Write-UpdateLog ('Could not remove the backup. It remains at ' + $backup + ': ' + $_.Exception.Message)
        }

        exit 0
    }
    catch {
        $failure = $_.Exception.Message
        Write-UpdateLog ('ERROR during swap: ' + $failure)

        # If the new executable was started, it must be gone before rollback.
        if ($null -ne $newProcess) {
            try {
                $newProcess.Refresh()
                if (-not $newProcess.HasExited) {
                    Stop-Process -Id $newProcess.Id -Force -ErrorAction SilentlyContinue
                    Start-Sleep -Milliseconds 800
                }
            }
            catch {
                Write-UpdateLog ('Could not stop the failed new process: ' + $_.Exception.Message)
            }
        }

        try {
            # Put the failed new version back into staging, then restore the old folder.
            if ($movedNew -and (Test-Path -LiteralPath $installFull)) {
                for ($attempt = 1; $attempt -le 20; $attempt++) {
                    try {
                        Move-Item -LiteralPath $installFull -Destination $stagingFull -ErrorAction Stop
                        break
                    }
                    catch {
                        if ($attempt -eq 20) { throw }
                        Start-Sleep -Milliseconds 300
                    }
                }
                Write-UpdateLog 'Moved the failed new version back to staging.'
            }

            if ($movedOld -and (Test-Path -LiteralPath $backup)) {
                for ($attempt = 1; $attempt -le 20; $attempt++) {
                    try {
                        Move-Item -LiteralPath $backup -Destination $installFull -ErrorAction Stop
                        $restored = $true
                        break
                    }
                    catch {
                        if ($attempt -eq 20) { throw }
                        Start-Sleep -Milliseconds 300
                    }
                }
                if ($restored) { Write-UpdateLog 'Previous version restored successfully.' }
            }
        }
        catch {
            Write-UpdateLog ('ROLLBACK FAILED: ' + $_.Exception.Message)
        }

        if ($restored) {
            try {
                Start-Process -FilePath (Join-Path $installFull $ExeName) -WorkingDirectory $installFull | Out-Null
                Write-UpdateLog 'Restarted the previous version.'
            }
            catch {
                Write-UpdateLog ('Could not restart the previous version: ' + $_.Exception.Message)
            }
        }

        exit 1
    }
}
catch {
    Write-UpdateLog ('ERROR: ' + $_.Exception.Message)
    exit 1
}
