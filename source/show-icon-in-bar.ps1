# Puts Studio Display's tray icon into the taskbar itself, where the old Studio Lid icon sat,
# instead of under the little arrow. Windows keeps this choice per program; the app is hosted by
# PowerShell, so its entry is the one whose program is powershell.exe.
#
# To undo: Settings > Personalisation > Taskbar > Other system tray icons, switch it off there.
$ErrorActionPreference = 'Stop'
$found = 0
foreach ($key in Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings') {
    $entry = Get-ItemProperty $key.PSPath
    if ($entry.ExecutablePath -and $entry.ExecutablePath -like '*\WindowsPowerShell\v1.0\powershell.exe') {
        Set-ItemProperty -Path $key.PSPath -Name IsPromoted -Value 1 -Type DWord
        $found++
        "shown in the bar: $($entry.ExecutablePath)"
    }
}
if ($found -eq 0) { 'No tray entry for the app yet. Start Studio Display once, then run this again.' }
