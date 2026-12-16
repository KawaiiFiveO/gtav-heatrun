"""Checks clean_laps.py on made-up laps with known mistakes: python test_clean_laps.py"""
import csv
import math
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np

import road_edges

HEADER = "time,x,y,z,heading,vx,vy,vz,speed,slide,yaw_rate,throttle,brake,handbrake,hit_map,hit_vehicle,in_air,wheels_off,surface,flags,street"
DT = 0.05


def road(s):
    """A loop of about 9 km with bends, by angle."""
    a = s / 1400.0
    r = 1400.0 + 130.0 * math.sin(5 * a) + 40.0 * math.sin(11 * a)
    return r * math.cos(a), r * math.sin(a)


LOOP = 2 * math.pi * 1400.0


def point(s, side, reverse=False):
    x, y = road(s)
    x2, y2 = road(s + 1.0)
    n = math.hypot(x2 - x, y2 - y)
    wx, wy = (x2 - x) / n, (y2 - y) / n
    if reverse:
        wx, wy = -wx, -wy
    return x + wy * side, y - wx * side, wx, wy


def lap(path, car, side, speed, events, laps=1.2, reverse=False, start=0.0):
    """events: (s from start, kind)."""
    rows, t, s, v = [], 0.0, start * LOOP, speed
    pending = sorted(events)
    state, until, began = "", 0.0, 0.0
    while s < LOOP * laps:
        if pending and s >= pending[0][0]:
            state, began = pending.pop(0)[1], t
            until = t + {"crash": 2.0, "spin": 4.0, "off": 2.5, "drift": 2.5, "rewind": 1.5, "brush": 0.3, "brake": 1.5, "gear": 5.0}[state]
        offset, slide, hit, off, target, brake = side + 1.0 * math.sin(s / 170.0), 0.0, 0, 0, speed, 0.0
        part = (t - began) / max(0.01, until - began)
        if state == "crash":
            hit, target = 1, 0.0
            v = 1.0 if t - began > 0.1 else v * 0.4
            offset += 6.0 * min(1, part * 3)
        elif state == "spin":
            slide, target = 170.0 * min(1.0, part * 1.5), 0.0
            v = max(2.0, v - 13 * DT)
        elif state == "off":
            off, offset, target = 4, offset + 9.0 * math.sin(part * math.pi), speed * 0.6
        elif state == "drift":
            slide = 38.0 * math.sin(part * math.pi)
            target = speed * 0.9
        elif state == "rewind":
            hit, v = 1, 1.0
        elif state == "brush":
            hit = 1
        elif state == "brake":
            brake, v = 1.0, v - 25 * DT
        elif state == "gear":
            v -= 5 * DT
        if state and t >= until:
            if state == "rewind":
                back = next(r for r in reversed(rows) if r[0] < began - 1.0)
                rows.append(("REWIND", back[0]))
                s, v = back[-1], speed
            state = ""
        v += max(-8 * DT, min(6 * DT, target - v)) if state not in ("crash", "spin", "rewind", "brake", "gear") else 0
        x, y, wx, wy = point(-s if reverse else s, offset, reverse)
        throttle = 1.0 if int(s / 500) % 3 == 0 or state == "gear" else 0.6
        rows.append((t, x, y, 10.0, 0.0, wx * v, wy * v, 0.0, v, slide, 0.0, throttle, brake, 0, hit, 0, 0, off, "Tarmac", 64, "Loop", s))
        s += v * DT
        t += DT
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(f"# model=0x0 name={car} traffic=False\n{HEADER}\n")
        for r in rows:
            f.write(",".join(str(v) for v in (r if r[0] == "REWIND" else r[:-1])) + "\n")


def main():
    with tempfile.TemporaryDirectory() as folder:
        folder = Path(folder)
        lap(folder / "1.csv", "F40", 0.0, 60.0, [(1500, "crash"), (3500, "brake"), (5000, "drift")])
        lap(folder / "2.csv", "F50", 3.0, 63.0, [(3000, "spin"), (6000, "off")])
        lap(folder / "3.csv", "959", -3.0, 58.0, [(1600, "rewind"), (5000, "brake"), (7000, "brush"), (8000, "rewind"), (8010, "gear")])
        lap(folder / "4.csv", "XJ220", 5.0, 66.0, [(4000, "off"), (4700, "drift")], laps=0.95)
        lap(folder / "6.csv", "FD", -5.0, 55.0, [(3000, "drift")], laps=0.6)
        lap(folder / "7.csv", "FD", -4.0, 55.0, [], laps=1.02, start=0.58)
        lap(folder / "5.csv", "SV", -2.0, 60.0, [(2000, "crash")], reverse=True)
        out = folder / "clean"
        done = subprocess.run([sys.executable, str(Path(__file__).with_name("clean_laps.py")), str(folder), str(out)], capture_output=True, text=True)
        print(done.stdout + done.stderr)
        assert done.returncode == 0
        text = done.stdout

        def cuts(name):
            block = text.split(f"\n{name}: ")[-1] if name != "1" else text
            lines = block.splitlines()[1:]
            return [l.split(": ")[1].split(",")[0] for l in lines[:next(i for i, l in enumerate(lines) if "drifting" in l)]]

        assert cuts("1") == ["hit"], cuts("1")
        assert cuts("2") == ["spin", "off road"], cuts("2")
        assert cuts("3") == ["wrong gear"], cuts("3")
        assert cuts("4") == ["off road"], cuts("4")
        assert "3: 959" in text and "2 rewinds" in text
        assert "course 1: " in text and "a loop, 5 laps" in text, "a lap that stops short joins the loop, and two parts of one are joined"
        assert "course 2" in text, "the other direction is its own course"
        assert text.count("0.0% with no good lap") >= 1
        rows = list(csv.reader(open(out / "course1.csv", encoding="utf-8")))
        laps = [r for r in rows if r[0].startswith("# lap")]
        assert any("file=6+7" in r[0] for r in laps), laps
        head = next(i for i, r in enumerate(rows) if r[0] == "x")
        data = np.array([[float(v) for v in r] for r in rows[head + 1:]])
        names = rows[head]
        worst = 0.0
        for i in range(1, len(laps) + 1):
            side = data[:, names.index(f"side{i}")]
            assert np.abs(np.diff(side)).max() < 1.5, f"lap {i} jumps {np.abs(np.diff(side)).max():.1f} m"
            worst = max(worst, np.abs(side).max())
        assert worst < 12.0, worst
        slides = max(np.abs(data[:, names.index(f"slide{i}")]).max() for i in range(1, len(laps) + 1))
        assert 30 < slides < 45, f"drift kept, spin gone: {slides}"
    pulled_in()
    print("all checks passed")


def pulled_in():
    """A lap along a straight road with a short narrow spot, and one along its middle."""
    n = 200
    left, right = np.full(n, -8.0), np.full(n, 8.0)
    right[100:103] = 3.0
    for closed in (True, False):
        for side in (np.zeros(n), np.full(n, 2.0)):
            moved = road_edges.pull_in(side, left, right, closed)
            assert (moved <= right - road_edges.GAP + 1e-6).all(), moved.max()
            assert np.abs(np.diff(moved)).max() < 0.3, "eased in"
            assert (moved[:80] == side[:80]).all() and (moved[120:] == side[120:]).all(), "left alone elsewhere"
        assert np.abs(road_edges.pull_in(np.full(n, -7.5), left, right, closed) + 6.2).max() < 1e-6
        assert (road_edges.ease_over(-right, 6, closed) >= -right - 1e-9).all()


if __name__ == "__main__":
    main()
