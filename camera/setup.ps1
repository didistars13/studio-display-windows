<#
Sets up the camera part: the camera that follows you, and the blurred room behind you.

It makes the camera part its own Python folder (camera\venv) with NumPy, OpenCV and ONNX Runtime,
fetches the trained file that tells a person from the room (15 MB), and writes the picture size
into a copy of it. About 350 MB in all. Nothing is installed outside this folder.

    powershell -ExecutionPolicy RemoteSigned -File camera\setup.ps1

Needs Python 3.10 to 3.13 (python.org, or:  winget install Python.Python.3.13).
The app notices by itself when this is done: no restart needed.
#>
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$here = $PSScriptRoot

function Find-Python {
    foreach ($try in @(@{ exe = 'py'; first = @('-3') }, @{ exe = 'python'; first = @() })) {
        if (-not (Get-Command $try.exe -ErrorAction SilentlyContinue)) { continue }
        $say = $try.first + @('-c', 'import sys; print(sys.version_info[0] * 100 + sys.version_info[1]); print(sys.executable)')
        try { $out = @(& $try.exe @say 2>$null) } catch { continue }
        if ($LASTEXITCODE -eq 0 -and $out.Count -ge 2 -and [int]$out[0] -ge 310) { return $out[1] }
    }
    return $null
}

$python = Find-Python
if (-not $python) {
    Write-Host 'Python 3.10 or newer was not found.'
    Write-Host 'Install it from python.org (or:  winget install Python.Python.3.13), then run this again.'
    exit 1
}
Write-Host "python   : $python"

$venv = Join-Path $here 'venv'
if (-not (Test-Path (Join-Path $venv 'Scripts\python.exe'))) {
    Write-Host 'making   : camera\venv'
    & $python -m venv $venv
    if ($LASTEXITCODE -ne 0) { throw 'Could not make the Python folder (venv).' }
}
$own = Join-Path $venv 'Scripts\python.exe'
Write-Host 'fetching : NumPy, OpenCV, ONNX Runtime (about 300 MB)'
& $own -m pip install --disable-pip-version-check --no-input -r (Join-Path $here 'requirements.txt')
if ($LASTEXITCODE -ne 0) { throw 'The Python packages could not be installed (see the lines above).' }

# The trained file for the blur: "Robust Video Matting" by Lin and others, GPL-3.0, from its authors' own page.
$model = Join-Path $here 'rvm_mobilenetv3_fp32.onnx'
if (-not (Test-Path $model)) {
    Write-Host 'fetching : the trained file for the blur (15 MB)'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest 'https://github.com/PeterL1n/RobustVideoMatting/releases/download/v1.0.0/rvm_mobilenetv3_fp32.onnx' -OutFile $model -UseBasicParsing
}
Write-Host 'making   : the copy of it with the picture size written in'
& $own (Join-Path $here 'make_static.py')
if ($LASTEXITCODE -ne 0) { Write-Warning 'That copy could not be made. The blur still works with the file as fetched, a little heavier.' }

Write-Host ''
Write-Host 'The camera part is ready. In a call, pick the camera named "Studio Display (follows you)".'
