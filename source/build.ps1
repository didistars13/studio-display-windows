<#
.SYNOPSIS
  Builds Studio Display with the C# compiler kept in ..\tools. No .NET SDK, no admin rights.

.DESCRIPTION
  The result is a class library (StudioDisplay.Core.dll) that StudioDisplay.ps1 loads inside
  PowerShell, instead of a program file of its own: a home-made .exe is what virus guards take
  away, while PowerShell is a signed program of Windows itself.

.EXAMPLE
  .\build.ps1                    # build into ..\app
  .\build.ps1 -OutputDir C:\x    # build somewhere else, to try it beside the running app
#>
[CmdletBinding()]
param([string]$OutputDir)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$tools = Join-Path (Split-Path $root -Parent) 'tools'
$dist = if ($OutputDir) { $OutputDir } else { Join-Path (Split-Path $root -Parent) 'app' }

$compiler = Join-Path $tools 'microsoft.net.compilers.toolset\tasks\net472\csc.exe'
if (-not (Test-Path $compiler)) { throw "The C# compiler is not in tools\ yet. Fetch it once with:  powershell -ExecutionPolicy RemoteSigned -File tools\fetch.ps1" }

function Resolve-Reference([string]$name) {
    $dirs = @(
        (Join-Path $tools 'microsoft.netframework.referenceassemblies.net48\build\.NETFramework\v4.8'),
        (Join-Path $tools 'microsoft.netframework.referenceassemblies.net48\build\.NETFramework\v4.8\Facades'),
        'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
    )
    foreach ($dir in $dirs) {
        $path = Join-Path $dir $name
        if (Test-Path $path) { return $path }
    }
    # WPF and friends only exist in the GAC.
    $stem = [IO.Path]::GetFileNameWithoutExtension($name)
    $gac = Get-ChildItem "C:\Windows\Microsoft.Net\assembly\GAC_MSIL\$stem\v4.0_*\$name" -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($gac) { return $gac.FullName }
    throw "Reference assembly not found: $name"
}

$references = @(
    'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
    'System.Xml.dll', 'Microsoft.CSharp.dll',
    'PresentationCore.dll', 'PresentationFramework.dll', 'WindowsBase.dll', 'System.Xaml.dll',
    # UI Automation: the hand-drawn slider and switch supply their own peers.
    'UIAutomationTypes.dll', 'UIAutomationProvider.dll'
) | ForEach-Object { Resolve-Reference $_ }

# The light sensor is reached through Windows Runtime descriptions.
$winmd = @(Get-ChildItem (Join-Path $tools 'microsoft.windows.sdk.contracts\ref\netstandard2.0\*.winmd') | ForEach-Object FullName)
if (-not $winmd) { throw 'Windows Runtime descriptions not found in tools.' }
$references += $winmd
$references += 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll'
$references += Resolve-Reference 'System.Runtime.dll'
$references += Resolve-Reference 'System.Runtime.InteropServices.WindowsRuntime.dll'

$sources = @(Get-ChildItem (Join-Path $root 'src') -Recurse -Filter *.cs | ForEach-Object { $_.FullName })
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$output = Join-Path $dist 'StudioDisplay.Core.dll'

# Built aside first and only then put in place. Compiling straight onto the library the running
# app still holds once left the folder with no library at all, and the app could not start again.
$coreAside = Join-Path ([IO.Path]::GetTempPath()) ('StudioDisplay.Core.' + [guid]::NewGuid().ToString('N') + '.dll')
$argList = @('/target:library', "/out:$coreAside", '/platform:anycpu', '/langversion:7.3', '/optimize+',
             '/nologo', '/warn:3', '/define:TRACE;WINRT')
$argList += ($references | ForEach-Object { "/reference:$_" })
$argList += $sources

Write-Host "sources : $($sources.Count) files"
& $compiler @argList
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }

# The app may need a moment to let go of the old library after it was asked to quit.
$placed = $false
foreach ($try in 1..40) {
    try { Copy-Item $coreAside $output -Force -ErrorAction Stop; $placed = $true; break }
    catch { Start-Sleep -Milliseconds 250 }
}
Remove-Item $coreAside -Force -ErrorAction SilentlyContinue
if (-not $placed) { throw "The app still holds its library: quit Studio Display first (app\StudioDisplay.cmd quit). The old library is untouched." }
Write-Host "built   : $output"
Get-ChildItem $dist -Filter '*_StudioDisplay.Core.dll' | ForEach-Object { Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue }

# The camera door: a second, small library that Windows loads into whichever program picks our
# camera. Kept apart from the app so that those programs load as little as possible.
#
# Any program that has looked at the camera may still hold the old library open, so it is built
# aside first and only then put in place; a held old copy is moved out of the way, not fought.
$door = Join-Path $dist 'StudioDisplay.Camera.dll'
$aside = Join-Path ([IO.Path]::GetTempPath()) ('StudioDisplay.Camera.' + [guid]::NewGuid().ToString('N') + '.dll')
$doorSources = @(Get-ChildItem (Join-Path $root 'camera-door') -Filter *.cs | ForEach-Object { $_.FullName })
$doorArgs = @('/target:library', "/out:$aside", '/platform:anycpu', '/langversion:7.3', '/optimize+', '/unsafe',
              '/deterministic', '/nologo', '/warn:3', "/reference:$(Resolve-Reference 'System.dll')") + $doorSources
& $compiler @doorArgs
if ($LASTEXITCODE -ne 0) { throw "The camera door did not compile (exit code $LASTEXITCODE)." }

$same = (Test-Path $door) -and ((Get-FileHash $door).Hash -eq (Get-FileHash $aside).Hash)
if ($same) {
    Write-Host "camera  : unchanged"
} else {
    if (Test-Path $door) {
        try { Remove-Item $door -Force -ErrorAction Stop }
        catch { Rename-Item $door ('old-' + [guid]::NewGuid().ToString('N') + '-StudioDisplay.Camera.dll') }
    }
    Copy-Item $aside $door -Force
    Write-Host "built   : $door"
}
Remove-Item $aside -Force -ErrorAction SilentlyContinue
# Old copies that programs have let go of by now.
Get-ChildItem $dist -Filter '*StudioDisplay.Camera.dll' | Where-Object { $_.Name -ne 'StudioDisplay.Camera.dll' } |
    ForEach-Object { Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue }

foreach ($name in @('StudioDisplay.ps1', 'StudioDisplay.cmd')) {
    Copy-Item (Join-Path $root $name) $dist -Force
}

# The icon is drawn by the app itself, in a child process so this one never locks the new library.
$launcher = Join-Path $dist 'StudioDisplay.ps1'
$icon = Join-Path $dist 'StudioDisplay.ico'
& powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File $launcher icon $icon | Out-Null
# Where it cannot be drawn (a machine without a desktop), the copy kept beside this script will do.
if (-not (Test-Path $icon)) { Copy-Item (Join-Path $root 'StudioDisplay.ico') $icon -Force }
if (Test-Path $icon) { Write-Host "icon    : $icon" }
