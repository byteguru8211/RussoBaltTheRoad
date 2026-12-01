import bpy
import math
import os

OUT = r"D:/programming/RussoBaltTheRoad/unity-project/Assets/Resources/Environment/Livonian/FBX"
os.makedirs(OUT, exist_ok=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def material(name, color, rough=0.72, metallic=0.0):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (color[0], color[1], color[2], 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metallic
    return m


def move_to(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def box(name, loc, size, mat, rot=(0, 0, 0), col=None):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc, rotation=rot)
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    obj.scale = size
    obj.data.materials.append(mat)
    if col is not None:
        move_to(obj, col)
    return obj


def cylinder(name, loc, radius, depth, mat, rot=(0, 0, 0), vertices=12, col=None):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=depth, location=loc, rotation=rot)
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    obj.data.materials.append(mat)
    if col is not None:
        move_to(obj, col)
    return obj


def roof(name, loc, size, mat, rot=(0, 0, 0), col=None):
    verts = [(-0.5, -0.5, 0), (0.5, -0.5, 0), (0.5, 0.5, 0), (-0.5, 0.5, 0),
             (0, -0.5, 0.6), (0, 0.5, 0.6)]
    faces = [(0, 1, 2, 3), (0, 4, 1), (1, 4, 5, 2), (2, 5, 3), (3, 5, 4, 0)]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    obj = bpy.data.objects.new(name, me)
    obj.location = loc
    obj.scale = size
    obj.rotation_euler = rot
    obj.data.materials.append(mat)
    if col is not None:
        col.objects.link(obj)
    else:
        bpy.context.scene.collection.objects.link(obj)
    return obj


def text_mesh(name, body, loc, size, mat, rot=(math.radians(90), 0, 0), col=None):
    bpy.ops.object.text_add(location=loc, rotation=rot)
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    obj.data.body = body
    obj.data.align_x = "CENTER"
    obj.data.align_y = "CENTER"
    obj.data.size = size
    obj.data.extrude = 0.025
    obj.data.materials.append(mat)
    bpy.ops.object.convert(target="MESH")
    obj = bpy.context.view_layer.objects.active
    if col is not None:
        move_to(obj, col)
    return obj


def merge_by_material(col):
    groups = {}
    for obj in list(col.objects):
        if obj.type != "MESH":
            continue
        key = tuple(sorted(m.name if m else "" for m in obj.data.materials))
        groups.setdefault(key, []).append(obj)
    for objects in groups.values():
        if len(objects) < 2:
            continue
        bpy.ops.object.select_all(action="DESELECT")
        for obj in objects:
            obj.select_set(True)
        bpy.context.view_layer.objects.active = objects[0]
        bpy.ops.object.join()


def export(name, col):
    merge_by_material(col)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in col.objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = next(iter(col.objects))
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        apply_unit_scale=True,
        global_scale=1.0,
        object_types={"MESH"},
    )
    print("EXPORTED", path, len(col.objects))


def mats():
    return {
        "stone": material("Livonian_Stone", (0.34, 0.33, 0.29), 0.9),
        "stone_warm": material("Livonian_Stone_Warm", (0.48, 0.42, 0.32), 0.9),
        "cobble": material("Livonian_Cobble", (0.24, 0.22, 0.19), 0.85),
        "asphalt": material("Livonian_Asphalt", (0.18, 0.18, 0.17), 0.8),
        "timber": material("Livonian_Timber", (0.16, 0.10, 0.06), 0.8),
        "timber_dark": material("Livonian_Timber_Dark", (0.09, 0.06, 0.04), 0.8),
        "plaster": material("Livonian_Plaster", (0.72, 0.67, 0.56), 0.9),
        "roof": material("Livonian_Roof_Tile", (0.31, 0.11, 0.07), 0.78),
        "slate": material("Livonian_Roof_Slate", (0.16, 0.18, 0.19), 0.7),
        "brass": material("Livonian_Brass", (0.55, 0.38, 0.14), 0.35, 0.7),
        "iron": material("Livonian_Iron", (0.10, 0.11, 0.11), 0.45, 0.5),
        "glass": material("Livonian_Window_Glass", (0.42, 0.58, 0.62), 0.15, 0.1),
        "banner": material("Livonian_Banner_Red", (0.45, 0.08, 0.06), 0.8),
        "cream": material("Livonian_Banner_Cream", (0.82, 0.76, 0.61), 0.85),
        "grass": material("Livonian_Grass", (0.16, 0.25, 0.11), 1.0),
        "gravel": material("Livonian_Gravel", (0.44, 0.40, 0.33), 1.0),
        "hay": material("Livonian_Hay", (0.66, 0.52, 0.24), 1.0),
        "white": material("Livonian_White", (0.88, 0.86, 0.78), 0.8),
        "black": material("Livonian_Black", (0.04, 0.04, 0.04), 0.7),
        "green": material("Livonian_Hedge", (0.10, 0.20, 0.08), 1.0),
    }


