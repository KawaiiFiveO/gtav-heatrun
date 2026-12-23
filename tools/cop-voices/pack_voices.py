"""Pack the police voice files that HeatRun uses, by the kinds in CopVoices.cs, into a ZIP file.

usage: pack_voices.py <voices_dir> <out.zip>

voices_dir has WAV files named by kind and number, such as "bBACKUP_REQUEST_Track #7.wav".
"""
import re
import sys
import zipfile
from pathlib import Path

SOURCE = Path(__file__).resolve().parents[2] / "RivalCars" / "Heat" / "CopVoices.cs"


def kinds():
    return sorted(set(re.findall(r'"(b[A-Z][A-Z_0-9]+)"', SOURCE.read_text(encoding="utf-8"))))


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    voices, out = Path(sys.argv[1]), Path(sys.argv[2])
    count = 0
    with zipfile.ZipFile(out, "w") as pack:
        for kind in kinds():
            files = sorted(voices.glob(kind + "_Track *.wav"))
            if not files:
                print("no files:", kind)
            for f in files:
                pack.write(f, f.name)
            count += len(files)
    print(f"{count} files of {len(kinds())} kinds, {out.stat().st_size / 1e6:.0f} MB")


if __name__ == "__main__":
    main()
