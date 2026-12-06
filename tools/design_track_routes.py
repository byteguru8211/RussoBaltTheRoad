"""Design distinct closed routes for RussoBalt The Road and write them into TrackData assets.

Each route is a smooth closed curve described by radial harmonics, an ellipse scale and a
gentle elevation profile. The script validates the same limits TrackRoute.Validate enforces
(minimum corner radius, non-adjacent clearance, maximum grade) before touching the assets.

Usage:
    python tools/design_track_routes.py --report        # print metrics only
    python tools/design_track_routes.py --write         # rewrite waypoints in the .asset files
"""

from __future__ import annotations

import argparse
import math
import re
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
TRACKS = ROOT / "unity-project" / "Assets" / "Resources" / "Tracks"

# name: (R, sx, sz, cx, cz, harmonics [(amp, k, phase)], elevation harmonics [(amp, k, phase)], waypoints)
ROUTES = {
    "winter_departure": dict(
        radius=196.0, sx=1.18, sz=0.92, cx=0.0, cz=0.0,
        harmonics=[(0.10, 2, 0.4), (0.075, 3, 2.1), (0.045, 5, 0.8)],
        elevation=[(2.2, 1, -0.6), (0.9, 2, 1.4)],
        count=120,
    ),
    "alps_pass": dict(
        radius=176.0, sx=1.22, sz=0.90, cx=0.0, cz=0.0,
        harmonics=[(0.155, 3, 1.1), (0.055, 5, -0.7)],
        elevation=[(9.0, 1, 0.2), (4.5, 3, 1.9)],
        count=132,
    ),
    "monaco_finish": dict(
        radius=140.0, sx=1.04, sz=0.86, cx=0.0, cz=18.0,
        harmonics=[(0.135, 4, 0.9), (0.05, 6, 2.6)],
        elevation=[(3.2, 2, 0.6), (1.4, 3, -1.2)],
        count=124,
    ),
    "moscow_highway": dict(
        radius=208.0, sx=1.58, sz=0.86, cx=0.0, cz=0.0,
        harmonics=[(0.075, 2, 1.5), (0.05, 3, -0.4), (0.03, 5, 1.9)],
        elevation=[(1.6, 1, 2.0), (0.7, 2, 0.3)],
        count=132,
    ),
    "finland_coast": dict(
        radius=188.0, sx=1.26, sz=0.78, cx=0.0, cz=126.0,
        harmonics=[(0.12, 3, -0.5), (0.055, 4, 1.7), (0.04, 6, 0.6)],
        elevation=[(2.6, 1, 1.2), (1.2, 2, -2.1)],
        count=128,
    ),
    "tver_forest": dict(
        radius=164.0, sx=1.10, sz=0.90, cx=0.0, cz=0.0,
        harmonics=[(0.115, 5, 0.35), (0.06, 3, -1.8), (0.045, 2, 1.1)],
        elevation=[(3.4, 2, -1.0), (1.7, 4, 0.8)],
        count=140,
    ),
    "riga_speedway": dict(
        radius=188.0, sx=1.38, sz=0.92, cx=0.0, cz=0.0,
        harmonics=[(0.11, 3, -1.2), (0.05, 5, 2.2), (0.035, 2, 0.4)],
        elevation=[(1.2, 1, 0.9), (0.5, 2, 2.7)],
        count=128,
    ),
    "crimean_coast": dict(
        radius=194.0, sx=1.32, sz=0.80, cx=0.0, cz=136.0,
        harmonics=[(0.11, 2, 2.3), (0.075, 5, -0.2), (0.04, 3, 1.6)],
        elevation=[(6.5, 1, -2.4), (3.0, 3, 0.5)],
        count=136,
    ),
}


def route_points(spec: dict) -> np.ndarray:
    count = spec["count"]
    theta = np.linspace(0.0, 2.0 * math.pi, count, endpoint=False)
    modulation = np.ones_like(theta)
    for amp, k, phase in spec["harmonics"]:
        modulation += amp * np.sin(k * theta + phase)
    radius = spec["radius"] * modulation
    x = radius * np.cos(theta) * spec["sx"] + spec["cx"]
    z = radius * np.sin(theta) * spec["sz"] + spec["cz"]
    y = np.zeros_like(theta)
    for amp, k, phase in spec["elevation"]:
        y += amp * np.sin(k * theta + phase)
    return np.stack([x, y, z], axis=1)


