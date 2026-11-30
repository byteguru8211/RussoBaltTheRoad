from pathlib import Path
import json
import math
import shutil
import sys
import traceback

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import blender_assetlib as assetlib

ASSET_DIR = ROOT / "game_assets" / "prerace"
BLEND_PATH = ASSET_DIR / "PreRace_EngineCutaway.blend"
FBX_PATH = ASSET_DIR / "PreRace_EngineCutaway.fbx"
RESOURCE_FBX_PATH = ROOT / "unity-project" / "Assets" / "Resources" / "PreRace" / "PreRace_EngineCutaway.fbx"
COLLECTION_NAME = "PreRace_EngineCutaway"
TRIANGLE_BUDGET = 4000
COLL = None

CRANK_Z = 0.28
CRANK_RADIUS = 0.105
ROD_LENGTH = 0.46
WRIST_OFFSET = 0.10
CYLINDER_Y = (-0.60, -0.20, 0.20, 0.60)
PISTON_PHASES = (0.0, math.pi, math.pi, 0.0)


def pbr_material(name, color, metallic, roughness, bump=0.04, coat=0.0):
    material = assetlib.material(name, color, metallic=metallic, roughness=roughness, coat=coat)
    if bump > 0.0:
        nodes = material.node_tree.nodes
        links = material.node_tree.links
        bsdf = nodes.get("Principled BSDF")
        coordinates = nodes.new("ShaderNodeTexCoord")
        coordinates.location = (-700, -180)
        noise = nodes.new("ShaderNodeTexNoise")
        noise.location = (-500, -180)
        noise.inputs["Scale"].default_value = 24.0
        noise.inputs["Detail"].default_value = 2.0
        noise.inputs["Roughness"].default_value = 0.7
        normal = nodes.new("ShaderNodeBump")
        normal.location = (-220, -160)
        normal.inputs["Strength"].default_value = bump
        normal.inputs["Distance"].default_value = 0.012
        links.new(coordinates.outputs["UV"], noise.inputs["Vector"])
        links.new(noise.outputs["Fac"], normal.inputs["Height"])
        links.new(normal.outputs["Normal"], bsdf.inputs["Normal"])
    return material


def create_materials():
    return {
        "iron": pbr_material("PRE_Cutaway_Iron", (0.105, 0.115, 0.108), 0.72, 0.62, 0.10),
        "steel": pbr_material("PRE_Cutaway_Steel", (0.23, 0.25, 0.24), 0.9, 0.27, 0.035),
        "aluminum": pbr_material("PRE_Cutaway_Aluminum", (0.58, 0.61, 0.58), 0.82, 0.3, 0.025),
        "brass": pbr_material("PRE_Cutaway_Brass", (0.56, 0.34, 0.105), 0.88, 0.31, 0.03),
        "copper": pbr_material("PRE_Cutaway_Copper", (0.42, 0.16, 0.065), 0.82, 0.36, 0.04),
        "green": pbr_material("PRE_Cutaway_RacingGreen", (0.035, 0.12, 0.085), 0.38, 0.29, 0.035, 0.45),
        "black": pbr_material("PRE_Cutaway_BlackenedSteel", (0.025, 0.032, 0.03), 0.68, 0.46, 0.05),
        "leather": pbr_material("PRE_Cutaway_Leather", (0.22, 0.095, 0.045), 0.0, 0.66, 0.08),
    }


def box(name, location, dimensions, material, parent=None, bevel=0.012, rotation=(0.0, 0.0, 0.0)):
    obj = assetlib.box(name, location, dimensions, material, parent, COLL, bevel=bevel, rotation=rotation)
    for modifier in obj.modifiers:
        if modifier.type == "BEVEL":
            modifier.segments = 1
    return obj


def cylinder(name, location, radius, depth, material, parent=None, axis="Z", vertices=12, bevel=0.0):
    return assetlib.cylinder(name, location, radius, depth, material, parent, COLL, axis=axis, vertices=vertices, bevel=bevel)


def cylinder_between(name, start, end, radius, material, parent=None, vertices=8):
    direction = Vector(end) - Vector(start)
    midpoint = (Vector(start) + Vector(end)) * 0.5
    rotation = direction.to_track_quat("Z", "Y").to_euler()
    return assetlib.cylinder(name, midpoint, radius, direction.length, material, parent, COLL, vertices=vertices, rotation=rotation, bevel=0.0)


