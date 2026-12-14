# GTAV-RadarDetector

Radar detector mod for Grand Theft Auto V.

### Requirements (Legacy)

- GTA V Legacy, build 3725 or later
- ScriptHookV, with ASI loader
- ScriptHookVDotNet 3.7.0 nightly 206 or later; 3.6.0 won't work
- OpenIV with `OpenIV.asi`

### Requirements (Enhanced)

- GTA V Enhanced, build 1.0.1158.13 or later
- ScriptHookV, with ASI loader
- ScriptHookVDotNet Enhanced 1.1.0.6 or later
- OpenRPF, and an RPF editor for Enhanced such as OpenIV Fix or CodeWalker v30_dev48

## Installation

### From prebuilt package

Install the requirements, then download the latest Release and follow the instructions in `readme.txt`.

### Build from source

Required: .NET SDK, .NET Framework 4.8 Developer Pack, ScriptHookVDotNet 3.7.0 nightly 206

To build, copy `GameDir.props.example` to `GameDir.props`, set `GameDir` to the folder with `ScriptHookVDotNet3.dll`, then run:

```
dotnet build RadarDetector -c Release
```

To build and deploy to the game's `scripts/` folder, run `deploy.ps1`.

## Mods

### Radar Detector

## Licenses

RadarDetector - 0BSD  
