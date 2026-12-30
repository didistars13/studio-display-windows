<#
.SYNOPSIS
  Starts Studio Display: lid, brightness, camera and microphone for the Apple screen.

.DESCRIPTION
  The app is a library loaded by PowerShell rather than a program file of its own, because
  PowerShell is a signed part of Windows and a home-made .exe is what virus guards take away.

  With no arguments the tray app starts. Any argument is a command; 'help' lists them.

.EXAMPLE
  .\StudioDisplay.ps1
  .\StudioDisplay.ps1 set 60
  .\StudioDisplay.ps1 info
#>
[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Arguments = @()
)

$ErrorActionPreference = 'Stop'

$assembly = Join-Path $PSScriptRoot 'StudioDisplay.Core.dll'
if (-not (Test-Path $assembly)) {
    Write-Error "StudioDisplay.Core.dll not found next to this script. Run build.ps1 first."
    exit 1
}

# WPF requires a single-threaded apartment. powershell.exe -File is already STA; relaunch if a
# host put us on an MTA thread.
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA' -and $Arguments.Count -eq 0) {
    $host32 = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    & $host32 -NoProfile -Sta -ExecutionPolicy RemoteSigned -File $PSCommandPath @Arguments
    exit $LASTEXITCODE
}

Add-Type -Path $assembly
exit [Gaffer.App.GafferApplication]::Run([string[]]$Arguments)