def lathe_z(name, profile, material, segments=12, location=(0.0, 0.0, 0.0), parent=None):
    vertices = []
    uvs = []
    for index in range(segments):
        angle = index / segments * math.tau
        for ring, (height, radius) in enumerate(profile):
            vertices.append((radius * math.cos(angle), radius * math.sin(angle), height))
            uvs.append((index / segments, ring / max(1, len(profile) - 1)))
    faces = []
    for index in range(segments):
        next_index = (index + 1) % segments
        for ring in range(len(profile) - 1):
            a = index * len(profile) + ring
            b = next_index * len(profile) + ring
            c = next_index * len(profile) + ring + 1
            d = index * len(profile) + ring + 1
            faces.append((a, b, c, d))
    faces.append(tuple(reversed(range(len(profile)))))
    offset = (segments - 1) * len(profile)
    faces.append(tuple(offset + ring for ring in range(len(profile))))
    obj = assetlib.mesh(name, vertices, faces, material, parent, COLL, smooth=True, uvs=uvs)
    obj.location = location
    return obj


def cylinder_sleeve(name, center_y, material, parent=None):
    segments = 8
    outer_radius = 0.165
    inner_radius = 0.139
    bottom = 0.46
    top = 0.96
    vertices = []
    uvs = []
    for height in (bottom, top):
        for radius in (outer_radius, inner_radius):
            for index in range(segments + 1):
                angle = math.pi * 0.5 + index / segments * math.pi
                vertices.append((radius * math.cos(angle), center_y + radius * math.sin(angle), height))
                uvs.append((index / segments, 0.0 if radius == outer_radius else 1.0))
    ring = segments + 1
    faces = []
    for index in range(segments):
        # Outer wall, inner wall, top rim and bottom rim; the +X side stays open.
        faces.append((index, index + 1, 2 * ring + index + 1, 2 * ring + index))
        faces.append((ring + index, 3 * ring + index, 3 * ring + index + 1, ring + index + 1))
        faces.append((2 * ring + index, 2 * ring + index + 1, 3 * ring + index + 1, 3 * ring + index))
        faces.append((index, ring + index, ring + index + 1, index + 1))
    faces.append((0, ring, 3 * ring, 2 * ring))
    faces.append((segments, 2 * ring + segments, 3 * ring + segments, ring + segments))
    obj = assetlib.mesh(name, vertices, faces, material, parent, COLL, smooth=True, uvs=uvs)
    return obj


def gear(name, location, radius, depth, teeth, material, parent=None):
    vertices = []
    uvs = []
    count = teeth * 2
    for layer, height in enumerate((-depth * 0.5, depth * 0.5)):
        for index in range(count):
            angle = index / count * math.tau
            current_radius = radius if index % 2 == 0 else radius * 0.84
            vertices.append((current_radius * math.cos(angle), height, current_radius * math.sin(angle)))
            uvs.append((index / count, layer))
    faces = []
    for index in range(count):
        next_index = (index + 1) % count
        faces.append((index, count + index, count + next_index, next_index))
    faces.append(tuple(range(count)))
    faces.append(tuple(count + index for index in reversed(range(count))))
    obj = assetlib.mesh(name, vertices, faces, material, parent, COLL, smooth=False, uvs=uvs)
    obj.location = location
    return obj


def build_block(materials, root):
    block = assetlib.empty("EngineBlock", parent=root, coll=COLL)
    box("CrankcaseFloor", (0.0, 0.0, 0.095), (0.78, 1.50, 0.08), materials["iron"], block, 0.02)
    box("CrankcaseFarWall", (-0.34, 0.0, 0.20), (0.10, 1.50, 0.24), materials["iron"], block, 0.02)
    box("OilSump", (0.0, 0.0, 0.075), (0.64, 1.34, 0.15), materials["black"], block, 0.03)
    box("BlockFarWall", (-0.34, 0.0, 0.57), (0.10, 1.48, 0.60), materials["iron"], block, 0.02)
    box("BlockNearRail", (0.34, 0.0, 0.34), (0.08, 1.48, 0.15), materials["iron"], block, 0.015)
    box("BlockFront", (0.0, -0.74, 0.55), (0.68, 0.10, 0.58), materials["iron"], block, 0.02)
    box("BlockRear", (0.0, 0.74, 0.55), (0.68, 0.10, 0.58), materials["iron"], block, 0.02)
    box("HeadFarDeck", (-0.22, 0.0, 0.97), (0.30, 1.54, 0.10), materials["aluminum"], block, 0.015)
    box("HeadNearRail", (0.30, 0.0, 0.94), (0.10, 1.54, 0.08), materials["aluminum"], block, 0.012)
    box("ValveCover", (-0.22, 0.0, 1.075), (0.30, 1.42, 0.13), materials["green"], block, 0.04)
    for index, center_y in enumerate(CYLINDER_Y, 1):
        cylinder_sleeve(f"CylinderSleeve_{index}", center_y, materials["iron"], block)
    for side in (-1, 1):
        for center_y in (-0.55, 0.55):
            box(f"EngineMount_{side}_{center_y}", (side * 0.43, center_y, 0.16), (0.16, 0.18, 0.10), materials["steel"], block, 0.015)
    return block


