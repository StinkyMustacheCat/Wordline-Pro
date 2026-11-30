# Third-party components

This repository contains source code only. It does not contain FFmpeg or
FFprobe executables, Python runtimes or packages, model weights, compiled
NuGet packages, .NET runtime files, or sample recordings. The MIT license in
`LICENSE` applies to Wordline's own source and original icons only; it does
not replace the terms for third-party components.

The following inventory is based on project references and build notes in
this source snapshot. It is not a complete bill of materials: there is no
NuGet lock file, Python dependency lock file, or copy of the external runtime
files here. Exact transitive dependencies and the terms of any locally
obtained binary must be checked before redistributing a compiled application.

| Component | Version/evidence in this repository | License/status |
| --- | --- | --- |
| Avalonia Desktop and Avalonia Themes Fluent | 11.2.5, pinned in `Wordline.Avalonia.csproj` | Avalonia is identified as MIT-licensed. NuGet transitive packages are not locked or exhaustively inventoried here. |
| Python | 3.11.14, recorded in `COMPILACION.md` as a reference environment | Python Software Foundation License; no Python runtime is included. |
| faster-whisper | 1.2.1, recorded in `COMPILACION.md` as a reference environment | MIT; package is not included. |
| CTranslate2 | 4.8.2, recorded in `COMPILACION.md` as a reference environment | MIT; package is not included. |
| PyAV | 18.1.0, recorded in `COMPILACION.md` as a reference environment | BSD 3-Clause; package is not included. |
| NumPy | 2.4.6, recorded in `COMPILACION.md` as a reference environment | Licensing can vary among included components; no package or component-level notices are included here. |
| ONNX Runtime | 1.30.0, recorded in `COMPILACION.md` as a reference environment | MIT; package is not included. |
| Whisper Small model | Model is a separately supplied runtime input; no model file or verifiable hash is in this repository | The local copy was reported as MIT-licensed, but its exact artifact and license are not verifiable from this source snapshot. |
| FFmpeg and FFprobe | `COMPILACION.md` refers to Gyan FFmpeg `9.0.1-essentials_build` as a local build input | No executable, hash, corresponding source, or build configuration is included. The exact license and any source-offer requirements cannot be verified here. Do not redistribute an externally obtained build based only on this note. |
| .NET 8 runtime | Target/build environment for Avalonia; `Build.ps1` publishes framework-dependent output | Not bundled by this repository's build script. Terms for a runtime separately installed or redistributed by a user are outside this source-only package. |

Version numbers for the Python environment above are documentation of a
reference installation, not dependency locks or proof that a particular
binary was used. Users who obtain these components separately remain
responsible for retaining their license texts and complying with the terms
applicable to the exact artifacts they use or distribute.
