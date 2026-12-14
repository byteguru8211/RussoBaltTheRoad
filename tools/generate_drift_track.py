"""Generates the drift ring track asset: a wide, flowing circuit made for long slides.

The radius breathes with three low-frequency lobes, so every corner is a long sweeper with a
short straight between them. The road is 13.5 m wide: enough to hold a slide without touching
the fence, and wide enough for a beginner to recover.
"""
import math
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSET = os.path.join(ROOT, "unity-project", "Assets", "Resources", "Tracks", "drift_ring.asset")

POINTS = 96
BASE_RADIUS = 196.0
LOBE_A = 38.0
LOBE_B = 15.0


def esc(text):
    return "".join(ch if ord(ch) < 128 else "\\u%04x" % ord(ch) for ch in text)


def radius(theta):
    return BASE_RADIUS + LOBE_A * math.sin(3.0 * theta + 0.7) + LOBE_B * math.sin(5.0 * theta + 1.3)


def height(theta):
    return 0.55 * math.sin(2.0 * theta + 0.2) + 0.3 * math.sin(5.0 * theta + 0.4)


def main():
    lines = []
    for i in range(POINTS):
        theta = i / POINTS * math.tau
        r = radius(theta)
        x = r * math.cos(theta)
        z = r * math.sin(theta)
        y = height(theta)
        lines.append("  - {x: %.3f, y: %.3f, z: %.3f}" % (x, y, z))

    waypoints = "\n".join(lines)
    display = esc("Дрифт-кольцо")
    chapter = esc("Свободный заезд")
    description = esc(
        "Широкое асфальтовое кольцо для заносов: длинные дуги, короткие прямые и широкая "
        "дорога. Держите угол, тяните газ и собирайте множитель, пока машина идёт боком."
    )
    story_title = esc("Боком по кольцу")
    story_text = esc(
        "Инженеры Руссо-Балта нашли пустой асфальтовый трек за заводом. Здесь не важен "
        "финишный флаг: важно, как долго машина идёт в заносе и насколько чистым получается угол."
    )
    location = esc("Рига · 1912")

    content = f"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &11400000
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: 0}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: 22035548a74c49b4990beb51bda5bbb4, type: 3}}
  m_Name: drift_ring
  m_EditorClassIdentifier: Assembly-CSharp::TrackData
  id: drift_ring
  displayName: "{display}"
  chapter: "{chapter}"
  description: "{description}"
  waypoints:
{waypoints}
  roadWidth: 13.5
  laps: 1
  aiCount: 0
  surfaceGrip: 0.95
  timeLimit: 300
  reward: 700
  roadColor: {{r: 0.22, g: 0.22, b: 0.24, a: 1}}
  groundColor: {{r: 0.32, g: 0.4, b: 0.2, a: 1}}
  curbColor: {{r: 0.82, g: 0.76, b: 0.6, a: 1}}
  storyTitle: "{story_title}"
  storyText: "{story_text}"
  previewResource: UI/Hero
  scenery: speedway
  sections: []
  sceneName: Race_Runtime
  prerequisiteTrackId: 
  location: "{location}"
"""
    os.makedirs(os.path.dirname(ASSET), exist_ok=True)
    with open(ASSET, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(content)
    print("Wrote", ASSET, "with", POINTS, "waypoints")


if __name__ == "__main__":
    main()
