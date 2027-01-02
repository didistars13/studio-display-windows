# Studio Display for Windows

One small tray app that makes an Apple Studio Display feel at home on a Windows laptop:
brightness, a **Screen off** button, a camera that follows you like Center Stage, background blur,
the lid, the microphone, and a Stream Deck page with living icons.

Free, open, no account, nothing leaves your computer.

<p align="center"><img src="docs/panel.png" alt="The panel, dark and light" width="720"></p>

## What it does

| In the panel | What it does |
| --- | --- |
| **Brightness**: Manual / Schedule / Auto | By hand, by the clock (a day level and a night level with a slow glide between them), or by the screen's own light sensor. Windows itself cannot set this screen's brightness at all. |
| **Screen off** | The Apple screen has no button. This makes the screen black and as dim as it goes while the computer keeps working, for the night. Any key brings it back with the brightness it had; a nudged mouse does not. A Stream Deck goes dark with it and comes back with it. |
| **Stay awake with the lid closed** | While the Apple screen shows a picture, closing the laptop's lid does nothing. Without the screen the laptop sleeps as usual. Quitting the app gives the lid back to Windows. |
| **Camera follows me** | Call programs get a camera named **Studio Display (follows you)**. Its picture follows your face and zooms in when you step back, out when you come near: what Apple calls Center Stage, which the screen does not offer on Windows. The real camera is on only while a program shows that camera. |
| **Blur the room behind me** | In that same camera the room behind you goes soft, the way it does behind a real lens, and you stay sharp. |
| **Screen's microphone for calls** | Puts the screen's microphone back whenever Windows hands calls to a Bluetooth headset's small one. |

And for a Stream Deck: eight keys and five dials whose pictures are drawn live from what the app is doing.

<p align="center"><img src="docs/streamdeck.png" alt="The Stream Deck page" width="560"></p>

## Install

