"""Pack the police voice files that HeatRun uses, by the kinds in CopVoices.cs, into a ZIP file.

usage: pack_voices.py [--addon] <voices_dir> <out.zip>

--addon packs those that name cars, by the kinds in CarVoices.cs and by car_lines.csv, with both lists of cars.

voices_dir has WAV files named by kind and number, such as "bBACKUP_REQUEST_Track #7.wav".
"""
import re
import sys
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
HEAT = HERE.parents[1] / "RivalCars" / "Heat"
LISTS = [HERE / "car_names.csv", HERE / "car_lines.csv"]


def kinds(addon=False):
    def used(name):
        return set(re.findall(r'"([bv][A-Z][A-Z_0-9]+)"', (HEAT / name).read_text(encoding="utf-8")))
    return sorted(used("CarVoices.cs") - used("CopVoices.cs") if addon else used("CopVoices.cs"))


def main():
    args = sys.argv[1:]
    addon = args[:1] == ["--addon"]
    if len(args) != 2 + addon:
        sys.exit(__doc__)
    voices, out = map(Path, args[-2:])
    named = {line.split(",")[0] for line in LISTS[1].read_text(encoding="utf-8").splitlines()}
    count = 0
    with zipfile.ZipFile(out, "w") as pack:
        for f in LISTS if addon else []:
            pack.write(f, f.name)
        for kind in kinds(addon):
            # Of kinds with names, only those whose car is known.
            files = sorted(f for f in voices.glob(kind + "_Track *.wav") if kind[0] == "b" or f.stem in named)
            if not files:
                print("no files:", kind)
            for f in files:
                pack.write(f, f.name)
            count += len(files)
    print(f"{count} files of {len(kinds(addon))} kinds, {out.stat().st_size / 1e6:.0f} MB")


if __name__ == "__main__":
    main()
