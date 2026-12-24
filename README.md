# GTAV-HeatRun

Experimental fork of [Radar Detector and Rival Cars](https://github.com/KawaiiFiveO/gtav-radardetector) for Grand Theft Auto V.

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

Install the requirements, then download the latest [Nightly release](https://github.com/KawaiiFiveO/gtav-heatrun/releases) and follow the instructions in `readme-heatrun.txt`.

HeatRun replaces the standard versions of Rival Cars and Radar Detector; don't install those. They are already included, and function the same outside of the HeatRun mode.

### Build from source

Required: .NET SDK, .NET Framework 4.8 Developer Pack, ScriptHookVDotNet 3.7.0 nightly 206

To build, copy `GameDir.props.example` to `GameDir.props`, set `GameDir` to the folder with `ScriptHookVDotNet3.dll`, then run:

```
dotnet build RadarDetector -c Release
dotnet build RivalCars -c Release
```

To package the builds for both editions into `dist/`:

```
python release/package.py heatrun <version> dist
```

To build and deploy to the game's `scripts/` folder, run `deploy.ps1 -Rivals`.

## Mods

### Radar Detector

A mod that adds radar detectors and radar cops/speed traps to GTA V.

Features:

- Two-antenna detector with directional arrows and bogey counter
- Realistic radar model with cosine error, range reduction based on weather, and more
- Laser (LIDAR) units with backscatter
- Some police units have two antennas, or use instant-on or moving radar
- Arcade mode hides police from the minimap, showing them on the detector instead
- Over 100 hand-placed speed trap locations that police rotate between, in shifts

### Rival Cars (HeatRun)

Adds rival cars: NPC drivers that race through traffic in supercars/sports cars. Also adds the new HeatRun game mode, featuring high-speed chases.

Features:

- Rivals will spawn and challenge you to race them, No Hesi-style
- Rivals use both vanilla and add-on vehicles, and choose cars that are about as fast as yours
- Proficient racing AI, based on human input (it cheats a bit too)
- Radar Detector integration: radar cops will chase speeding rival cars, rivals will slow for radar
- Learns your style - share your Rival Profile with others and race them (inspired by Drivatar)
- HeatRun: Start a Run for non-stop driving action. Race rivals, wreck/outrun cops, and rack up points!

## Licenses

RadarDetector - 0BSD  
RivalCars - 0BSD
