<#
  Cat Bridge: Liquid Glass for Windhawk mods.
  Runs elevated (Windhawk keeps its settings under HKLM). Cat Center starts it and reads the JSON it writes.

    -Action apply        set each installed mod's settings from the plan, remember the old values first
    -Action undo         put back what was there before the first apply
    -Action restorepoint make a System Restore point

  It only touches the mods named in the plan, only the settings named there, and only mods you've already
  installed in Windhawk. It never installs, compiles or deletes anything.
#>
param(
    [Parameter(Mandatory = $true)][ValidateSet('apply', 'undo', 'restorepoint')][string]$Action,
    [string]$Plan = '',
    [Parameter(Mandatory = $true)][string]$Out
)

$ErrorActionPreference = 'Stop'
$result = [ordered]@{ ok = $false; applied = @(); skipped = @(); restarted = $false; message = '' }

function Finish {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Out -Encoding UTF8
    exit 0
}

function Unix { [int]([DateTimeOffset]::UtcNow.ToUnixTimeSeconds() -band 0x7fffffff) }

try {
    $dir = Join-Path $env:ProgramData 'CatBridge'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $backupFile = Join-Path $dir 'windhawk-glass-backup.json'

    if ($Action -eq 'restorepoint') {
        try { Enable-ComputerRestore -Drive "$($env:SystemDrive)\" } catch { }
        # Windows makes at most one restore point a day unless this is 0; lift it just for this call
        $sr = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
        if (-not (Test-Path -LiteralPath $sr)) { New-Item -Path $sr -Force | Out-Null }
        $old = (Get-ItemProperty -Path $sr -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency
        try {
            New-ItemProperty -Path $sr -Name SystemRestorePointCreationFrequency -Value 0 -PropertyType DWord -Force | Out-Null
            try { Checkpoint-Computer -Description 'Before Liquid Glass (Cat Bridge)' -RestorePointType 'MODIFY_SETTINGS' }
            catch { throw "Windows couldn't make a restore point. System Protection may be off: Start, type 'Create a restore point', and turn it on for drive C. ($($_.Exception.Message))" }
            $result.ok = $true
            $result.message = 'Restore point created.'
        }
        finally {
            if ($null -eq $old) { Remove-ItemProperty -Path $sr -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue }
            else { New-ItemProperty -Path $sr -Name SystemRestorePointCreationFrequency -Value $old -PropertyType DWord -Force | Out-Null }
        }
        Finish
    }

    # where this Windhawk keeps its settings (windhawk.ini next to windhawk.exe)
    $whDir = Join-Path $env:ProgramFiles 'Windhawk'
    $root = 'HKEY_LOCAL_MACHINE\SOFTWARE\Windhawk'
    $ini = Join-Path $whDir 'windhawk.ini'
    if (Test-Path -LiteralPath $ini) {
        foreach ($line in Get-Content -LiteralPath $ini) {
            if ($line -match '^\s*Portable\s*=\s*1\s*$') { throw 'This Windhawk is the portable version. Install the normal version from windhawk.net, or choose the themes in Windhawk yourself.' }
            if ($line -match '^\s*RegistryKey\s*=\s*(.+?)\s*$') { $root = $Matches[1] }
        }
    }
    $engine = "Registry::$root\Engine"
    if (-not (Test-Path -LiteralPath "$engine\Mods")) { throw 'Windhawk has no mods installed yet.' }

    # the original values, saved the first time only, so undo always goes back to before Liquid Glass
    $backup = [ordered]@{ entries = @(); includeAdded = $false }
    if (Test-Path -LiteralPath $backupFile) {
        $saved = Get-Content -LiteralPath $backupFile -Raw | ConvertFrom-Json
        $backup.entries = @($saved.entries)
        $backup.includeAdded = [bool]$saved.includeAdded
    }
    $restart = $false

    if ($Action -eq 'apply') {
        $p = Get-Content -LiteralPath $Plan -Raw | ConvertFrom-Json
        foreach ($m in $p.mods) {
            $modKey = "$engine\Mods\$($m.id)"
            $lib = $null
            if (Test-Path -LiteralPath $modKey) { $lib = (Get-ItemProperty -LiteralPath $modKey -Name LibraryFileName -ErrorAction SilentlyContinue).LibraryFileName }
            if ([string]::IsNullOrEmpty($lib)) { $result.skipped += $m.id; continue }

            $settingsKey = "$modKey\Settings"
            if (-not (Test-Path -LiteralPath $settingsKey)) { New-Item -Path $settingsKey -Force | Out-Null }
            foreach ($kv in $m.settings.PSObject.Properties) {
                $known = @($backup.entries | Where-Object { $_.id -eq $m.id -and $_.key -eq $kv.Name }).Count -gt 0
                if (-not $known) {
                    $cur = Get-ItemProperty -LiteralPath $settingsKey -Name $kv.Name -ErrorAction SilentlyContinue
                    $had = $null -ne $cur
                    $backup.entries += [ordered]@{ id = $m.id; key = $kv.Name; had = $had; value = $(if ($had) { $cur.($kv.Name) } else { $null }) }
                }
                if ($kv.Value -is [int] -or $kv.Value -is [long]) {
                    New-ItemProperty -LiteralPath $settingsKey -Name $kv.Name -Value ([int]$kv.Value) -PropertyType DWord -Force | Out-Null
                }
                else {
                    New-ItemProperty -LiteralPath $settingsKey -Name $kv.Name -Value ([string]$kv.Value) -PropertyType String -Force | Out-Null
                }
            }
            # tells the running mod to reload its settings
            New-ItemProperty -LiteralPath $modKey -Name SettingsChangeTime -Value (Unix) -PropertyType DWord -Force | Out-Null
            $result.applied += $m.id

            # mods that live inside the window manager (rounder corners) need it on Windhawk's process list
            if ($m.needsDwm) {
                $sk = "$engine\Settings"
                if (-not (Test-Path -LiteralPath $sk)) { New-Item -Path $sk -Force | Out-Null }
                $inc = (Get-ItemProperty -LiteralPath $sk -Name Include -ErrorAction SilentlyContinue).Include
                $list = @(); if (-not [string]::IsNullOrEmpty($inc)) { $list = @($inc -split '\|' | Where-Object { $_ -ne '' }) }
                if (-not ($list | Where-Object { $_ -ieq 'dwm.exe' })) {
                    $list += 'dwm.exe'
                    New-ItemProperty -LiteralPath $sk -Name Include -Value ($list -join '|') -PropertyType String -Force | Out-Null
                    $backup.includeAdded = $true
                    $restart = $true
                }
            }
        }
        $backup | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $backupFile -Encoding UTF8
    }
    else {
        # undo
        foreach ($e in $backup.entries) {
            $modKey = "$engine\Mods\$($e.id)"
            if (-not (Test-Path -LiteralPath $modKey)) { continue }
            $settingsKey = "$modKey\Settings"
            if (-not (Test-Path -LiteralPath $settingsKey)) { New-Item -Path $settingsKey -Force | Out-Null }
            if ($e.had) {
                if ($e.value -is [int] -or $e.value -is [long]) { New-ItemProperty -LiteralPath $settingsKey -Name $e.key -Value ([int]$e.value) -PropertyType DWord -Force | Out-Null }
                else { New-ItemProperty -LiteralPath $settingsKey -Name $e.key -Value ([string]$e.value) -PropertyType String -Force | Out-Null }
            }
            else { Remove-ItemProperty -LiteralPath $settingsKey -Name $e.key -ErrorAction SilentlyContinue }
            New-ItemProperty -LiteralPath $modKey -Name SettingsChangeTime -Value (Unix) -PropertyType DWord -Force | Out-Null
            if ($result.applied -notcontains $e.id) { $result.applied += $e.id }
        }
        if ($backup.includeAdded) {
            $sk = "$engine\Settings"
            $inc = (Get-ItemProperty -LiteralPath $sk -Name Include -ErrorAction SilentlyContinue).Include
            if (-not [string]::IsNullOrEmpty($inc)) {
                $list = @($inc -split '\|' | Where-Object { $_ -ne '' -and $_ -ine 'dwm.exe' })
                New-ItemProperty -LiteralPath $sk -Name Include -Value ($list -join '|') -PropertyType String -Force | Out-Null
                $restart = $true
            }
        }
        Remove-Item -LiteralPath $backupFile -ErrorAction SilentlyContinue
    }

    # a changed process list only takes effect after Windhawk restarts
    if ($restart) {
        $exe = Join-Path $whDir 'windhawk.exe'
        if (Test-Path -LiteralPath $exe) {
            Start-Process -FilePath $exe -ArgumentList '-restart', '-timeout', '15000' -WindowStyle Hidden
            $result.restarted = $true
        }
    }
    $result.ok = $true
}
catch {
    $result.ok = $false
    $result.message = $_.Exception.Message
}
Finish
