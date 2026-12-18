"""Packages release zips from Release builds of Radar Detector or Rival Cars.

usage: package.py radar|rivals <version> <out_dir> [--strict]

Run from the repo root after building:

    dotnet build RadarDetector -c Release
    dotnet build RivalCars -c Release

radar writes RadarDetector-<version>.zip for Legacy and RadarDetector-Enhanced-<version>.zip, each with its edition's
install guide and texture dictionary. rivals writes RivalCars-<version>.zip, for both editions. {version} in a guide is
replaced with the version.

The texture dictionaries and the manual are left out with a warning when missing; --strict makes that an error.
"""
import argparse
import glob
import os
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# Zip name, install guide, and texture dictionary of each edition.
RADAR_EDITIONS = [
    ("RadarDetector", "release/readme.txt", "RadarDetector/display/radardetector.ytd"),
    ("RadarDetector-Enhanced", "release/readme-enhanced.txt", "RadarDetector/display/enhanced/radardetector.ytd"),
]
MANUAL = "manual/fuzzbuster-ii-manual.pdf"


def radar(version, out_dir, strict):
    shared = {
        "scripts/RadarDetector.dll": "RadarDetector/bin/Release/RadarDetector.dll",
        "scripts/RadarDetector.ini": "RadarDetector/RadarDetector.ini",
        "scripts/RadarDetector/spots.txt": "RadarDetector/spots.txt",
        "LICENSE.txt": "LICENSE.txt",
    }
    sounds = sorted(glob.glob(os.path.join(ROOT, "RadarDetector/sounds/*.wav")))
    if not sounds:
        raise SystemExit("no sounds in RadarDetector/sounds/; run RadarDetector/sounds/build_sounds.py")
    for path in sounds:
        shared["scripts/RadarDetector/sounds/" + os.path.basename(path)] = os.path.relpath(path, ROOT)
    optional = {"FuzzBuster II manual.pdf": MANUAL}
    for edition, guide, textures in RADAR_EDITIONS:
        write(edition, version, guide, shared, dict(optional, **{"Textures/radardetector.ytd": textures}), out_dir, strict)


def rivals(version, out_dir, strict):
    files = {
        "scripts/RivalCars.dll": "RivalCars/bin/Release/RivalCars.dll",
        "scripts/RivalCars.ini": "RivalCars/RivalCars.ini",
        "scripts/RivalCars/names.txt": "RivalCars/names.txt",
        "LICENSE.txt": "LICENSE.txt",
    }
    for name in ("roads.csv", "shortcuts.csv", "roadmap.csv"):
        files["scripts/RivalCars/" + name] = "RivalCars/" + name
    write("RivalCars", version, "release/readme-rivals.txt", files, {}, out_dir, strict)


def write(edition, version, guide, files, optional, out_dir, strict):
    name = f"{edition}-{version}"
    files = dict(files)
    for dest, source in optional.items():
        if os.path.isfile(os.path.join(ROOT, source)):
            files[dest] = source
        elif strict:
            raise SystemExit(f"{source} not found")
        else:
            print(f"warning: {source} not found; {name}.zip is without it")
    for source in files.values():
        if not os.path.isfile(os.path.join(ROOT, source)):
            raise SystemExit(f"{source} not found")
    with open(os.path.join(ROOT, guide), encoding="utf-8") as f:
        readme = f.read().replace("{version}", version)

    os.makedirs(out_dir, exist_ok=True)
    zip_path = os.path.join(out_dir, name + ".zip")
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        # CRLF, for Notepad on older Windows.
        z.writestr(f"{name}/readme.txt", readme.replace("\n", "\r\n"))
        for dest, source in files.items():
            z.write(os.path.join(ROOT, source), f"{name}/{dest}")
    print(zip_path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mod", choices=["radar", "rivals"])
    parser.add_argument("version")
    parser.add_argument("out_dir")
    parser.add_argument("--strict", action="store_true")
    args = parser.parse_args()
    (radar if args.mod == "radar" else rivals)(args.version, args.out_dir, args.strict)


if __name__ == "__main__":
    main()
