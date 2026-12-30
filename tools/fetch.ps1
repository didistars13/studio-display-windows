<#
Fetches what the build needs into this folder: the C# compiler and the reference files it
compiles against. Three packages of Microsoft's from nuget.org, about 190 MB unpacked.
With them, source\build.ps1 needs neither Visual Studio nor a .NET SDK.

    powershell -ExecutionPolicy RemoteSigned -File tools\fetch.ps1
#>
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$packages = [ordered]@{
    'microsoft.net.compilers.toolset'                  = '4.8.0'              # csc.exe
    'microsoft.netframework.referenceassemblies.net48' = '1.0.3'              # .NET Framework 4.8
    'microsoft.windows.sdk.contracts'                  = '10.0.22621.2428'    # Windows Runtime (the light sensor)
}
foreach ($id in $packages.Keys) {
    $version = $packages[$id]
    $target = Join-Path $PSScriptRoot $id
    if (Test-Path (Join-Path $target "$id.nuspec")) { Write-Host "have     : $id"; continue }
    $zip = Join-Path ([IO.Path]::GetTempPath()) "$id.$version.zip"
    Write-Host "fetching : $id $version"
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$id/$version/$id.$version.nupkg" -OutFile $zip -UseBasicParsing
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Expand-Archive $zip $target -Force
    Remove-Item $zip -Force
}
Write-Host 'the build tools are in place'