def build_motion(materials, root):
    motion = assetlib.empty("EngineMotion", parent=root, coll=COLL)
    crank = assetlib.empty("Crank", (0.0, 0.0, CRANK_Z), motion, COLL, "CIRCLE")
    # The crankshaft runs along the engine (Blender Y), like the main journals of an inline four.
    # It used to run across the car (X), so the long shaft and the throws whipped sideways as the crank turned.
    cylinder("CrankShaft", (0.0, 0.0, 0.0), 0.043, 1.42, materials["steel"], crank, axis="Y", vertices=12)
    for index, (center_y, phase) in enumerate(zip(CYLINDER_Y, PISTON_PHASES), 1):
        radial_y = -CRANK_RADIUS * math.sin(phase)
        radial_z = CRANK_RADIUS * math.cos(phase)
        pin_location = (0.0, center_y + radial_y, radial_z)
        cylinder(f"CrankPin_{index}", pin_location, 0.027, 0.20, materials["steel"], crank, axis="Y", vertices=10)
        web_location = (0.0, center_y + radial_y * 0.5, radial_z * 0.5)
        box(f"CrankWeb_{index}", web_location, (0.12, 0.065, CRANK_RADIUS + 0.09), materials["steel"], crank, 0.012, (phase, 0.0, 0.0))
        box(f"CrankCounterweight_{index}", (0.0, center_y - radial_y * 0.62, -radial_z * 0.62), (0.13, 0.15, 0.10), materials["black"], crank, 0.012, (phase, 0.0, 0.0))

        pin = (0.0, center_y + radial_y, CRANK_Z + radial_z)
        wrist = (0.0, center_y, CRANK_Z + radial_z + ROD_LENGTH)
        midpoint = tuple((pin[axis] + wrist[axis]) * 0.5 for axis in range(3))
        rod_profile = [
            (-ROD_LENGTH * 0.5, 0.052),
            (-ROD_LENGTH * 0.5 + 0.055, 0.052),
            (-0.09, 0.027),
            (0.09, 0.027),
            (ROD_LENGTH * 0.5 - 0.055, 0.047),
            (ROD_LENGTH * 0.5, 0.047),
        ]
        lathe_z(f"Rod_{index}", rod_profile, materials["aluminum"], segments=10, location=midpoint, parent=motion)

        piston = assetlib.empty(f"Piston_{index}", (0.0, center_y, wrist[2] + WRIST_OFFSET), motion, COLL, "CIRCLE")
        piston_profile = [(-0.10, 0.105), (-0.085, 0.12), (-0.07, 0.13), (0.055, 0.13), (0.075, 0.12), (0.09, 0.105)]
        lathe_z(f"Piston_{index}_Crown", piston_profile, materials["aluminum"], segments=12, parent=piston)
        cylinder(f"WristPin_{index}", (0.0, 0.0, -WRIST_OFFSET), 0.025, 0.23, materials["steel"], piston, axis="X", vertices=8)
    return motion


def build_details(materials, root):
    details = assetlib.empty("EngineDetails", parent=root, coll=COLL)
    cylinder("IntakeManifold", (-0.50, 0.0, 0.80), 0.04, 1.34, materials["steel"], details, axis="Y", vertices=10)
    cylinder("ExhaustManifold", (-0.49, 0.0, 0.47), 0.038, 1.34, materials["copper"], details, axis="Y", vertices=10)
    for index, center_y in enumerate(CYLINDER_Y, 1):
        cylinder_between(f"IntakeRunner_{index}", (-0.50, center_y, 0.80), (-0.30, center_y, 0.84), 0.026, materials["steel"], details, vertices=6)
        cylinder_between(f"ExhaustRunner_{index}", (-0.49, center_y, 0.47), (-0.30, center_y, 0.61), 0.027, materials["copper"], details, vertices=6)

    fan = assetlib.empty("CoolingFan", (0.0, -0.91, 0.58), details, COLL, "CIRCLE")
    cylinder("FanHub", (0.0, 0.0, 0.0), 0.075, 0.10, materials["brass"], fan, axis="Y", vertices=12)
    for index in range(6):
        angle = index / 6 * math.tau
        box(f"FanBlade_{index+1}", (math.sin(angle) * 0.15, 0.0, math.cos(angle) * 0.15), (0.055, 0.025, 0.24), materials["brass"], fan, 0.006, (0.0, angle, 0.0))
    gear("TimingGear", (0.0, -0.83, 0.46), 0.12, 0.045, 16, materials["brass"], details)
    cylinder("Flywheel", (0.0, 0.84, CRANK_Z), 0.18, 0.07, materials["iron"], details, axis="Y", vertices=16)

    box("MakerPlate", (-0.408, 0.0, 0.64), (0.018, 0.42, 0.14), materials["brass"], details, 0.008)
    for index, center_y in enumerate((-0.16, 0.16), 1):
        cylinder(f"MakerPlateRivet_{index}", (-0.422, center_y, 0.64), 0.012, 0.025, materials["steel"], details, axis="X", vertices=6)
    for index, center_y in enumerate((-0.60, -0.36, -0.12, 0.12, 0.36, 0.60), 1):
        cylinder(f"ValveCoverBolt_{index}", (-0.22, center_y, 1.16), 0.016, 0.035, materials["steel"], details, vertices=6)
    return details


