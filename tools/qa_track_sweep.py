"""Launch the built game, start selected tracks directly and capture racing frames.

Reuses the standalone QA helpers (window capture, pixel predicates, input) so the
track sweep checks exactly the same build the player receives.
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parent))

import qa_standalone as qa  # noqa: E402

TRACK_CARDS = {
    "winter_departure": (0.1075, 0.714),
    "alps_pass": (0.2575, 0.714),
    "monaco_finish": (0.4075, 0.714),
    "moscow_highway": (0.5575, 0.714),
    "finland_coast": (0.1075, 0.596),
    "tver_forest": (0.2575, 0.596),
    "riga_speedway": (0.4075, 0.596),
    "crimean_coast": (0.5575, 0.596),
}


def run_track(api, image_module, exe: Path, run_dir: Path, track_id: str, drive: bool) -> dict:
    report = {
        "schema_version": 1,
        "started_at_utc": qa.utc_now(),
        "command": {"exe": str(exe), "output": str(run_dir), "timeout": 150},
        "run_directory": str(run_dir),
        "dependencies": {},
        "process": {"launched": False, "pid": None, "terminated_by_qa": False},
        "window": None,
        "fullscreen": {"verified": False},
        "timings": {},
        "completed_stages": [],
        "screenshots": [],
        "inputs": [],
        "checks": [],
        "adjustments": {},
        "driving": {},
        "errors": [],
        "warnings": [],
        "success": False,
    }
    qa_run = qa.StandaloneQA(api, exe, run_dir, report, image_module, 150)
    try:
        qa_run.launch()
        qa_run.find_window()
        qa_run.wait_for("main_menu", qa.looks_like_main_menu, 45)
        qa_run.click(qa.MAIN_EXPEDITION, "Expedition")
        qa_run.wait_for("race_selection", qa.looks_like_race_selection, 20)
        card = TRACK_CARDS[track_id]
        qa_run.click(card, f"Track {track_id}")
        qa_run.sleep(0.4)
        qa_run.capture(f"{track_id}_00_selected")
        qa_run.click(qa.MODE_CIRCUIT, "Circuit")
        qa_run.sleep(0.4)
        qa_run.click(qa.SELECTION_START, "Start")
        qa_run.wait_for("pre_race", qa.looks_like_pre_race, 45)
        qa_run.click(qa.PRE_RACE_START, "PreRace Start")
        qa_run.wait_for("story", qa.looks_like_story, 60)
        qa_run.click(qa.STORY_SKIP, "Story skip")
        qa_run.sleep(4.6)
        qa_run.capture(f"{track_id}_01_start")
        if drive:
            pressed = []
            try:
                qa_run.key_down("W", qa.VK_W)
                pressed.append(("W", qa.VK_W))
                qa_run.sleep(1.0)
                qa_run.key_down("N", qa.VK_N)
                pressed.append(("N", qa.VK_N))
                qa_run.sleep(1.6)
                qa_run.capture(f"{track_id}_02_nitro")
                qa_run.sleep(4.0)
                qa_run.capture(f"{track_id}_03_drive")
                qa_run.sleep(6.0)
                qa_run.capture(f"{track_id}_04_drive_late")
            finally:
                for name, code in reversed(pressed):
                    qa_run.key_up(name, code)
        report["success"] = not report["errors"]
        report["completed_stages"].append("track_capture")
    except Exception as exc:
        qa.add_error(report, getattr(exc, "stage", "track"), exc)
    finally:
        qa_run.cleanup()
        report["finished_at_utc"] = qa.utc_now()
        (run_dir / "qa_report.json").write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    return report


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--exe", type=Path, default=ROOT / "Builds" / "RussoBaltTheRoad.exe")
    parser.add_argument("--tracks", default="winter_departure")
    parser.add_argument("--drive", action="store_true")
    parser.add_argument("--timeout", type=float, default=150.0)
    args = parser.parse_args()
    if os.name != "nt":
        print("Windows only")
        return 2
    from PIL import Image

    tracks = [name.strip() for name in args.tracks.split(",") if name.strip()]
    output = ROOT / "previews" / "qa_tracks"
    output.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    api = qa.WindowsAPI()
    failures = []
    for track_id in tracks:
        run_dir = output / f"{stamp}_{track_id}_{uuid.uuid4().hex[:6]}"
        run_dir.mkdir()
        report = run_track(api, Image, args.exe.resolve(), run_dir, track_id, args.drive)
        print(f"{track_id}: success={report['success']} dir={run_dir}")
        if report["errors"]:
            failures.append((track_id, report["errors"]))
    if failures:
        for track_id, errors in failures:
            print(f"FAILED {track_id}: {errors}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
