"""Writes the human lines for rivals: each lap's place, speed, and slide along the road, the computed racing line, and the
road's edges.

usage: export_roads.py <laps folder> <edges folder> <roads file>
"""
import sys
from pathlib import Path

import numpy as np

import clean_laps as laps
import road_edges

MARGIN = 1.8          # m from the road's edges that the racing line keeps
EASE = 6              # places over which the edges are smoothed for it, inward only
STRIDE = 4            # places per point solved


def racing_line(course, left, right):
    """The path with the least bending between the edges, over the whole course, as RacingLine.cs works it out ahead of a car."""
    low, high = road_edges.ease_over(left, EASE, course.closed) + MARGIN, -road_edges.ease_over(-right, EASE, course.closed) - MARGIN
    middle = (low + high) / 2
    low, high = np.where(high < low, middle, low), np.where(high < low, middle, high)
    at = np.arange(0, course.n - STRIDE + 1, STRIDE)
    road, across = course.p[at, :2], np.stack([course.way[at, 1], -course.way[at, 0]], axis=1)
    side = middle[at].copy()
    path, n = road + across * side[:, None], len(at)
    for _ in range(400):
        for j in range(n) if course.closed else range(2, n - 2):
            target = ((path[j - 1] + path[(j + 1) % n]) * 4 - path[j - 2] - path[(j + 2) % n]) / 6
            side[j] = min(high[at[j]], max(low[at[j]], side[j] + 1.3 * ((target - path[j]) @ across[j])))
            path[j] = road[j] + across[j] * side[j]
    return np.interp(np.arange(course.n), at, side, period=course.n if course.closed else None)


def main():
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    courses = laps.build(Path(sys.argv[1]))
    with open(sys.argv[3], "w", encoding="utf-8", newline="\n") as f:
        for course in courses:
            left, right, two_way, low, high = road_edges.edges(course, sys.argv[2])
            line = racing_line(course, low, high)
            names = [lap["run"].car for lap in course.laps] + ["computed"]
            grips = [course.grip[lap["run"].car] for lap in course.laps] + [0.0]
            f.write(f"course,{int(course.closed)},{laps.STEP:g},{course.n},{len(names)}\n")
            f.write("lines," + ",".join(names) + "\n")
            f.write("grip," + ",".join(f"{g:.2f}" for g in grips) + "\n")
            for j in range(course.n):
                row = [f"{v:.2f}" for v in course.p[j]] + [f"{v:.4f}" for v in course.way[j]]
                row += [f"{left[j]:.1f}", f"{right[j]:.1f}", str(int(two_way[j]))]
                for lap in course.laps:
                    # A speed of 0 is no limit: at full throttle, the lap doesn't show one.
                    flat = lap["flat"][j] or not lap["good"][j]
                    row += [f"{lap['side'][j]:.2f}", "0" if flat else f"{lap['speed'][j]:.1f}", f"{lap['slide'][j]:.0f}"]
                row += [f"{line[j]:.2f}", "0", "0"]
                f.write(",".join(row) + "\n")
            inside = np.mean([((lap["side"] > left) & (lap["side"] < right)).mean() for lap in course.laps])
            print(f"course of {course.n * laps.STEP / 1000:.1f} km: {len(course.laps)} laps and the computed line; laps inside the edges {inside * 100:.0f}% of the way; "
                  f"computed line {np.abs(line - np.mean([lap['side'] for lap in course.laps], axis=0)).mean():.1f} m from the laps' middle on average")


if __name__ == "__main__":
    main()
