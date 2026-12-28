"""Packages release zips from Release builds of Radar Detector, Rival Cars, or both with HeatRun.

usage: package.py radar|rivals|heatrun <version> <out_dir> [--strict]

Run from the repo root after building:

    dotnet build RadarDetector -c Release
    dotnet build RivalCars -c Release

radar writes RadarDetector-<version>.zip for Legacy and RadarDetector-Enhanced-<version>.zip, each with its edition's
install guide and texture dictionary. rivals writes RivalCars-<version>.zip, for both editions. heatrun writes
HeatRun-<version>.zip and HeatRun-Enhanced-<version>.zip, each with a folder for each mod and HeatRun's textures; the
folders have the versions in the project files, with -heat added. {version} in a guide is replaced with the version.

The texture dictionaries and the manual are left out with a warning when missing; --strict makes that an error.
"""
import argparse
import glob
import os
import xml.etree.ElementTree as ET
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# Zip name suffix, Radar Detector's install guide, and folder of the texture dictionaries of each edition.
EDITIONS = [
    ("", "release/readme.txt", ""),
    ("-Enhanced", "release/readme-enhanced.txt", "enhanced/"),
]
MANUAL = "manual/fuzzbuster-ii-manual.pdf"


class Package:
    """A zip's files, by their path in it."""

    def __init__(self, name, strict):
        self.name = name
        self.strict = strict
        self.files = {}
        self.guides = {}

    def add(self, dest, source):
        if not os.path.isfile(os.path.join(ROOT, source)):
            raise SystemExit(f"{source} not found")
        self.files[dest] = source

    def add_optional(self, dest, source):
        if self.strict or os.path.isfile(os.path.join(ROOT, source)):
            self.add(dest, source)
        else:
            print(f"warning: {source} not found; {self.name}.zip is without it")

    def add_guide(self, dest, source, version):
        with open(os.path.join(ROOT, source), encoding="utf-8") as f:
            self.guides[dest] = f.read().replace("{version}", version)

    def write(self, out_dir):
        os.makedirs(out_dir, exist_ok=True)
        zip_path = os.path.join(out_dir, self.name + ".zip")
        with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
            for dest, text in self.guides.items():
                # CRLF, for Notepad on older Windows.
                z.writestr(f"{self.name}/{dest}", text.replace("\n", "\r\n"))
            for dest, source in self.files.items():
                z.write(os.path.join(ROOT, source), f"{self.name}/{dest}")
        print(zip_path)


def add_sounds(package, folder, mod):
    """Returns how many there are."""
    sounds = sorted(glob.glob(os.path.join(ROOT, mod, "sounds/*.wav")))
    for path in sounds:
        package.add(f"{folder}scripts/{mod}/sounds/{os.path.basename(path)}", os.path.relpath(path, ROOT))
    return len(sounds)


def add_radar(package, folder, version, guide, textures):
    package.add_guide(folder + "readme.txt", guide, version)
    package.add(folder + "LICENSE.txt", "LICENSE.txt")
    package.add(folder + "scripts/RadarDetector.dll", "RadarDetector/bin/Release/RadarDetector.dll")
    package.add(folder + "scripts/RadarDetector.ini", "RadarDetector/RadarDetector.ini")
    package.add(folder + "scripts/RadarDetector/spots.txt", "RadarDetector/spots.txt")
    if not add_sounds(package, folder, "RadarDetector"):
        raise SystemExit("no sounds in RadarDetector/sounds/; run RadarDetector/sounds/build_sounds.py")
    package.add_optional(folder + "FuzzBuster II manual.pdf", MANUAL)
    package.add_optional(folder + "Textures/radardetector.ytd", f"RadarDetector/display/{textures}radardetector.ytd")


def add_rivals(package, folder, version):
    package.add_guide(folder + "readme.txt", "release/readme-rivals.txt", version)
    package.add(folder + "LICENSE.txt", "LICENSE.txt")
    package.add(folder + "scripts/RivalCars.dll", "RivalCars/bin/Release/RivalCars.dll")
    for name in ("RivalCars.ini", "HeatRun.ini"):
        package.add(folder + "scripts/" + name, "RivalCars/" + name)
    for source in ("names.txt", "roads.csv", "shortcuts.csv", "roadmap.csv", "Heat/stations.csv", "Heat/race_spots.csv", "Heat/streets.csv"):
        package.add(folder + "scripts/RivalCars/" + os.path.basename(source), "RivalCars/" + source)
    add_sounds(package, folder, "RivalCars")


def radar(version, out_dir, strict):
    for suffix, guide, textures in EDITIONS:
        package = Package(f"RadarDetector{suffix}-{version}", strict)
        add_radar(package, "", version, guide, textures)
        package.write(out_dir)


def rivals(version, out_dir, strict):
    package = Package(f"RivalCars-{version}", strict)
    add_rivals(package, "", version)
    package.write(out_dir)


def heatrun(version, out_dir, strict):
    radar_version, rivals_version = (project_version(mod) + "-heat" for mod in ("RadarDetector", "RivalCars"))
    for suffix, guide, textures in EDITIONS:
        package = Package(f"HeatRun{suffix}-{version}", strict)
        package.add_guide("readme-heatrun.txt", "release/readme-heatrun.txt", version)
        add_radar(package, f"RadarDetector{suffix}-{radar_version}/", radar_version, guide, textures)
        add_rivals(package, f"RivalCars-{rivals_version}/", rivals_version)
        for name in ("heatrun.ytd", "heatmap.ytd"):
            package.add_optional("Textures/" + name, f"RivalCars/hud/{textures}{name}")
        package.write(out_dir)


def project_version(mod):
    return ET.parse(os.path.join(ROOT, mod, mod + ".csproj")).findtext(".//Version")


def main():
    mods = {"radar": radar, "rivals": rivals, "heatrun": heatrun}
    parser = argparse.ArgumentParser()
    parser.add_argument("mod", choices=mods)
    parser.add_argument("version")
    parser.add_argument("out_dir")
    parser.add_argument("--strict", action="store_true")
    args = parser.parse_args()
    mods[args.mod](args.version, args.out_dir, args.strict)


if __name__ == "__main__":
    main()
