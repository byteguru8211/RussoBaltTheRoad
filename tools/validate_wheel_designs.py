from pathlib import Path
import json
import math
import bpy

ROOT = Path(__file__).resolve().parents[1]
ASSET_DIR = ROOT / "game_assets" / "vehicles" / "WheelDesigns_1912"


def validate():
    records = []
    errors = []
    for path in sorted(ASSET_DIR.glob("Wheel_*_1912.fbx")):
        bpy.ops.object.select_all(action="SELECT")
        bpy.ops.object.delete(use_global=False)
        try:
            bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
            roots = [obj for obj in bpy.data.objects if obj.type == "EMPTY" and obj.parent is None]
            meshes = [obj for obj in bpy.data.objects if obj.type == "MESH"]
            if not roots:
                raise RuntimeError("No root empty")
            if not meshes:
                raise RuntimeError("No meshes")
            missing_uv = [obj.name for obj in meshes if not obj.data.uv_layers]
            invalid = [obj.name for obj in meshes if any(not math.isfinite(value) for vertex in obj.data.vertices for value in vertex.co)]
            if missing_uv:
                errors.append(f"{path.name}: missing UV {missing_uv}")
            if invalid:
                errors.append(f"{path.name}: invalid vertices {invalid}")
            records.append({
                "file": path.name,
                "root": roots[0].name,
                "meshes": len(meshes),
                "vertices": sum(len(obj.data.vertices) for obj in meshes),
                "faces": sum(len(obj.data.polygons) for obj in meshes),
                "missing_uv": missing_uv,
                "invalid": invalid,
            })
        except Exception as exc:
            errors.append(f"{path.name}: {type(exc).__name__}: {exc}")
    print(json.dumps({"status": "passed" if not errors else "failed", "records": records, "errors": errors}, ensure_ascii=False, indent=2))
    if errors:
        raise SystemExit(1)


validate()