def build_paddock():
    reset()
    m = mats()
    col = collection("Livonian_Paddock")

    # The asset is authored with the racing direction along +Y.
    box("Paddock_Ground", (0, 0, -0.08), (54, 96, 0.12), m["grass"], col=col)
    box("Paddock_Gravel_Apron", (9, 0, -0.02), (18, 88, 0.08), m["gravel"], col=col)
    box("Start_Straight", (0, 0, 0.025), (10.5, 92, 0.09), m["cobble"], col=col)

    for i in range(21):
        x = -5.0 + i * 0.5
        box("Start_Checker_%02d" % i, (x, 0.0, 0.075), (0.48, 0.9, 0.03),
            m["black"] if i % 2 == 0 else m["white"], col=col)

    box("Pit_Lane", (12.2, 0, 0.018), (6.2, 82, 0.08), m["asphalt"], col=col)
    box("Pit_Wall", (8.9, 0, 0.55), (0.45, 82, 1.1), m["white"], col=col)
    box("Pit_Wall_Cap", (8.9, 0, 1.12), (0.62, 82, 0.12), m["stone"], col=col)
    for i in range(10):
        box("Pit_Box_%02d" % i, (12.2, -36 + i * 8, 0.075), (5.4, 0.18, 0.02), m["white"], col=col)

    px = 19.0
    box("Pit_Building_Base", (px, 2, 2.0), (10.5, 58, 4.0), m["stone_warm"], col=col)
    box("Pit_Building_Upper", (px, 2, 5.35), (10.2, 57.2, 2.7), m["plaster"], col=col)
    box("Pit_Building_Timber_Band", (px, 2, 4.02), (10.35, 57.5, 0.22), m["timber_dark"], col=col)
    roof("Pit_Building_Roof", (px, 2, 6.75), (11.6, 59.5, 3.3), m["slate"], col=col)

    for y in (-20, 24):
        box("Pit_Chimney_%d" % y, (px + 2.8, y, 8.2), (1.0, 1.0, 3.0), m["stone_warm"], col=col)
        box("Pit_Chimney_Cap_%d" % y, (px + 2.8, y, 9.75), (1.2, 1.2, 0.2), m["stone"], col=col)

    for y in range(-26, 29, 4):
        box("Pit_Timber_Post_%d" % y, (px - 5.15, y, 5.35), (0.18, 0.18, 2.7), m["timber"], col=col)
    box("Pit_Timber_Rail_Top", (px - 5.15, 2, 6.55), (0.18, 57, 0.18), m["timber"], col=col)
    box("Pit_Timber_Rail_Mid", (px - 5.15, 2, 5.0), (0.18, 57, 0.18), m["timber"], col=col)

    for i, y in enumerate(range(-23, 27, 6)):
        box("Pit_Window_Frame_%02d" % i, (px - 5.28, y, 5.45), (0.12, 2.0, 1.5), m["timber_dark"], col=col)
        box("Pit_Window_Glass_%02d" % i, (px - 5.35, y, 5.45), (0.06, 1.75, 1.25), m["glass"], col=col)
        box("Pit_Window_Sill_%02d" % i, (px - 5.32, y, 4.62), (0.3, 2.3, 0.14), m["stone"], col=col)

    for i, y in enumerate(range(-20, 25, 10)):
        box("Pit_Garage_Door_%02d" % i, (px - 5.3, y, 2.1), (0.12, 5.2, 3.8), m["timber_dark"], col=col)
        for j in range(4):
            box("Pit_Door_Slat_%02d_%d" % (i, j), (px - 5.38, y - 1.95 + j * 1.3, 2.1),
                (0.05, 0.12, 3.8), m["timber"], col=col)

    box("Pit_Awning", (px - 8.0, 2, 4.2), (6.0, 58, 0.14), m["cream"],
        rot=(0, math.radians(-8), 0), col=col)
    for y in range(-26, 29, 6):
        box("Pit_Awning_Beam_%d" % y, (px - 10.6, y, 3.85), (0.18, 0.18, 3.4), m["timber"], col=col)

    for y, body in [(-22, "RUSSO-BALT"), (0, "LIVONIA 1912"), (22, "PIT LANE")]:
        box("Pit_Sign_Board_%d" % y, (px - 5.5, y, 7.55), (0.18, 7.0, 1.2), m["banner"], col=col)
        text_mesh("Pit_Sign_Text_%d" % y, body, (px - 5.63, y, 7.55), 0.62, m["cream"],
                  rot=(math.radians(90), 0, math.radians(-90)), col=col)

    for i in range(6):
        box("Grandstand_Step_%02d" % i, (-13.5 - i * 0.75, 0, 0.22 + i * 0.42),
            (1.0, 30, 0.42), m["timber"], col=col)
    box("Grandstand_Back", (-18.2, 0, 2.8), (0.5, 30, 5.0), m["timber_dark"], col=col)
    roof("Grandstand_Roof", (-14.4, 0, 6.6), (9.5, 31.5, 2.2), m["roof"], col=col)
    for y in (-13, -4, 5, 14):
        box("Grandstand_Post_%d" % y, (-10.2, y, 3.4), (0.3, 0.3, 6.4), m["timber"], col=col)
        box("Grandstand_Post_Back_%d" % y, (-18.2, y, 3.4), (0.3, 0.3, 6.4), m["timber"], col=col)
    for i in range(8):
        box("Grandstand_Stair_%02d" % i, (-9.4, 17.5, 0.2 + i * 0.4), (3.2, 0.8, 0.4), m["stone"], col=col)

    for x, tag in ((-7.0, "L"), (7.0, "R")):
        box("Gantry_Tower_%s" % tag, (x, -1.0, 4.0), (1.2, 1.2, 8.0), m["stone_warm"], col=col)
        box("Gantry_Tower_Cap_%s" % tag, (x, -1.0, 8.15), (1.6, 1.6, 0.3), m["stone"], col=col)
    box("Gantry_Beam", (0, -1.0, 8.0), (15.5, 1.0, 1.6), m["timber_dark"], col=col)
    box("Gantry_Banner", (0, -1.55, 7.8), (13.8, 0.18, 2.4), m["banner"], col=col)
    text_mesh("Gantry_Text", "START  ·  FINISH", (0, -1.66, 7.8), 1.1, m["cream"],
              rot=(math.radians(90), 0, math.radians(180)), col=col)
    for i in range(16):
        box("Gantry_Check_%02d" % i, (-6.9 + i * 0.92, -1.68, 6.55), (0.44, 0.06, 0.35),
            m["white"] if i % 2 == 0 else m["black"], col=col)

    for i, y in enumerate(range(-34, 39, 8)):
        cylinder("Flag_Pole_%02d" % i, (8.9, y, 3.2), 0.06, 6.0, m["iron"], vertices=8, col=col)
        box("Flag_%02d" % i, (8.9, y + 0.75, 5.2), (0.05, 1.5, 0.9),
            m["banner"] if i % 2 == 0 else m["brass"], col=col)

    box("Paddock_Marshal_Hut", (-10.5, -34, 1.3), (2.4, 3.0, 2.6), m["timber"], col=col)
    roof("Paddock_Marshal_Roof", (-10.5, -34, 2.75), (3.2, 3.8, 1.1), m["roof"], col=col)
    box("Paddock_Marshal_Window", (-11.75, -34, 1.7), (0.08, 1.1, 0.8), m["glass"], col=col)
    box("Paddock_Marshal_Door", (-10.5, -35.55, 1.0), (0.9, 0.08, 2.0), m["timber_dark"], col=col)

    for i in range(8):
        cylinder("Hay_Bale_%02d" % i, (6.9, -38 + i * 2.1, 0.55), 0.55, 1.2, m["hay"],
                 rot=(0, math.radians(90), 0), vertices=12, col=col)
    for i in range(6):
        bx = 10.4 + (i % 2) * 0.9
        by = 30 + (i // 2) * 1.1
        cylinder("Barrel_%02d" % i, (bx, by, 0.55), 0.38, 1.1, m["timber"], vertices=12, col=col)
        cylinder("Barrel_Band_%02d" % i, (bx, by, 0.55), 0.39, 0.12, m["iron"], vertices=12, col=col)
    for i in range(5):
        box("Crate_%02d" % i, (6.5, 34 + i * 1.3, 0.5), (0.9, 0.9, 1.0), m["timber"],
            rot=(0, 0, 0.1 * i), col=col)

    for i, y in enumerate(range(-40, 45, 16)):
        cylinder("Telegraph_Pole_%02d" % i, (-23, y, 4.0), 0.16, 8.0, m["timber_dark"],
                 vertices=8, col=col)
        box("Telegraph_Cross_%02d" % i, (-23, y, 7.2), (0.9, 0.12, 0.12), m["timber"], col=col)

    for y in (-44, 44):
        box("Paddock_Wall_%d" % y, (0, y, 1.0), (48, 0.6, 2.0), m["stone"], col=col)
        box("Paddock_Wall_Cap_%d" % y, (0, y, 2.05), (48.4, 0.8, 0.18), m["stone_warm"], col=col)
    for y in (-40, 40):
        box("Paddock_Hedge_%d" % y, (-2, y * 0.92, 0.5), (26, 1.2, 1.0), m["green"], col=col)

    export("Livonian_Paddock", col)


def build_village():
    reset()
    m = mats()
    col = collection("Livonian_Village")
    box("Village_Ground", (0, 0, -0.10), (82, 62, 0.14), m["grass"], col=col)
    box("Village_Road", (0, 0, 0.02), (6.0, 62, 0.07), m["cobble"], col=col)
    box("Village_CrossRoad", (0, 2, 0.025), (82, 5.5, 0.07), m["cobble"], col=col)

    houses = [
        (-24, -16, 12, 9, 3.6, 1.0),
        (-8, -18, 10, 8, 3.2, 0.9),
        (12, -17, 14, 9, 4.0, 1.1),
        (28, -12, 10, 8, 3.4, 1.0),
        (-28, 14, 11, 8, 3.5, 0.95),
        (-10, 18, 13, 9, 4.2, 1.15),
        (10, 16, 10, 8, 3.2, 0.9),
        (27, 15, 12, 9, 3.8, 1.05),
    ]
    for idx, (x, y, sx, sy, h, scale) in enumerate(houses):
        base_h = h * 0.55
        box("House_%02d_Base" % idx, (x, y, base_h * 0.5), (sx, sy, base_h), m["stone_warm"], col=col)
        box("House_%02d_Upper" % idx, (x, y, base_h + (h - base_h) * 0.5),
            (sx * 0.98, sy * 0.98, h - base_h), m["plaster"], col=col)
        roof("House_%02d_Roof" % idx, (x, y, h), (sx * 1.15, sy * 1.1, h * 0.72), m["roof"], col=col)
        for j in range(3):
            wy = y - sy * 0.34 + j * sy * 0.34
            box("House_%02d_Window_%d" % (idx, j), (x - sx * 0.51, wy, h * 0.66),
                (0.10, 0.85, 0.9), m["glass"], col=col)
            box("House_%02d_Frame_%d" % (idx, j), (x - sx * 0.54, wy, h * 0.66),
                (0.05, 1.0, 1.05), m["timber_dark"], col=col)
        box("House_%02d_Door" % idx, (x + sx * 0.15, y - sy * 0.51, 1.05),
            (1.1, 0.10, 2.1), m["timber_dark"], col=col)
        box("House_%02d_Chimney" % idx, (x + sx * 0.28, y + sy * 0.22, h + 1.2),
            (0.7, 0.7, 2.0), m["stone"], col=col)
        # half-timbering on the long wall
        for j in range(4):
            box("House_%02d_Timber_%d" % (idx, j), (x - sx * 0.50, y - sy * 0.45 + j * sy * 0.30, h * 0.55),
                (0.12, 0.18, h * 0.45), m["timber"], col=col)
        box("House_%02d_TimberRail" % idx, (x - sx * 0.50, y, h * 0.55),
            (0.12, sy * 0.96, 0.18), m["timber"], col=col)

    # church
    cx, cy = 36, -30
    box("Church_Nave", (cx, cy, 3.2), (10, 18, 6.4), m["stone_warm"], col=col)
    roof("Church_Roof", (cx, cy, 6.4), (12, 20, 6.0), m["slate"], col=col)
    box("Church_Tower", (cx, cy - 11, 8.0), (5.2, 5.2, 16.0), m["stone_warm"], col=col)
    roof("Church_Spire", (cx, cy - 11, 16.0), (6.2, 6.2, 8.0), m["slate"], col=col)
    cylinder("Church_Cross_V", (cx, cy - 11, 25.0), 0.10, 2.2, m["brass"], vertices=8, col=col)
    cylinder("Church_Cross_H", (cx, cy - 11, 25.2), 0.10, 1.2, m["brass"],
             rot=(0, math.radians(90), 0), vertices=8, col=col)
    for j in range(4):
        box("Church_Window_%d" % j, (cx - 5.05, cy - 6 + j * 4, 4.2),
            (0.10, 1.1, 2.2), m["glass"], col=col)
    box("Church_Door", (cx, cy - 12.6, 1.8), (2.0, 0.15, 3.6), m["timber_dark"], col=col)

    # windmill
    wx, wy = -38, 16
    cylinder("Windmill_Base", (wx, wy, 2.5), 4.2, 5.0, m["stone_warm"], vertices=8, col=col)
    cylinder("Windmill_Body", (wx, wy, 6.8), 3.2, 4.0, m["timber"], vertices=8, col=col)
    roof("Windmill_Cap", (wx, wy, 9.0), (6.8, 6.8, 4.0), m["roof"], col=col)
    cylinder("Windmill_Hub", (wx, wy - 3.5, 8.2), 0.35, 1.0, m["iron"],
             rot=(math.radians(90), 0, 0), vertices=10, col=col)
    for k in range(4):
        ang = math.radians(45 + k * 90)
        bx = wx + math.cos(ang) * 2.8
        bz = 8.2 + math.sin(ang) * 2.8
        box("Windmill_Blade_%d" % k, (bx, wy - 3.9, bz), (0.55, 0.12, 5.6), m["timber"],
            rot=(0, ang + math.radians(90), 0), col=col)

    # well, carts, hay, fences
    cylinder("Village_Well_Ring", (4, -2, 0.6), 1.1, 1.2, m["stone"], vertices=12, col=col)
    cylinder("Village_Well_Roof", (4, -2, 3.2), 1.6, 0.2, m["roof"], vertices=8, col=col)
    box("Village_Well_Post_L", (2.8, -2, 1.8), (0.15, 0.15, 2.4), m["timber"], col=col)
    box("Village_Well_Post_R", (5.2, -2, 1.8), (0.15, 0.15, 2.4), m["timber"], col=col)

    for i in range(10):
        x = -34 + i * 7.5
        box("Village_Fence_Post_%d" % i, (x, 28, 0.6), (0.18, 0.18, 1.2), m["timber"], col=col)
    box("Village_Fence_Rail", (0, 28, 0.95), (74, 0.12, 0.14), m["timber"], col=col)

    for i in range(6):
        cylinder("Village_Hay_%d" % i, (-24 + i * 5, 30 + (i % 2) * 2, 0.8), 0.8, 1.5, m["hay"],
                 rot=(0, math.radians(90), 0), vertices=12, col=col)

    # low-poly conifers around the village edge
    for i in range(22):
        angle = i * 2.39996
        radius = 34 + (i % 5) * 4
        x = math.cos(angle) * radius
        y = math.sin(angle) * radius * 0.7
        if abs(x) < 10 and abs(y) < 10:
            continue
        box("Village_Tree_Trunk_%02d" % i, (x, y, 1.4), (0.35, 0.35, 2.8), m["timber_dark"], col=col)
        cylinder("Village_Tree_Crown_%02d" % i, (x, y, 4.2), 1.8, 4.2, m["green"],
                 vertices=7, col=col)

    export("Livonian_Village", col)


def build_manor():
    reset()
    m = mats()
    col = collection("Livonian_Manor")
    box("Manor_Ground", (0, 0, -0.12), (70, 56, 0.16), m["grass"], col=col)
    box("Manor_Terrace", (0, 0, 0.12), (46, 28, 0.3), m["stone"], col=col)

    box("Manor_Main", (0, 0, 5.0), (28, 16, 10.0), m["stone_warm"], col=col)
    box("Manor_Wing_L", (-20, 0, 4.0), (12, 14, 8.0), m["stone_warm"], col=col)
    box("Manor_Wing_R", (20, 0, 4.0), (12, 14, 8.0), m["stone_warm"], col=col)
    roof("Manor_Roof", (0, 0, 10.0), (30, 18, 7.0), m["slate"], col=col)
    roof("Manor_Roof_L", (-20, 0, 8.0), (13.5, 15.5, 5.5), m["slate"], col=col)
    roof("Manor_Roof_R", (20, 0, 8.0), (13.5, 15.5, 5.5), m["slate"], col=col)

    # central tower
    box("Manor_Tower", (0, 1, 13.0), (8, 8, 16.0), m["stone_warm"], col=col)
    roof("Manor_Tower_Roof", (0, 1, 21.0), (9.5, 9.5, 8.0), m["slate"], col=col)
    cylinder("Manor_Flagpole", (0, 1, 27.0), 0.08, 4.0, m["iron"], vertices=8, col=col)
    box("Manor_Flag", (0.75, 1, 28.3), (1.5, 0.05, 1.0), m["banner"], col=col)

    # windows: 3 rows across the front
    for row in range(3):
        z = 2.8 + row * 2.6
        for i in range(6):
            x = -11.5 + i * 4.6
            box("Manor_Window_%d_%d" % (row, i), (x, -8.08, z), (1.2, 0.10, 1.6), m["glass"], col=col)
            box("Manor_Frame_%d_%d" % (row, i), (x, -8.14, z), (1.5, 0.05, 1.9), m["timber_dark"], col=col)
    for wx in (-20, 20):
        for i in range(2):
            box("Manor_Wing_Window_%d_%d" % (wx, i), (wx, -7.05, 3.2 + i * 2.6),
                (1.1, 0.10, 1.5), m["glass"], col=col)

    box("Manor_Door", (0, -8.2, 1.9), (3.2, 0.16, 3.8), m["timber_dark"], col=col)
    box("Manor_Portico", (0, -9.6, 2.6), (7.0, 3.0, 0.4), m["stone"], col=col)
    for x in (-3.0, 3.0):
        box("Manor_Portico_Column_%d" % x, (x, -10.8, 1.6), (0.6, 0.6, 3.2), m["stone_warm"], col=col)

    # gate and wall
    for i in range(13):
        x = -30 + i * 5
        if abs(x) < 5:
            continue
        box("Manor_Wall_%d" % i, (x, -20, 1.1), (4.2, 0.7, 2.2), m["stone"], col=col)
    for x in (-6, 6):
        box("Manor_Gate_Pillar_%d" % x, (x, -20, 2.2), (1.6, 1.6, 4.4), m["stone_warm"], col=col)
        cylinder("Manor_Gate_Lamp_%d" % x, (x, -20, 4.8), 0.28, 0.7, m["brass"], vertices=8, col=col)

    # garden hedges and fountain
    for i in range(6):
        box("Manor_Hedge_%d" % i, (-15 + i * 6, -14, 0.75), (3.6, 1.0, 1.5), m["green"], col=col)
    cylinder("Manor_Fountain", (0, -14, 0.7), 3.0, 0.8, m["stone"], vertices=16, col=col)
    cylinder("Manor_Fountain_Water", (0, -14, 1.12), 2.5, 0.12, m["glass"], vertices=16, col=col)
    cylinder("Manor_Fountain_Pedestal", (0, -14, 1.6), 0.5, 1.2, m["stone_warm"], vertices=10, col=col)

    # side outbuildings
    for x, y in ((-28, 16), (28, 16)):
        box("Manor_Outbuilding_%d" % x, (x, y, 2.4), (8, 6, 4.8), m["stone_warm"], col=col)
        roof("Manor_Outbuilding_Roof_%d" % x, (x, y, 4.8), (9.5, 7.2, 3.2), m["roof"], col=col)

    export("Livonian_Manor", col)


def build_marshal_post():
    reset()
    m = mats()
    col = collection("Livonian_MarshalPost")
    box("Marshal_Pad", (0, 0, -0.06), (12, 10, 0.12), m["gravel"], col=col)
    box("Marshal_Hut_Base", (0, 0, 1.2), (3.2, 3.0, 2.4), m["timber"], col=col)
    roof("Marshal_Hut_Roof", (0, 0, 2.4), (4.2, 3.8, 1.3), m["roof"], col=col)
    box("Marshal_Hut_Window", (-1.66, 0.2, 1.6), (0.08, 1.0, 0.75), m["glass"], col=col)
    box("Marshal_Hut_Door", (0, -1.56, 1.0), (0.9, 0.08, 2.0), m["timber_dark"], col=col)
    box("Marshal_Table", (0.9, 0.6, 0.8), (1.1, 0.8, 0.10), m["timber"], col=col)
    box("Marshal_Chair", (0.9, 1.3, 0.55), (0.5, 0.5, 1.0), m["timber"], col=col)
    cylinder("Marshal_Flagpole", (-4.5, -2.5, 3.0), 0.08, 6.0, m["iron"], vertices=8, col=col)
    box("Marshal_Flag", (-3.7, -2.5, 5.0), (1.5, 0.05, 0.9), m["banner"], col=col)
    for i in range(4):
        cylinder("Marshal_Hay_%d" % i, (3.5, -3.0 + i * 1.6, 0.55), 0.55, 1.2, m["hay"],
                 rot=(0, math.radians(90), 0), vertices=12, col=col)
    cylinder("Marshal_Fire_Barrel", (-3.5, 1.8, 0.6), 0.45, 1.2, m["iron"], vertices=12, col=col)
    box("Marshal_Sign", (-4.8, 0.0, 2.2), (0.10, 2.4, 0.9), m["cream"], col=col)
    box("Marshal_Sign_Red", (-4.86, 0.0, 2.2), (0.03, 2.1, 0.18), m["banner"], col=col)
    for i in range(6):
        x = -5.0 + i * 2.0
        box("Marshal_Fence_Post_%d" % i, (x, 4.4, 0.6), (0.16, 0.16, 1.2), m["timber"], col=col)
    box("Marshal_Fence_Rail", (0, 4.4, 0.95), (11.0, 0.12, 0.14), m["timber"], col=col)
    export("Livonian_MarshalPost", col)


build_paddock()
build_village()
build_manor()
build_marshal_post()
print("ALL LIVONIAN ASSETS DONE")
