from pathlib import Path
import json
import math
import traceback
import bpy

ROOT = Path(__file__).resolve().parents[1]
REPORT = ROOT / "docs" / "TRACK_BLEND_VALIDATION.json"
records = []
errors = []

for path in sorted((ROOT / "game_assets" / "tracks").glob("*/*.blend")):
    try:
        bpy.ops.wm.open_mainfile(filepath=str(path), use_scripts=False)
        meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
        invalid = []
        vertices = 0
        faces = 0
        for obj in meshes:
            vertices += len(obj.data.vertices)
            faces += len(obj.data.polygons)
            if any(not math.isfinite(value) for vertex in obj.data.vertices for value in vertex.co):
                invalid.append(obj.name)
            if any(not math.isfinite(value) for value in obj.scale):
                invalid.append(obj.name)
        materials = {material.name for obj in meshes for material in obj.data.materials if material is not None}
        record = {
            "file": path.relative_to(ROOT).as_posix(),
            "objects": len(bpy.context.scene.objects),
            "meshes": len(meshes),
            "materials": len(materials),
            "vertices": vertices,
            "faces": faces,
            "invalid": invalid,
        }
        if not meshes:
            errors.append(f"{path.name}: no meshes")
        if invalid:
            errors.append(f"{path.name}: invalid values in {invalid}")
        records.append(record)
        print("VALIDATED", path.name, len(meshes), vertices, faces)
    except Exception as exc:
        errors.append(f"{path.relative_to(ROOT).as_posix()}: {type(exc).__name__}: {exc}")
        print("FAILED", path.name, type(exc).__name__, str(exc))
        traceback.print_exc()

report = {
    "validated": "2026-11-28",
    "blender": bpy.app.version_string,
    "status": "passed" if not errors else "failed",
    "track_count": len(records),
    "errors": errors,
    "records": records,
}
REPORT.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
print("TRACK_BLEND_VALIDATION", report["status"], len(records), "errors", len(errors))