def catmull_rom(points: np.ndarray, steps: int = 12) -> np.ndarray:
    count = len(points)
    samples = []
    for i in range(count):
        p0 = points[(i - 1) % count]
        p1 = points[i]
        p2 = points[(i + 1) % count]
        p3 = points[(i + 2) % count]
        for s in range(steps):
            t = s / steps
            samples.append(
                0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                       + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3)
            )
    return np.array(samples)


def metrics(points: np.ndarray, road_width: float) -> dict:
    samples = catmull_rom(points, 12)
    count = len(samples)
    closed = np.vstack([samples, samples[0]])
    seg = np.diff(closed, axis=0)
    seg_len = np.linalg.norm(seg, axis=1)
    length = float(seg_len.sum())
    # Planar curvature radius at every sample.
    radii = []
    for i in range(count):
        a = closed[i]
        b = closed[(i + 1) % count]
        c = closed[(i + 2) % count]
        ab = np.array([b[0] - a[0], b[2] - a[2]])
        bc = np.array([c[0] - b[0], c[2] - b[2]])
        cross = abs(ab[0] * bc[1] - ab[1] * bc[0])
        if cross < 1e-9:
            continue
        la = np.linalg.norm(ab)
        lb = np.linalg.norm(bc)
        lc = np.linalg.norm(bc + ab * -1 if False else np.array([c[0] - a[0], c[2] - a[2]]))
        radii.append(la * lb * lc / (2.0 * cross))
    min_radius = float(min(radii)) if radii else 0.0
    # Minimum clearance between non-adjacent samples.
    xy = samples[:, [0, 2]]
    arc = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(closed, axis=0), axis=1))[:-1]])
    step = max(1, count // 260)
    idx = np.arange(0, count, step)
    min_sep = float("inf")
    for i in idx:
        d = np.linalg.norm(xy - xy[i], axis=1)
        along = np.abs(arc - arc[i])
        along = np.minimum(along, length - along)
        mask = along > 45.0
        if mask.any():
            min_sep = min(min_sep, float(d[mask].min()))
    grade = 0.0
    for i in range(count):
        a = closed[i]
        b = closed[(i + 1) % count]
        run = math.hypot(b[0] - a[0], b[2] - a[2])
        if run > 0.01:
            grade = max(grade, abs(b[1] - a[1]) / run)
    return dict(length=length, min_radius=min_radius, min_sep=min_sep, grade=grade,
                required_radius=max(12.0, road_width + 8.0),
                required_sep=road_width + 6.0 + 8.0)


def read_road_width(path: Path) -> float:
    text = path.read_text(encoding="utf-8")
    match = re.search(r"^  roadWidth: ([\d.]+)", text, re.M)
    return float(match.group(1)) if match else 9.0


def waypoint_block(points: np.ndarray) -> str:
    lines = ["  waypoints:"]
    for x, y, z in points:
        lines.append(f"  - {{x: {x:.3f}, y: {y:.3f}, z: {z:.3f}}}")
    return "\n".join(lines) + "\n"


def write_route(path: Path, points: np.ndarray) -> None:
    text = path.read_text(encoding="utf-8")
    block = waypoint_block(points)
    pattern = re.compile(r"^  waypoints:\n(?:  - \{[^\n]*\}\n)+", re.M)
    if not pattern.search(text):
        raise SystemExit(f"waypoints block not found in {path}")
    updated = pattern.sub(block, text, count=1)
    path.write_text(updated, encoding="utf-8")


# Alps and Monaco keep their hand-built layouts: the alpine climb and the flat Monaco
# boulevard are deliberate, and those assets are restored from the previous release.
PRESERVED = {"alps_pass", "monaco_finish"}


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--report", action="store_true")
    args = parser.parse_args()
    failures = 0
    for track_id, spec in ROUTES.items():
        if track_id in PRESERVED:
            print(f"{track_id:16s} preserved hand-built layout")
            continue
        path = TRACKS / f"{track_id}.asset"
        if not path.exists():
            print(f"MISSING {path}")
            failures += 1
            continue
        points = route_points(spec)
        width = read_road_width(path)
        m = metrics(points, width)
        ok = m["min_radius"] >= m["required_radius"] + 4 and m["min_sep"] >= m["required_sep"] + 6 and m["grade"] <= 0.16
        print(f"{track_id:16s} len={m['length']:7.1f} m  minR={m['min_radius']:6.1f} "
              f"(need {m['required_radius']:.0f})  sep={m['min_sep']:6.1f} "
              f"(need {m['required_sep']:.0f})  grade={m['grade']*100:5.1f}%  {'OK' if ok else 'FAIL'}")
        if not ok:
            failures += 1
        if args.write:
            write_route(path, points)
    return 1 if failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
