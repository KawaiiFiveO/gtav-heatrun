"""Decodes a Rival Profile code from Rival Cars.

usage: decode_profile.py [--ini] <code or line from names.txt>...

--ini prints a file for scripts/RivalCars/profiles/ instead. Needs Python 3.
"""
import sys

CHARACTERS = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"
LENGTH = 16
VERSION = 1

# Same as Fields in RivalCars/ProfileCode.cs: name, bits, steps, low, high, finer near 0, meaning.
FIELDS = [
    ("Pace", 5, 32, 0.7, 1.1, False, "share of the car's top speed"),
    ("Cornering", 5, 32, 0.5, 1.43, False, "share of the car's cornering; 1 is a fast human lap"),
    ("Braking", 4, 16, 0.3, 1.2, False, "share of the car's braking"),
    ("Clearance", 4, 16, 0.1, 2.35, False, "space left beside vehicles, m"),
    ("Radar", 4, 16, 0, 1, False, "share of radar alerts it slows for"),
    ("Oncoming", 4, 16, 0, 1, False, "use of the oncoming side"),
    ("Drift", 4, 16, 0, 1, False, "slides in corners"),
    ("CarHits", 4, 16, 0, 20, True, "vehicles hit per 10 km"),
    ("WallHits", 4, 16, 0, 20, True, "walls hit per 10 km"),
    ("Lane", 4, 15, -1, 1, False, "side of the road, -1 left to 1 right"),
    ("Throttle", 4, 16, 0.2, 1, False, "share of acceleration out of curves"),
    ("TurnIn", 4, 15, -1, 1, False, "turns into curves, -1 late to 1 early"),
    ("Consistency", 4, 16, 0, 1, False, "evenness from curve to curve"),
    ("Pressure", 4, 15, -1, 1, False, "with a rival close behind, -1 slower to 1 harder"),
    ("FastCurves", 4, 15, 0.5, 1.5, False, "share of Cornering used in fast curves"),
    ("Balance", 4, 15, -0.42, 0.42, False, "LeftCurves minus RightCurves"),
    ("Wander", 3, 7, 0, 2, False, "strays from a perfect line; 1 is human"),
    ("RacingLine", 3, 8, 0, 1, False, "share of the road on the racing line"),
]


def times(a, b):
    """Product in GF(32), modulo x^5 + x^2 + 1."""
    product = 0
    while b:
        if b & 1:
            product ^= a
        a = (a << 1) ^ (37 if a & 16 else 0)
        b >>= 1
    return product


def decode(code):
    """Values by name; ValueError for anything that's not a valid code."""
    text = code.upper().replace("-", "").replace(" ", "").translate(str.maketrans("OIL", "011"))
    if len(text) != LENGTH or any(c not in CHARACTERS for c in text):
        raise ValueError(f"not a code: needs {LENGTH} digits and letters, without U")
    values = [CHARACTERS.index(c) for c in text]
    total, weight = 0, 1
    for value in reversed(values):
        total ^= times(value, weight)
        weight = times(weight, 2)
    if total:
        raise ValueError("there's a typo")
    bits = "".join(f"{v:05b}" for v in values[:-1])
    version, at = int(bits[:3], 2), 3
    if version != VERSION:
        raise ValueError(f"version {version} isn't supported")
    profile = {}
    for name, size, steps, low, high, finer, _ in FIELDS:
        part = min(1, int(bits[at:at + size], 2) / (steps - 1))
        profile[name] = low + (high - low) * (part * part if finer else part)
        at += size
    return profile


def show(profile):
    meanings = {f[0]: f[-1] for f in FIELDS}
    return "\n".join(f"  {name:<12} {value:>6.2f}  {meanings[name]}" for name, value in profile.items())


def ini(profile):
    values = dict(profile)
    balance = values.pop("Balance")
    values.update(LeftCurves=1 + balance / 2, RightCurves=1 - balance / 2, Detector=1, Random=0)
    return "\n".join(f"{name} = {round(value, 3):g}" for name, value in values.items())


def main(args):
    as_ini = "--ini" in args
    lines = [a for a in args if a != "--ini"]
    if not lines or "-h" in lines or "--help" in lines:
        print(__doc__.strip())
        return 0 if lines else 2
    failed = False
    for line in lines:
        name, _, code = line.rpartition("=")
        code = code.partition(",")[0]
        name = name.strip() or code.strip()
        try:
            profile = decode(code)
        except ValueError as e:
            print(f"{name}: {e}", file=sys.stderr)
            failed = True
            continue
        print(f"; {name}\n{ini(profile)}\n" if as_ini else f"{name}\n{show(profile)}\n")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
