# What comes from others

| What | Where it is | From | Licence |
| --- | --- | --- | --- |
| Gaffer: the brightness control, the light-sensor curve, the settings window, the tray plumbing | `source/src` (changed and extended; the classes keep the namespace `Gaffer`) | Austin Simon, https://github.com/atn/Gaffer | MIT, see `source/LICENSE` |
| YuNet, the face finder | `camera/face_detection_yunet_2023mar.onnx`, in this project as it was fetched | Shiqi Yu and others, OpenCV model zoo, https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet | MIT |
| Robust Video Matting, the trained file that tells a person from the room | **not in this project**: `camera/setup.ps1` fetches `rvm_mobilenetv3_fp32.onnx` from its authors' release page onto your computer; `camera/make_static.py` writes one picture size into a copy of it | Shanchuan Lin and others, https://github.com/PeterL1n/RobustVideoMatting | GPL-3.0 |
| NumPy, OpenCV (`opencv-python-headless`), ONNX Runtime (`onnxruntime-directml`) | **not in this project**: installed by `camera/setup.ps1` into `camera/venv` | their projects, through Python's package index | BSD-3-Clause, Apache-2.0, MIT |
| The C# compiler and reference files | **not in this project**: `tools/fetch.ps1` fetches them for a build | Microsoft, nuget.org | MIT (compiler), Microsoft's terms (reference files) |
| Inno Setup | used by GitHub to build the installer; the installer carries its small setup program | Jordan Russell and Martijn Laan, https://jrsoftware.org | Inno Setup licence |

Nothing of OBS, NVIDIA Broadcast or any other program is used or needed.

The Robust Video Matting file is under the GPL. This project neither contains it nor is built from
it: the camera part hands it pictures and reads its answers, in a helper process of its own. If you
pass on a copy of this project **together with** that file, the GPL's terms apply to the file.