1. Download **StudioDisplaySetup.exe** from the [latest release](https://github.com/didistars13/studio-display-windows/releases/latest) and run it.
2. Windows will say *"Windows protected your PC"*: the installer is not signed, because a signing
   certificate costs money every year and this is a free project. Choose **More info**, then **Run anyway**.
   (Everything in the installer is built from this page's source by GitHub itself: see *Actions*.)
3. A little screen appears near the clock. Click it.

It installs for you alone, without administrator rights, into `%LOCALAPPDATA%\Programs\StudioDisplay`,
and starts with Windows. To remove it: Windows Settings, Apps, **Studio Display**, Uninstall.

Brightness, Screen off, the lid and the microphone work at once. The camera needs one more step.

### The camera that follows you, and the blur

They need Python and a few packages, about 350 MB, so they are a step of their own. Tick the box in
the installer, or later run:

```powershell
powershell -ExecutionPolicy RemoteSigned -File "$env:LOCALAPPDATA\Programs\StudioDisplay\camera\setup.ps1"
```

You need Python 3.10 to 3.13 for it (`winget install Python.Python.3.13`). Then pick the camera
**Studio Display (follows you)** in Teams, Zoom, Meet, Webex or wherever you call. *Show camera* in
the panel shows its picture without a call. The blur wants a graphics card (any that does DirectX 12).

### Stream Deck

```powershell
powershell -ExecutionPolicy RemoteSigned -File "$env:LOCALAPPDATA\Programs\StudioDisplay\streamdeck\install.ps1" -AddPage
```

puts the actions into the Stream Deck program's list under *Studio Display* and, on a Stream Deck +,
adds a finished page "Display". Leave `-AddPage` away to place the keys yourself. It needs Stream
Deck 7.1 or newer. With the app not running, a key says NO APP, and a press starts it.

| Dial | Turn | Push | Touch |
| --- | --- | --- | --- |
| Brightness | brighter / dimmer, by hand | Auto / by hand | Screen off |
| Zoom | wide / close | follow on / off | show the camera |
| Blur | soft / strong | blur on / off | blur on / off |
| Clock level | this time of day's brightness | by the clock on / off | by the clock |
| Deck light | the Stream Deck's own light | Screen off | |

The Stream Deck's own light can also be changed from the Display page without giving up a dial for it:
**push the Brightness dial in and turn it.** The app keeps that level (a deck cannot be asked what its
light is), which is how Screen off can take the deck dark and bring it back. The "Deck light" dial is
in the actions list to put on any page; it is not on the finished page, whose four dials are taken.

## Good to know

- **Tried on one desk.** An HP Omen laptop (RTX 5070 and Radeon 610M), Windows 11, the newer
  Studio Display (USB `05AC:1118`). The brightness part comes from [Gaffer](https://github.com/atn/Gaffer),
  which also knows the 2022 Studio Display. If something does not work on your machine, please
  open an issue and say what you see.
- **Screen off is not a real power-off.** The screen stays powered, black, at its dimmest
  (4 nits of backlight behind a black picture: dark in a dark room). On laptops with modern
  standby, really switching the screen off is the first step into standby, and the work you
  wanted to go on overnight stops. Here nothing about the computer's power changes.
- **The camera's wide view cannot be had on Windows.** The screen's camera lists zoom, pan and
  tilt, but refuses every value from Windows. So the app reads the camera's whole picture and cuts
  out the part to show; that picture is all the room there is to follow you in.
- **Other screens for the lid.** Apple's screens are known. To add another, name it in
  `settings.ini`: `lidAlsoAwakeWith = ACR100D:Predator` (the id is the seven letters after
  `DISPLAY\` in Device Manager, Details, Hardware Ids).
- **Nothing leaves your computer.** No account, no telemetry, no network use at all once it is
  installed. The camera's pictures go from the camera to the call program and nowhere else.

## Commands

`app\StudioDisplay.cmd` in the install folder answers from any shell:

```
info            what the app sees of the screen        get / set 60     brightness
dark / dark off the Screen off button                  lid, mic, clock  what each part is doing
preview         opens the "Show camera" window         quit             ends the app (the lid goes back to Windows)
```

Buttons and scripts can also talk to the running app through the named pipe `\\.\pipe\StudioDisplay`,
one line of JSON at a time; `source\src\App\ButtonLink.cs` says what it understands. The Stream Deck
part uses nothing else.

## How it is built, and why

- **No .exe of its own.** The app is a class library (`StudioDisplay.Core.dll`) loaded by Windows'
  own PowerShell, and the camera part runs in Python. Virus guards take unknown home-made .exe
  files away; signed hosts are left alone.
- **Brightness** is not DDC/CI on this screen but a USB HID feature report, which is why monitor
  tools find nothing. The light sensor is the screen's own, read through Windows.
- **The camera call programs see is our own**: a DirectShow camera written in C#
  (`source\camera-door`), entered into Windows' list for the signed-in user only, no administrator.
  It takes its pictures from a piece of shared memory. Only the app runs between calls; the camera
  part starts when a program shows the camera and ends when none does.
- **Following.** Faces are found with OpenCV's YuNet. Only faces that move are followed (a photo on
  the wall is a face too). The picture stays moved in a little while it follows, because a cut-out
  as large as the whole picture has nowhere to slide; the zoom grows evenly as the face gets smaller.
- **The blur** is done by hand to look like a lens and not like a filter: only the room is blurred,
  so no glowing rim round the person; a point of light becomes a flat disc, worked out in light's
  own measure, so lamps stay bright discs; a little of the camera's grain is put back on the room;
  and every picture is joined with the outline found in that very picture, so the edge does not
  trail behind a moving head. Telling person from room is the one thing not written here: a trained
  file, [Robust Video Matting](https://github.com/PeterL1n/RobustVideoMatting), does it, on the
  graphics card, in a helper process of its own.
- **Screen off** is black windows on top of every screen plus the lowest backlight, with the
  keyboard watched without any keyboard hook (the black window is simply the window in front; if
  another program takes the front, a key is noticed from Windows' "time of the last input").
- **A full computer must not stop the camera.** The camera part asks Windows to keep it in real
  memory and writes its log and status beside the pictures, not between them.

The longer story of each decision is in the comments at the top of the files.

## Build it yourself

```powershell
powershell -ExecutionPolicy RemoteSigned -File tools\fetch.ps1       # the C# compiler and reference files, once
powershell -ExecutionPolicy RemoteSigned -File source\build.ps1      # builds into app\
app\StudioDisplay.cmd                                               # starts it
```

No Visual Studio and no .NET SDK are needed: Windows' own .NET Framework 4.8 runs it. To put a
new build under a running app: `app\StudioDisplay.cmd quit`, wait until it is gone, build, start.
`source\build.ps1 -OutputDir <folder>` builds a second copy to try beside the running one (give it a
`settings.ini` with `startWithWindows = false`). `<folder>\StudioDisplay.cmd render panel.png` draws
the panel in all its states into a picture, without showing a window.

```
source\      the app in C#: src\ (began as Gaffer), camera-door\ (our camera as call programs see it)
camera\      the camera part in Python: follow.py (the cameraman), backdrop.py and matte_worker.py (the blur)
streamdeck\  the Stream Deck part: main.js, draw.js (the living icons), install.ps1
installer\   the recipe for StudioDisplaySetup.exe (Inno Setup)
tools\       fetch.ps1 fetches the compiler here
```

## Thanks, and licences

- The brightness half began as **[Gaffer](https://github.com/atn/Gaffer)** by Austin Simon (MIT): the
  HID brightness control, the light-sensor curve, the settings window and the tray plumbing are
  his work, changed and extended here.
- Faces: **YuNet** from the OpenCV model zoo (MIT, Shiqi Yu). Person and room: **Robust Video
  Matting** by Shanchuan Lin and others (GPL-3.0); its trained file is fetched from its authors'
  page by `camera\setup.ps1` and is not part of this project. **OpenCV**, **NumPy** and **ONNX
  Runtime** do the arithmetic.
- This project itself is under the [MIT licence](LICENSE): use it, change it, pass it on.
  [THIRD-PARTY.md](THIRD-PARTY.md) has the details.

Written by Denys Krytskyi together with Claude (Anthropic's AI model), at one desk, for that desk.
Not connected with Apple, Elgato, NVIDIA or Microsoft; their names are theirs.