def build_hood(materials, root):
    hood = assetlib.empty("HoodDetails", parent=root, coll=COLL)
    hinge = assetlib.empty("HoodHinge", (-0.40, 0.0, 1.02), hood, COLL, "CIRCLE")
    hinge.rotation_euler[1] = math.radians(-55)
    box("HoodPanel", (0.23, 0.0, 0.0), (0.46, 1.62, 0.028), materials["green"], hinge, 0.012)
    for index, center_y in enumerate((-0.50, 0.50), 1):
        box(f"HoodRib_{index}", (0.23, center_y, 0.022), (0.47, 0.028, 0.018), materials["green"], hinge, 0.006)
        box(f"HoodStrap_{index}", (0.23, -center_y * 0.84, 0.026), (0.48, 0.035, 0.012), materials["leather"], hinge, 0.0)
        cylinder(f"HoodHingePin_{index}", (0.0, center_y * 1.16, 0.0), 0.025, 0.10, materials["brass"], hinge, axis="Y", vertices=8)
    return hood


def apply_modifiers(root):
    bpy.context.view_layer.objects.active = root
    for obj in assetlib.descendants(root):
        if obj.type != "MESH":
            continue
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        for modifier in list(obj.modifiers):
            bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.ops.object.select_all(action="DESELECT")


def validate(root):
    required = ["Crank"]
    for index in range(1, 5):
        required.extend((f"Piston_{index}", f"Rod_{index}", f"CrankPin_{index}", f"WristPin_{index}"))
    names = {obj.name for obj in assetlib.descendants(root)}
    missing = sorted(set(required) - names)
    if missing:
        raise RuntimeError(f"Missing required engine nodes: {missing}")
    meshes = [obj for obj in assetlib.descendants(root) if obj.type == "MESH"]
    missing_uv = [obj.name for obj in meshes if not obj.data.uv_layers]
    missing_material = [obj.name for obj in meshes if not obj.data.materials]
    if missing_uv or missing_material:
        raise RuntimeError(f"UVs missing on {missing_uv}; materials missing on {missing_material}")
    triangles = sum(assetlib.mesh_triangle_count(obj) for obj in meshes)
    if triangles > TRIANGLE_BUDGET:
        raise RuntimeError(f"Engine cutaway is {triangles} triangles; budget is {TRIANGLE_BUDGET}")
    return {
        "objects": len(assetlib.descendants(root)),
        "meshes": len(meshes),
        "triangles": triangles,
        "materials": len({material.name for obj in meshes for material in obj.data.materials}),
        "dimensions_m": assetlib.asset_stats(root)["dimensions_m"],
        "required_nodes": required,
    }


def build():
    global COLL
    scene = assetlib.reset_scene()
    scene.name = COLLECTION_NAME
    collection = assetlib.collection(COLLECTION_NAME)
    COLL = collection
    materials = create_materials()
    root = assetlib.empty(COLLECTION_NAME, coll=collection, display="CUBE")
    root["asset_id"] = "prerace_engine_cutaway_1912"
    root["triangle_budget"] = TRIANGLE_BUDGET
    root["animation"] = "Runtime slider-crank; Crank rotates about X, pistons translate along Z in Blender space."
    root["coordinate_system"] = "Blender meters/Z-up/front -Y; FBX converts to Unity Y-up/forward +Z."
    build_block(materials, root)
    build_motion(materials, root)
    build_details(materials, root)
    build_hood(materials, root)
    bpy.context.view_layer.update()
    assetlib.ensure_uvs(root)
    apply_modifiers(root)
    bpy.context.view_layer.update()
    stats = validate(root)
    assetlib.export_fbx(root, FBX_PATH)
    RESOURCE_FBX_PATH.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(FBX_PATH, RESOURCE_FBX_PATH)
    assetlib.save_blend(BLEND_PATH)
    stats.update({"fbx": str(FBX_PATH), "unity_fbx": str(RESOURCE_FBX_PATH), "blend": str(BLEND_PATH)})
    print("PRERACE_ENGINE_CUTAWAY_OK", json.dumps(stats, ensure_ascii=False))


try:
    build()
except Exception as exc:
    print("PRERACE_ENGINE_CUTAWAY_ERROR", type(exc).__name__, str(exc))
    traceback.print_exc()
    raise
