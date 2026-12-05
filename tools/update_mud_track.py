"""Update TrackData fields for the Tver mud stage and refresh route-dependent metadata."""

from __future__ import annotations

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
TRACKS = ROOT / "unity-project" / "Assets" / "Resources" / "Tracks"


def quoted(value: str) -> str:
    return json.dumps(value, ensure_ascii=True)


def set_field(text: str, name: str, value: str) -> str:
    pattern = re.compile(rf"^  {name}:.*$", re.M)
    line = f"  {name}: {value}"
    if not pattern.search(text):
        raise SystemExit(f"field {name} not found")
    return pattern.sub(lambda _match: line, text, count=1)


def main() -> int:
    path = TRACKS / "tver_forest.asset"
    text = path.read_text(encoding="utf-8")
    text = set_field(text, "displayName", quoted("Тверская распутица"))
    text = set_field(text, "description", quoted(
        "Разбитая дождями лесная дорога: глубокая колея, грязь из-под колёс и машина, "
        "которая слушается только с уважением."))
    text = set_field(text, "storyTitle", quoted("Распутица"))
    text = set_field(text, "storyText", quoted(
        "После ночного дождя тверская дорога превратилась в месиво. Держитесь колеи, "
        "не газуйте в грязи и дотяните до финишного столба."))
    text = set_field(text, "surfaceGrip", "0.42")
    text = set_field(text, "roadColor", "{r: 0.27, g: 0.2, b: 0.12, a: 1}")
    text = set_field(text, "groundColor", "{r: 0.25, g: 0.22, b: 0.13, a: 1}")
    text = set_field(text, "curbColor", "{r: 0.35, g: 0.27, b: 0.17, a: 1}")
    path.write_text(text, encoding="utf-8")
    print(f"updated {path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
