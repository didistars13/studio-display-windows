<#
Puts the Studio Display part onto a Stream Deck.

    powershell -ExecutionPolicy RemoteSigned -File streamdeck\install.ps1
        the actions only: they appear in the Stream Deck program's list under "Studio Display",
        to be dragged onto keys and dials

    powershell -ExecutionPolicy RemoteSigned -File streamdeck\install.ps1 -AddPage
        also adds a finished page "Display" to every profile of a Stream Deck with dials
        (Stream Deck +): eight keys and four dials

The Stream Deck program is closed for this and started again. It reads its plugins and its pages
only when it starts, and while it runs it writes its own copy of a profile over any change.
-NoRestart leaves it alone (then close it yourself first, and start it afterwards).
#>
param([switch]$AddPage, [switch]$NoRestart)

$ErrorActionPreference = 'Stop'
$id = 'local.studio.display'
$root = Join-Path $env:APPDATA 'Elgato\StreamDeck'
if (-not (Test-Path $root)) { throw "The Stream Deck program is not installed here (no folder $root)." }
$source = Join-Path $PSScriptRoot "$id.sdPlugin"
$target = Join-Path $root "Plugins\$id.sdPlugin"
$utf8 = New-Object System.Text.UTF8Encoding($false)

$running = Get-Process StreamDeck -ErrorAction SilentlyContinue | Select-Object -First 1
$exe = if ($running) { $running.Path } else { Join-Path $env:ProgramFiles 'Elgato\StreamDeck\StreamDeck.exe' }
if ($running -and -not $NoRestart) {
    Write-Host 'closing the Stream Deck program ...'
    Get-Process StreamDeck | Stop-Process -Force
    Start-Sleep -Seconds 2
}

# ---- the plugin ------------------------------------------------------------------------------
New-Item -ItemType Directory -Force $target | Out-Null
robocopy $source $target /MIR /NJH /NJS /NFL /NDL /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Could not copy the plugin to $target (robocopy said $LASTEXITCODE)." }
Write-Host "plugin : $target"

# ---- the page ----------------------------------------------------------------------------------
function New-Action([string]$name, [string]$title) {
    [ordered]@{
        ActionID = [guid]::NewGuid().ToString(); LinkedTitle = $true; Name = $title
        Plugin = [ordered]@{ Name = 'Studio Display'; UUID = $id; Version = '1.0.0.0' }
        Resources = $null; Settings = @{}; State = 0
        States = @([ordered]@{ ShowTitle = $false; Title = '' })
        UUID = "$id.$name"
    }
}

if ($AddPage) {
    $profiles = Get-ChildItem (Join-Path $root 'ProfilesV3') -Filter *.sdProfile -Directory -ErrorAction SilentlyContinue
    $added = 0
    foreach ($profile in $profiles) {
        $topPath = Join-Path $profile.FullName 'manifest.json'
        if (-not (Test-Path $topPath)) { continue }
        $topText = [IO.File]::ReadAllText($topPath)
        $pages = Get-ChildItem (Join-Path $profile.FullName 'Profiles') -Directory -ErrorAction SilentlyContinue
        $texts = @($pages | ForEach-Object { $m = Join-Path $_.FullName 'manifest.json'; if (Test-Path $m) { [IO.File]::ReadAllText($m) } })

        # Only a Stream Deck with dials gets the page; and only once.
        if (-not ($texts -match '"Type"\s*:\s*"Encoder"')) { continue }
        if ($texts -match [regex]::Escape("$id.")) { Write-Host "page   : already in '$($profile.Name)'"; continue }

        # The list of pages inside the profile's own file: our new one goes to its end.
        $list = [regex]'("Pages"\s*:\s*\{[^{}]*?"Pages"\s*:\s*\[)([^\]]*)\]'
        if (-not $list.IsMatch($topText)) { Write-Warning "Did not understand the pages of '$($profile.Name)': left alone."; continue }

        $pageId = [guid]::NewGuid().ToString()
        $pageDir = Join-Path $profile.FullName ('Profiles\' + $pageId.ToUpper())
        New-Item -ItemType Directory -Force (Join-Path $pageDir 'Images') | Out-Null

        $keys = [ordered]@{
            '0,0' = New-Action 'dark' 'Screen off'; '1,0' = New-Action 'auto' 'Auto'
            '2,0' = New-Action 'clock' 'Clock';     '3,0' = New-Action 'manual' 'Manual'
            '0,1' = New-Action 'follow' 'Follow';   '1,1' = New-Action 'blur' 'Blur'
            '2,1' = New-Action 'camera' 'Camera';   '3,1' = New-Action 'lid' 'Lid'
        }
        $dials = [ordered]@{
            '0,0' = New-Action 'level' 'Brightness'; '1,0' = New-Action 'zoom' 'Zoom'
            '2,0' = New-Action 'soft' 'Blur strength'; '3,0' = New-Action 'day' 'Clock level'
        }
        $strip = [ordered]@{ Type = 'Encoder'; Actions = $dials }
        # The picture behind the dials' strip, if another page of this profile has one: the same here.
        $behind = $pages | ForEach-Object { Get-ChildItem (Join-Path $_.FullName 'Images') -Filter 'strip-*.png' -ErrorAction SilentlyContinue } | Select-Object -First 1
        if ($behind) {
            Copy-Item $behind.FullName (Join-Path $pageDir 'Images') -Force
            $strip.Background = 'Images/' + $behind.Name
        }
        $page = [ordered]@{
            Controllers = @([ordered]@{ Type = 'Keypad'; Actions = $keys }, $strip)
            Name = 'Display'; Icon = ''
        }
        [IO.File]::WriteAllText((Join-Path $pageDir 'manifest.json'), ($page | ConvertTo-Json -Depth 12 -Compress), $utf8)

        if (-not (Test-Path "$topPath.before-display")) { Copy-Item $topPath "$topPath.before-display" }
        $new = $list.Replace($topText, { param($m) $m.Groups[1].Value + $m.Groups[2].Value.TrimEnd() + $(if ($m.Groups[2].Value.Trim()) { ',' }) + '"' + $pageId + '"]' }, 1)
        [IO.File]::WriteAllText($topPath, $new, $utf8)
        Write-Host "page   : 'Display' added to '$($profile.Name)' ($pageId)"
        $added++
    }
    if (-not $added) { Write-Host 'page   : none added (no Stream Deck with dials found, or the page is there already)' }
}

if (-not $NoRestart) {
    if (Test-Path $exe) { Start-Process $exe; Write-Host 'the Stream Deck program is starting again' }
    else { Write-Warning "Start the Stream Deck program yourself: $exe was not found." }
}
