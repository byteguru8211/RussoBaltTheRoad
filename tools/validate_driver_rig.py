from pathlib import Path
import json
import bpy

ROOT = Path(__file__).resolve().parents[1]
BLEND = ROOT / "game_assets" / "characters" / "Historical_Characters.blend"

bpy.ops.wm.open_mainfile(filepath=str(BLEND))
body = bpy.data.objects.get("CHR_Driver_1912_Body_HD")
rig = bpy.data.objects.get("CHR_Driver_1912_Rig")
errors = []
record = {"blend": str(BLEND), "checks": {}}
if body is None or rig is None:
    errors.append("Driver body or rig is missing")
else:
    arm_groups = {
        index: group.name
        for index, group in enumerate(body.vertex_groups)
        if any(token in group.name for token in ("Clavicle", "UpperArm", "Forearm", "Hand"))
    }
    torso_vertices = 0
    leaking_vertices = 0
    maximum_arm_weight = 0.0
    for vertex in body.data.vertices:
        if not (1.0 <= vertex.co.z <= 1.5 and abs(vertex.co.x) < 0.17):
            continue
        torso_vertices += 1
        arm_weight = sum(weight.weight for weight in vertex.groups if weight.group in arm_groups)
        maximum_arm_weight = max(maximum_arm_weight, arm_weight)
        if arm_weight > 0.01:
            leaking_vertices += 1
    record["checks"]["torso_vertices"] = torso_vertices
    record["checks"]["torso_arm_leaks"] = leaking_vertices
    record["checks"]["maximum_torso_arm_weight"] = round(maximum_arm_weight, 6)
    if leaking_vertices:
        errors.append(f"{leaking_vertices} torso vertices retain arm influence")

    tracks = []
    for track in rig.animation_data.nla_tracks:
        for strip in track.strips:
            tracks.append({
                "name": strip.name,
                "influence": round(float(strip.influence), 4),
                "muted": bool(strip.mute),
                "frame_start": int(strip.frame_start),
                "frame_end": int(strip.frame_end),
            })
    record["checks"]["nla_strips"] = tracks
    for clip in ("Idle", "Walk", "Drive"):
        if not any(strip["name"].endswith(clip) and strip["influence"] == 1.0 and not strip["muted"] for strip in tracks):
            errors.append(f"NLA strip {clip} is missing, muted or not fully influential")

    scale_samples = []
    for frame in (1, 16, 31, 81, 111):
        bpy.context.scene.frame_set(frame)
        scales = [tuple(round(value, 6) for value in bone.scale) for bone in rig.pose.bones]
        scale_samples.append({"frame": frame, "non_unit_bones": sum(any(abs(value - 1.0) > 0.0001 for value in scale) for scale in scales)})
    record["checks"]["scale_samples"] = scale_samples
    if any(sample["non_unit_bones"] for sample in scale_samples):
        errors.append("Pose bones change scale in authored clips")

record["status"] = "passed" if not errors else "failed"
record["errors"] = errors
print(json.dumps(record, ensure_ascii=False, indent=2))
if errors:
    raise SystemExit(1)
