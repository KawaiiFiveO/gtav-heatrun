"""Tests for decode_profile.py; the codes are those in RivalCars.Tests/ProfileCodeTests.cs."""
import decode_profile as d

FAST, RECKLESS = "6Y6A-FGMG-QYZV-QERA", "7AV0-ZYS9-HYZY-QPRT"


def fails(code):
    try:
        d.decode(code)
    except ValueError:
        return True
    return False


assert sum(f[1] for f in d.FIELDS) == 72
p = {k: round(v, 3) for k, v in d.decode(RECKLESS).items()}
assert [p[k] for k in ("Pace", "Cornering", "Braking", "Clearance", "Radar", "Oncoming", "Drift", "Lane", "Pressure")] == [1.035, 1.16, 1.02, 0.25, 1, 1, 0.4, -0.857, 0.857], p
p = d.decode(FAST)
assert p["Lane"] == 0 and p["Wander"] == 1 and round(p["FastCurves"], 6) == 1
assert d.decode(FAST.lower().replace("-", " ").replace("0", "o")) == p

plain = RECKLESS.replace("-", "")
for i, right in enumerate(plain):
    assert all(fails(plain[:i] + c + plain[i + 1:]) for c in d.CHARACTERS if c != right)
    for j in range(i + 1, len(plain)):
        swapped = list(plain)
        swapped[i], swapped[j] = swapped[j], swapped[i]
        assert fails("".join(swapped)) == (plain[i] != plain[j])
assert all(fails(c) for c in ("", "fast", "0" * 16, plain + "0", "U" * 16))
assert "LeftCurves = 1\n" in d.ini(d.decode(FAST)) and d.main(["Keisuke = " + FAST]) == 0 and d.main(["Keisuke = " + FAST + ", sultanrs, #F2F2F2, livery 2"]) == 0 and d.main([plain[::-1]]) == 1
print("ok")
