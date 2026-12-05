import bpy
import bmesh
import math
from mathutils import Vector, Matrix, Euler, Quaternion, geometry

# ---------------------------------------------------------------------------
# UTILITIES
# ---------------------------------------------------------------------------

def assign_uv(mesh, scale=1.0):
    """Assign simple planar UVs per polygon based on dominant axis of normal."""
    mesh.update()
    uv_layer = mesh.uv_layers.new(name="UVMap")
    uv_data = uv_layer.data
    # Iterate polygons; for each, use its loop indices to set UVs per loop
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        # dominant axis determines which two coords form UV
        use_xy = (az >= ax and az >= ay)
        use_yz = (ax >= ay and not use_xy)
        # use_xz otherwise
        for li in poly.loop_indices:
            vert_idx = mesh.loops[li].vertex_index
            v = mesh.vertices[vert_idx].co
            if use_xy:
                uv_data[li].uv = (v.x * scale, v.y * scale)
            elif use_yz:
                uv_data[li].uv = (v.y * scale, v.z * scale)
            else:
                uv_data[li].uv = (v.x * scale, v.z * scale)


def new_object(name, mesh, mat_name=None, smooth=True):
    """Link a mesh object into the active collection with optional material."""
    me = bpy.data.meshes.new(name + "_Mesh")
    mesh.to_mesh(me)
    me.name = name + "_Mesh"
    # Recalc normals & smooth
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    # Apply UV
    me.update()
    assign_uv(me, scale=1.0)
    me.update()
    obj = bpy.data.objects.new(name, me)
    # Link to collection; use the first collection if none specified
    bpy.context.collection.objects.link(obj)
    if mat_name:
        if isinstance(mat_name, bpy.types.Material):
            mat = mat_name
        else:
            mat = bpy.data.materials.get(mat_name)
        if mat:
            # ensure material slot
            if obj.data.materials:
                obj.data.materials[0] = mat
            else:
                obj.data.materials.append(mat)
    return obj


def add_material(name, base_color, metallic=0.0, roughness=0.5, emission=None, emission_strength=0.0, alpha=1.0, subsurface=0.0, subs_radius=(1.0, 0.5, 0.3)):
    """Create or retrieve a Principled BSDF material."""
    mat_data = bpy.data.materials.get(name)
    if mat_data is None:
        mat_data = bpy.data.materials.new(name)
    mat_data.use_nodes = True
    nodes = mat_data.node_tree.nodes
    output_node = None
    bsdf_node = None
    for n in nodes:
        if n.type == 'OUTPUT_MATERIAL':
            output_node = n
        if n.type == 'PRINCIPLED_BSDF':
            bsdf_node = n
    if bsdf_node is None:
        bsdf_node = nodes.get('Principled BSDF')
        if bsdf_node is None:
            bsdf_node = nodes.new('Principled BSDF')
    # Base color
    bsdf_node.inputs['Base Color'].default_value = (*base_color, alpha)
    # Metallic / Roughness
    bsdf_node.inputs['Metallic'].default_value = metallic
    bsdf_node.inputs['Roughness'].default_value = roughness
    # Alpha
    bsdf_node.inputs['Alpha'].default_value = alpha
    # Emission
    if emission is not None:
        for n in nodes:
            if n.type == 'Emission Color':
                n.default_value = (*emission, 1.0)
                break
        for n in nodes:
            if n.type == 'Emission Strength':
                n.default_value = emission_strength
                break
    # Subsurface (skin)
    if subsurface > 0 and 'Skin' in name:
        bsdf_node.inputs['Subsurface Weight'].default_value = subsurface
        # subsurface radius: input may be RGB tuple or separate X/Y/Z inputs
        sr = subs_radius
        # Try the main Subsurface Radius input first
        if bsdf_node.inputs.get('Subsurface Radius'):
            bsdf_node.inputs['Subsurface Radius'].default_value = sr
        # Also set X/Y/Z if present
        for i, name_in in enumerate(['Subsurface Radius X', 'Subsurface Radius Y', 'Subsurface Radius Z']):
            if bsdf_node.inputs.get(name_in):
                try:
                    bsdf_node.inputs[name_in].default_value = sr[i] if i < len(sr) else sr[0]
                except:
                    pass
    mat_data.name = name
    return mat_data


def set_mat(obj, mat_name):
    """Assign material to object, clearing existing."""
    if obj.data.materials:
        obj.data.materials.clear()
    obj.data.materials.append(bpy.data.materials[mat_name])


# ---------------------------------------------------------------------------
# PRIMITIVES – bmesh based, no operator dependency for speed/safety
# ---------------------------------------------------------------------------

def make_box(center, size, mat_name=None, rotation=(0,0,0), bevel=0.0, smooth=False):
    """Create a box via bmesh cube, scale, optional bevel, apply UV + mat."""
    bm = bmesh.new()
    # create a unit cube centered at origin with edge=1
    bmesh.ops.create_cube(bm, size=1.0)
    # scale to final size
    sx, sy, sz = size
    bmesh.ops.scale(bm, vec=Vector((sx, sy, sz)), verts=bm.verts)
    # bevel edges if requested
    if bevel > 0:
        # bevel all edges with proportional offset
        bevel_width = min(bevel, 0.3 * min(size))
        bmesh.ops.bevel(bm, geom=[e for e in bm.edges], offset=bevel_width, segments=2, affect='EDGES')
    # Recalc normals
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # rotate
    rot_mat = Euler(rotation).to_matrix()
    bmesh.ops.transform(bm, matrix=rot_mat, verts=bm.verts)
    # translate to center
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    # create object
    obj = new_object("Box_tmp", bm, mat_name, smooth=smooth)
    return obj


def make_cylinder(radius, depth, mat_name=None, rotation=(0,0,0), vertices=32, smooth=True, bevel=0.0):
    """Create cylinder via bmesh create_cone; caps at both ends."""
    bm = bmesh.new()
    # create_cone: radius1=radius, radius2=radius, depth=depth, segments=vertices, cap_ends=True
    bmesh.ops.create_cone(bm, cap_ends=True, segments=vertices, radius1=radius, radius2=radius, depth=depth, calc_uvs=False)
    # optional bevel at top/bottom rings
    if bevel > 0 and depth > bevel*2:
        try:
            vert_edges = [e for e in bm.edges if e.is_vertical]
            if vert_edges:
                bmesh.ops.bevel(bm, geom=vert_edges, offset=bevel, segments=2, affect='EDGES')
        except Exception:
            pass
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    rot_mat = Euler(rotation).to_matrix()
    bmesh.ops.transform(bm, matrix=rot_mat, verts=bm.verts)
    # translate so base at origin +z? Actually we'll translate in new_object based on intended position; here keep at origin
    obj = new_object("Cyl_tmp", bm, mat_name, smooth=smooth)
    return obj


def make_sphere(radius, mat_name=None, location=(0,0,0), smooth=True):
    """Create sphere via bmesh create_uvsphere."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=48, v_segments=24, radius=radius)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # translate to location
    bmesh.ops.translate(bm, vec=Vector(location), verts=bm.verts)
    obj = new_object("Sph_tmp", bm, mat_name, smooth=smooth)
    return obj


def make_torus(major_radius, minor_radius, mat_name=None, rotation=(0,0,0), smooth=True, major_segments=32, minor_segments=12):
    """Create torus primitive via object-mode operator (bmesh create_torus unavailable in 5.2)."""
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.mesh.primitive_torus_add(major_radius=major_radius, minor_radius=minor_radius,
        major_segments=major_segments, minor_segments=minor_segments,
        rotation=rotation, location=(0,0,0))
    obj = bpy.context.active_object
    obj.name = "Torus_tmp"
    if mat_name:
        if isinstance(mat_name, bpy.types.Material):
            mat = mat_name
        else:
            mat = bpy.data.materials.get(mat_name)
        if mat:
            if obj.data.materials:
                obj.data.materials[0] = mat
            else:
                obj.data.materials.append(mat)
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
    return obj


def make_loft(rings, mat_name=None, sides=32, smooth=True):
    """rings: list of (z, width, depth, y_offset) - each ring builds a cross-section ellipse.
    Returns object. Uses manual face construction."""
    verts = []
    faces = []
    for i, (z, width, depth, y_off) in enumerate(rings):
        for j in range(sides):
            ang = 2.0 * math.pi * j / sides
            x = width * math.cos(ang)
            w = depth * math.sin(ang)  # depth as "height" of ellipse at this z
            y = y_off
            verts.append((x, y, z))
    # build quad faces between rings
    for i in range(len(rings) - 1):
        for j in range(sides):
            k = (j + 1) % sides
            a = i * sides + j
            b = i * sides + k
            c = (i + 1) * sides + k
            d = (i + 1) * sides + j
            faces.append((a, b, c, d))
    # close bottom and top caps
    bottom = tuple(range(sides - 1, -1, -1))
    top = tuple(range((len(rings) - 1) * sides, (len(rings) - 1) * sides + sides))
    faces.append(bottom)
    faces.append(top)
    # create mesh
    mesh = bpy.data.meshes.new("Loft_Mesh")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("Loft_OBJ", mesh)
    bpy.context.collection.objects.link(obj)
    if mat_name:
        if isinstance(mat_name, bpy.types.Material):
            mat = mat_name
        else:
            mat = bpy.data.materials.get(mat_name)
        if mat:
            obj.data.materials.append(mat)
    # UV
    assign_uv(mesh, scale=1.0)
    return obj


def make_tube(start, end, radii, mat_name=None, sides=24, smooth=True, bevel=0.0):
    """Tube between two 3D points, radii list length = sides+1 or fewer (repeated).
    start, end: Vector positions."""
    start = Vector(start)
    end = Vector(end)
    direction = end - start
    length = direction.length
    if length < 0.001:
        return None
    num_segs = max(2, len(radii) - 1 if isinstance(radii, list) else sides)
    # Build vertices ring by ring
    verts = []
    faces = []
    for i in range(num_segs + 1):
        t = i / num_segs
        p = start + direction * (t * length)
        # radius at this segment
        if isinstance(radii, list) and i < len(radii):
            r = radii[i]
        else:
            r = radii  # constant
        # compute orthogonal basis
        up = Vector((0, 1, 0)) if abs(direction.y) < 0.9 else Vector((1, 0, 0))
        right = direction.cross(up).normalized()
        vup = right.cross(direction).normalized()
        for j in range(sides):
            ang = 2.0 * math.pi * j / sides
            cx = p + right * (r * math.cos(ang)) + vup * (r * math.sin(ang))
            verts.append(cx)
    # faces between segments
    for i in range(num_segs):
        base_i = i * sides
        base_next = (i + 1) * sides
        for j in range(sides):
            j_next = (j + 1) % sides
            a = base_i + j
            b = base_i + j_next
            c = base_next + j_next
            d = base_next + j
            faces.append((a, b, c, d))
    mesh = bpy.data.meshes.new("Tube_Mesh")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("Tube_OBJ", mesh)
    bpy.context.collection.objects.link(obj)
    if mat_name:
        if isinstance(mat_name, bpy.types.Material):
            mat = mat_name
        else:
            mat = bpy.data.materials.get(mat_name)
        if mat:
            obj.data.materials.append(mat)
    assign_uv(mesh, scale=1.0)
    return obj


# ---------------------------------------------------------------------------
# REALISTIC HUMAN HEAD WITH ANATOMICAL DEFORMATION
# ---------------------------------------------------------------------------

def make_anatomical_head(prefix, skin_mat, z_base=0.0):
    """Build a head with jaw taper, cranial vault, brow, nose base, cheekbones.
    Returns the head object (single mesh). Additional features (nose, eyes, ears) appended as separate objects.
    Uses bmesh vertex deformation + half-dome hair approach.
    """
    # 1. UV sphere base
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=64, v_segments=32, radius=0.115)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    
    # 2. Deform vertices anatomically
    for v in bm.verts:
        x, y, z = v.co
        # Jaw taper: lower half narrows toward chin
        if z < 0:
            factor = min(1.0, (-z) / 0.14)  # normalized to head radius
            # narrow x and y
            v.co.x = x * (1.0 - 0.22 * factor)
            v.co.y = y * (1.0 - 0.15 * factor)
            # slight forward chin projection
            v.co.z = z * 1.03 + 0.02 * factor
        # Cranium: flatten back slightly for back-of-head
        r_xy = math.sqrt(x*x + y*y)
        if r_xy < 0.08 and z > 0.1:
            # flatten back by reducing y magnitude
            v.co.y = y * 0.96
        # Brow ridge: upper front area protrude
        if z > 0.25 and abs(x) < 0.08 and y > -0.04:
            v.co.x = x + 0.05 * (1 if x > 0 else -1)  # lateral push
            v.co.z = z + 0.03
        # Cheek hollow: mid-face
        if 0.05 < r_xy < 0.12 and -0.08 < z < 0.05:
            v.co.z = z - 0.015
    
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # translate: head center at origin, y-up, we'll position later
    bmesh.ops.translate(bm, vec=Vector((0, 0, z_base)), verts=bm.verts)
    
    # create object
    head_name = "Head_tmp"
    me = bpy.data.meshes.new(head_name + "_Mesh")
    bm.to_mesh(me)
    me.name = head_name + "_Mesh"
    # smooth shading + auto smooth
    for p in me.polygons:
        p.use_smooth = True
    me.update()
    obj = bpy.data.objects.new(head_name, me)
    bpy.context.collection.objects.link(obj)
    # assign skin material
    if skin_mat:
        if obj.data.materials:
            obj.data.materials[0] = skin_mat
        else:
            obj.data.materials.append(skin_mat)
    # UV
    assign_uv(me, scale=1.0)
    # set name prefix
    obj.name = prefix + "_Head"
    return obj


def add_head_features(prefix, skin_mat, head_obj, hair_mat=None, cap_mat=None):
    """Add nose, eyes, ears to the head. Returns list of feature objects."""
    added = []
    
    # Nose: bridge + tip + alae (simple tube + spheres)
    # Nose bridge from forehead down
    nose_bridge = make_tube((0, 0.02, 0.18), (0, -0.06, 0.12), 
                            [0.02, 0.015, 0.01], 
                            skin_mat, sides=12)
    if nose_bridge: added.append(nose_bridge)
    
    # Nose tip sphere
    nose_tip = make_sphere(0.012, skin_mat, (0, -0.06, 0.12))
    nose_tip.name = prefix + "_NoseTip"
    added.append(nose_tip)
    
    # Alae (nostrils) - two small flattened spheres at base
    for sx in (-1, 1):
        ala = make_sphere(0.008, skin_mat, (sx * 0.01, -0.06, 0.12))
        ala.name = prefix + "_Nostril_" + ("L" if sx < 0 else "R")
        added.append(ala)
    
    # Eyes (pair)
    eye_offset = 0.055
    for sx in (-1, 1):
        # Sclera (white) - use separate white material
        sclera = make_sphere(0.018, skin_mat, (sx * eye_offset, -0.03, 0.15))
        sclera.name = prefix + "_EyeWhite_" + ("L" if sx < 0 else "R")
        # Iris
        iris = make_sphere(0.006, skin_mat, (sx * eye_offset, -0.03, 0.155))
        iris.name = prefix + "_Iris_" + ("L" if sx < 0 else "R")
        # Pupil
        pupil = make_sphere(0.0025, skin_mat, (sx * eye_offset, -0.03, 0.157))
        pupil.name = prefix + "_Pupil_" + ("L" if sx < 0 else "R")
        for ob in [sclera, iris, pupil]:
            added.append(ob)
    
    # Ears (simplified): small spheres at head side, slightly flattened
    for sx in (-1, 1):
        ear = make_sphere(0.014, skin_mat, (sx * 0.07, 0.02, 0.85))
        ear.name = prefix + "_Ear_" + ("L" if sx < 0 else "R")
        added.append(ear)
    
    if hair_mat is None:
        hair_mat = skin_mat
    if cap_mat is None:
        cap_mat = skin_mat
    
    # Hair: half-dome covering back and top of head (y > 0 and z above some threshold)
    # We'll create a dome by taking a sphere and deleting front vertices (y < 0)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=48, v_segments=24, radius=0.115)
    # Delete vertices where y < 0.03 (front face), leaving back/crown
    verts_to_remove = [v for v in bm.verts if v.co.y < 0.03]
    for v in verts_to_remove:
        bm.verts.remove(v)
    # Also remove faces referencing removed verts
    faces_to_remove = [f for f in bm.faces if any(v in verts_to_remove for v in f.verts)]
    for f in faces_to_remove:
        bm.faces.remove(f)
    # Smooth remaining
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # Translate atop head
    bmesh.ops.translate(bm, vec=Vector((0, 0.05, 0.95)), verts=bm.verts)
    
    hair_name = prefix + "_Hair"
    me = bpy.data.meshes.new(hair_name + "_Mesh")
    bm.to_mesh(me)
    me.name = hair_name + "_Mesh"
    for p in me.polygons:
        p.use_smooth = True
    me.update()
    hair_obj = bpy.data.objects.new(hair_name, me)
    bpy.context.collection.objects.link(hair_obj)
    if hair_mat:
        if hair_obj.data.materials:
            hair_obj.data.materials[0] = hair_mat
        else:
            hair_obj.data.materials.append(hair_mat)
    assign_uv(me, scale=1.0)
    hair_obj.name = hair_name
    added.append(hair_obj)
    
    # Flat cap: hemisphere on top + brim band
    # Cap dome
    cap_dome = make_sphere(0.06, cap_mat, (0, 0.02, 1.1))
    cap_dome.name = prefix + "_CapDome"
    added.append(cap_dome)
    # Brim band: torus flattened
    cap_brim = make_torus(major_radius=0.08, minor_radius=0.025, mat_name=cap_mat, rotation=(1.57, 0, 0))
    cap_brim.name = prefix + "_CapBrim"
    added.append(cap_brim)
    # Badge placeholder cube
    badge = make_box((0, 0, 1.15), (0.018, 0.012, 0.008), mat_name=cap_mat, bevel=0.0, smooth=False)
    badge.name = prefix + "_CapBadge"
    added.append(badge)
    
    return added


def build_figure(prefix, skin_color=(0.6, 0.4, 0.35), coat_color=(0.15, 0.12, 0.1), hat_color=(0.08, 0.04, 0.02)):
    """Complete figure build: head + features + body + clothing.
    Returns the root figure object (joined mesh) with all parts parented/linked."""
    
    # Create materials
    skin = add_material(prefix + "_Skin", skin_color, metallic=0.0, roughness=0.93,
                        subsurface=0.32, subs_radius=(1.05, 0.4, 0.24))
    # Clothing materials
    add_material(prefix + "_TorsoMat", coat_color, metallic=0.0, roughness=0.78)
    add_material(prefix + "_CoatMat", coat_color, metallic=0.0, roughness=0.78)
    add_material(prefix + "_CoatFrontMat", coat_color, metallic=0.0, roughness=0.78)
    add_material(prefix + "_SleeveMat", coat_color, metallic=0.0, roughness=0.78)
    add_material(prefix + "_TrousersMat", (0.05, 0.05, 0.06), metallic=0.0, roughness=0.88)
    add_material(prefix + "_BootMat", (0.04, 0.04, 0.04), metallic=0.0, roughness=0.90)
    # Hair & cap
    hair_color = (0.12, 0.07, 0.04)
    cap_color = (0.08, 0.04, 0.02)
    hair_mat = add_material(prefix + "_HairMat", hair_color, metallic=0.0, roughness=0.95)
    cap_mat = add_material(prefix + "_CapMat", cap_color, metallic=0.0, roughness=0.95)
    
    # 1. Head
    head = make_anatomical_head(prefix, skin)
    
    # 2. Head features (nose, eyes, ears, hair, cap)
    features = add_head_features(prefix, skin, head, hair_mat=hair_mat, cap_mat=cap_mat)
    
    # 3. Body: simplified torso as box with bevel, under clothing
    torso = make_box((0, -0.2, 0.0), (0.38, 1.2, 0.22), mat_name=prefix + "_TorsoMat", 
                     rotation=(0,0,0), bevel=0.02, smooth=False)
    torso.name = prefix + "_Torso"
    
    # 4. Coat / jacket: long coat via lofted front/back panels + sleeves
    # Coat back: loft from waist to neck, width 0.45m across shoulders
    coat_rings = [
        (0.0, 0.48, 0.28, 0.0),    # waist
        (0.3, 0.45, 0.25, 0.01),   # chest
        (0.6, 0.42, 0.22, 0.02),   # upper torso
        (0.9, 0.38, 0.18, 0.03),   # neck
        (1.15, 0.30, 0.12, 0.05),  # head level
    ]
    coat_back = make_loft(coat_rings, mat_name=prefix + "_CoatMat", sides=24, smooth=True)
    coat_back.name = prefix + "_CoatBack"
    
    # Coat front narrower
    front_rings = [
        (0.0, 0.42, 0.22, 0.0),
        (0.3, 0.40, 0.18, -0.01),
        (0.6, 0.36, 0.14, 0.0),
        (0.9, 0.32, 0.10, 0.01),
        (1.15, 0.25, 0.06, 0.02),
    ]
    coat_front = make_loft(front_rings, mat_name=prefix + "_CoatFrontMat", sides=24, smooth=True)
    coat_front.name = prefix + "_CoatFront"
    
    # Sleeves: two tubes from shoulder to wrist
    for side, sx in ((-1, -1), (1, 1)):
        shldr_y = 0.35
        wrist_y = -0.55
        sleeve = make_tube((sx * 0.22, shldr_y, 0.85), (sx * 0.18, wrist_y, 0.25),
                           [0.065, 0.052, 0.038],
                           mat_name=prefix + "_SleeveMat", sides=24)
        if sleeve:
            sleeve.name = prefix + "_Sleeve_" + ("L" if sx < 0 else "R")
            features.append(sleeve)
        # Cuff at end
        cuff = make_sphere(0.042, prefix + "_SleeveMat", (sx * 0.18, -0.58, 0.27))
        cuff.name = prefix + "_Cuff_" + ("L" if sx < 0 else "R")
        features.append(cuff)
    
    # 5. Trousers: box from waist to ankle
    trousers = make_box((0, -0.3, 0.0), (0.35, 1.76, 0.18), 
                        mat_name=prefix + "_TrousersMat", rotation=(0,0,0), bevel=0.015, smooth=False)
    trousers.name = prefix + "_Trousers"
    features.append(trousers)
    
    # 6. Boots: ankle-high, separate sole
    for side, sx in ((-1, -1), (1, 1)):
        boot = make_cylinder(radius=0.07, depth=0.22, mat_name=prefix + "_BootMat",
                             rotation=(0,0,0), vertices=16, smooth=True, bevel=0.01)
        boot.name = prefix + "_BootLeg_" + ("L" if sx < 0 else "R")
        features.append(boot)
        # sole
        sole = make_cylinder(radius=0.075, depth=0.035, mat_name=prefix + "_BootMat",
                             rotation=(90,0,0), vertices=16, smooth=True, bevel=0.0)
        sole.name = prefix + "_BootSole_" + ("L" if sx < 0 else "R")
        features.append(sole)
    
    # 7. Join all figure parts into one object (Unity likes one GameObject per figure)
    # Gather all created objects with prefix in name
    all_parts = [head] + features
    # Also include torso
    all_parts.append(torso)
    # Guard None returns
    all_parts = [p for p in all_parts if p is not None]
    
    # Select all, join
    bpy.ops.object.select_all(action='DESELECT')
    for ob in all_parts:
        ob.select_set(True)
    if all_parts:
        bpy.context.view_layer.objects.active = all_parts[0]
        bpy.ops.object.join()
        # resulting mesh gets name of active (first) object
        joined = bpy.context.object
        joined.name = prefix + "_Figure"
        # Apply smooth shade
        bpy.ops.object.shade_smooth()
        # Re-assign UVs
        assign_uv(joined.data, scale=1.0)
        # Apply correct scale so feet sit at z=0; ensure figure origin at feet
        # Figure's current location likely at (0,0,0) center of bounding; 
        # We'll offset during scene positioning (below).
        return joined
    
    return head  # fallback


# ---------------------------------------------------------------------------
# WORKSHOP ENVIRONMENT BUILDERS (bmesh-based)
# ---------------------------------------------------------------------------

def build_workshop_walls(length=30.0, height=7.5, width=18.0, mat_brick=None, mat_concrete=None, mat_steel=None, mat_amber=None):
    """Build workshop walls with brick, windows, concrete floor plate, steel beams (centered at origin)."""
    objects = []
    hx, hy = length / 2.0, width / 2.0

    # Floor slab (centered)
    floor = make_box((0.0, 0.0, 0.1), (length, width, 0.2), mat_concrete,
                     rotation=(0,0,0), bevel=0.0, smooth=False)
    floor.name = "Workshop_Floor"
    objects.append(floor)

    # Back wall (brick) at y = -hy
    wall = make_box((0.0, -hy + 0.6, height/2), (length, 1.2, height), mat_brick,
                    rotation=(0,0,0), bevel=0.0, smooth=False)
    wall.name = "Wall_Back"
    objects.append(wall)

    # Side walls (brick) at x = +/- hx
    for sx in (-1, 1):
        sw = make_box((sx*(hx - 0.6), 0.0, height/2), (1.2, width, height), mat_brick,
                      rotation=(0,0,0), bevel=0.0, smooth=False)
        sw.name = f"Wall_Side_{ 'L' if sx < 0 else 'R' }"
        objects.append(sw)

    # Front wall (brick) at y = +hy, with 4 window openings (frames)
    front = make_box((0.0, hy - 0.6, height/2), (length, 1.2, height), mat_brick,
                     rotation=(0,0,0), bevel=0.0, smooth=False)
    front.name = "Wall_Front"
    objects.append(front)

    # Windows in front wall
    win_w, win_h = 2.0, 2.6
    gap = 1.5
    total = 4 * win_w + 3 * gap
    start_x = -total / 2.0 + win_w / 2.0
    for i in range(4):
        wx = start_x + i * (win_w + gap)
        win_frame = make_box((wx, hy - 0.5, height/2), (win_w, 0.15, win_h), mat_steel,
                             rotation=(0,0,0), bevel=0.02, smooth=False)
        win_frame.name = f"Window_{i}"
        objects.append(win_frame)
        sill = make_box((wx, hy - 0.5, height/2 - win_h/2 - 0.1), (win_w, 0.2, 0.15), mat_concrete,
                        rotation=(0,0,0), bevel=0.0, smooth=False)
        sill.name = f"WindowSill_{i}"
        objects.append(sill)

    # Roof trusses (steel beams across width, 3 along length)
    for tx in (-hx + 4, 0.0, hx - 4):
        truss = make_box((tx, 0.0, height + 0.3), (0.3, width - 1.0, 0.3), mat_steel,
                         rotation=(0,0,0), bevel=0.05, smooth=False)
        truss.name = f"Truss_{int(tx)}"
        objects.append(truss)

    # Skylight glass panels (steel frames on roof)
    for sx in (-1, 1):
        skyl = make_box((sx * (hx/2), 0.0, height + 0.5), (hx - 4, 2.0, 0.15), mat_steel,
                        rotation=(0,0,0), bevel=0.0, smooth=False)
        skyl.name = f"Skylight_{ 'L' if sx < 0 else 'R' }"
        objects.append(skyl)

    # Hanging lamps (6 warm amber) along center aisle
    for i in range(6):
        lx = -hx + 3.0 + i * (length / 7.0)
        lamp = make_sphere(0.18, mat_amber, (lx, 0.0, height - 0.6))
        lamp.name = f"Lamp_{i}"
        objects.append(lamp)
        cable = make_cylinder(radius=0.012, depth=1.0, mat_name=None,
                              rotation=(1.57, 0, 0), vertices=8)
        cable.name = f"LampCable_{i}"
        cable.location = (lx, 0.0, height - 0.1)
        objects.append(cable)

    return objects


def build_engine_stand(prefix="EngineStand", mat_steel=None, mat_black=None, mat_cream=None):
    """Heavy engine assembly stand with block + column + cradle + engine placeholder."""
    objects = []
    # Base block
    base = make_box((0, 0, 0.35), (2.5, 1.8, 0.7), mat_black, rotation=(0,0,0), bevel=0.05, smooth=False)
    base.name = prefix + "_Base"
    objects.append(base)
    # Column
    col = make_cylinder(radius=0.25, depth=2.2, mat_name=mat_steel, vertices=16, 
                        rotation=(1.57, 0, 0))
    col.name = prefix + "_Column"
    objects.append(col)
    # Cradle arm horizontal
    arm = make_cylinder(radius=0.35, depth=1.1, mat_name=mat_steel, vertices=16, 
                        rotation=(0,0,0))
    arm.name = prefix + "_CradleArm"
    objects.append(arm)
    # Engine block placeholder (C24/55 approx 0.7x0.5x0.4m)
    eng = make_box((0, 0, 3.3), (0.7, 0.5, 0.4), mat_cream, rotation=(0,0,0), bevel=0.03, smooth=False)
    eng.name = prefix + "_EngineBlock"
    objects.append(eng)
    # Exhaust manifold curved pipe along rear
    exhu = make_tube((0.3, 0, 3.5), (-0.3, 0, 3.5), [0.04, 0.03, 0.02],
                     mat_steel, sides=16)
    if exhu: objects.append(exhu)
    # Flywheel disk at rear
    fw = make_cylinder(radius=0.55, depth=0.1, mat_name=mat_steel, vertices=32,
                       rotation=(-1.57, 0, 0))
    fw.name = prefix + "_Flywheel"
    objects.append(fw)
    return objects


def build_chassis_frame(prefix="Chassis", length=4.4, width=0.75, mat_steel=None, mat_black=None):
    """C24/55 chassis: two long rails + crossmembers + axles + leaf springs."""
    objects = []
    half_track = width / 2
    
    # Rails: two boxes at y = ± half_track
    for offset_y in (-half_track, half_track):
        rail = make_box((length/2, offset_y, -0.06), (length, 0.12, 0.06), 
                        mat_steel, rotation=(0,0,0), bevel=0.02, smooth=False)
        rail.name = prefix + "_Rail_" + ("L" if offset_y < 0 else "R")
        objects.append(rail)
        # Crossmembers: 4 at intervals
        for cx in range(1, 5):
            x_pos = -length/2 + cx * 1.1
            cm = make_box((x_pos, offset_y, 0.0), (0.12, 0.12, 0.06), 
                          mat_steel, rotation=(0,0,0), bevel=0.02, smooth=False)
            cm.name = prefix + "_Crossmbr_" + str(cx)
            objects.append(cm)
    
    # Front axle beam
    front_axle = make_box((0, 0, -0.3), (0.6, width, 0.1), mat_steel, 
                          rotation=(0,0,0), bevel=0.02, smooth=False)
    front_axle.name = prefix + "_FrontAxle"
    objects.append(front_axle)
    
    # Rear axle
    rear_axle = make_box((length - 0.4, 0, -0.3), (0.6, width, 0.15), mat_steel,
                         rotation=(0,0,0), bevel=0.02, smooth=False)
    rear_axle.name = prefix + "_RearAxle"
    objects.append(rear_axle)
    
    # Leaf spring packs rear (2 per side, stacked)
    for side, sx in ((-1, -1), (1, 1)):
        for si in range(3):
            spring = make_box((sx * 0.1, 0.15 + si * 0.07, -0.25), 
                              (0.35, 0.08, 0.12), mat_steel,
                              rotation=(0, 0 if si==0 else 5, 0), bevel=0.01, smooth=False)
            spring.name = prefix + "_LeafSpr_" + str(side) + "_" + str(si)
            objects.append(spring)
        # Shackle pins
        sp = make_cylinder(radius=0.02, depth=0.12, mat_name=mat_steel, vertices=8,
                           rotation=(0,0,0))
        sp.name = prefix + "_ShacklePin_" + str(side)
        objects.append(sp)
    
    return objects


# ---------------------------------------------------------------------------
# FIGURE POSITIONING & SCENE ASSEMBLY
# ---------------------------------------------------------------------------

def position_figures():
    """Set figure locations so feet sit at z=0 and they are arranged in workshop."""
    # Foreman: left side near wall, facing +z into room
    for o in bpy.data.objects:
        if o.name.startswith("Foreman_Figure"):
            o.location = (-6.0, 0.0, 0.0)  # feet at floor
            o.rotation_euler = (0, 0, 0)  # face +z (we'll rotate the whole scene camera to look from side)
        elif o.name.startswith("Mechanic_Figure"):
            o.location = (0.0, 0.0, 0.0)
            o.rotation_euler = (0.3, 0, 0)  # slight lean
        elif o.name.startswith("Worker_Figure"):
            o.location = (6.0, 0.0, 0.0)
            o.rotation_euler = (0.1, 0, 0)


def setup_cinematic_camera():
    """Add a camera aimed at workshop center; Unity will override this path."""
    cam_data = bpy.data.cameras.new("CinematicCam")
    cam_data.lens = 45
    cam_data.sensor_width = 32
    cam_obj = bpy.data.objects.new("CinematicCam", cam_data)
    # Position camera high-down looking at center
    cam_obj.location = (0, -15, 12)
    cam_obj.rotation_euler = (1.3, 0, 0)  # pitch down
    bpy.context.collection.objects.link(cam_obj)
    return cam_obj


def setup_scene_lighting():
    """Key + fill + rim lighting for the workshop cinematic."""
    # Key: strong directional from top-left front (window side)
    key_data = bpy.data.lights.new("KeyLight", 'SUN')
    key_data.energy = 5.0
    key_data.color = (0.98, 0.92, 0.86)
    key_obj = bpy.data.objects.new("KeyLightObj", key_data)
    key_obj.rotation_euler = (0.8, -0.5, 0)  # from side/above
    bpy.context.collection.objects.link(key_obj)
    
    # Fill: softer from opposite
    fill_data = bpy.data.lights.new("FillLight", 'SUN')
    fill_data.energy = 1.8
    fill_data.color = (0.65, 0.7, 0.75)
    fill_obj = bpy.data.objects.new("FillLightObj", fill_data)
    fill_obj.rotation_euler = (-0.8, 3.1, 0)
    bpy.context.collection.objects.link(fill_obj)
    
    # Rim: from behind/above to separate figures
    rim_data = bpy.data.lights.new("RimLight", 'SUN')
    rim_data.energy = 2.5
    rim_data.color = (0.9, 0.78, 0.65)
    rim_obj = bpy.data.objects.new("RimLightObj", rim_data)
    rim_obj.rotation_euler = (1.5, 2.0, 0.3)
    bpy.context.collection.objects.link(rim_obj)


def build_origins_scene():
    """Full pipeline entry: materials, workshop, figures, export FBX.
    This is the main function called from Blender to generate the assets.
    """
    print("=== Building Russo-Balt Historical Intro Cinematic ===")
    
    # ---- Materials ----
    print("Creating materials...")
    mat_brick = add_material('RB_Brick', (0.68, 0.22, 0.18), metallic=0.0, roughness=0.88)
    mat_concrete = add_material('RB_Concrete', (0.18, 0.24, 0.30), metallic=0.05, roughness=0.72)
    mat_steel = add_material('RB_Steel', (0.09, 0.13, 0.16), metallic=0.8, roughness=0.28)
    mat_black = add_material('RB_BlackSteel', (0.03, 0.05, 0.05), metallic=0.78, roughness=0.25)
    mat_cream = add_material('RB_CreamPaint', (0.76, 0.70, 0.55), metallic=0.15, roughness=0.4)
    mat_amber = add_material('RB_AmberLight', (1.0, 0.55, 0.2), roughness=0.25, 
                             emission=(1.0, 0.4, 0.1), emission_strength=5.0)
    mat_skin_base = add_material('SkinBase', (0.6, 0.45, 0.38), metallic=0.0, roughness=0.93,
                                 subsurface=0.33, subs_radius=(1.1, 0.42, 0.26))
    
    # ---- Reset scene ----
    print("Resetting scene...")
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 128
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 900
    scene.render.resolution_percentage = 100
    scene.world.color = (0.02, 0.03, 0.04)
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    
    # ---- Workshop environment ----
    print("Building workshop...")
    # Floor
    build_workshop_walls(30.0, 7.5, 18.0, mat_brick, mat_concrete, mat_steel, mat_amber)
    
    # Engine stand + chassis
    build_engine_stand("EngineStand", mat_steel, mat_black, mat_cream)
    build_chassis_frame("Chassis", 4.4, 0.75, mat_steel, mat_black)
    
    # Figures
    print("Building figures...")
    # Foreman (left)
    print("  Building Foreman...")
    foreman = build_figure("Foreman", skin_color=(0.62, 0.44, 0.31), 
                           coat_color=(0.13, 0.11, 0.09))
    foreman.name = "Foreman_Figure"
    # position
    bpy.ops.object.select_all(action='DESELECT')
    foreman.select_set(True)
    bpy.context.view_layer.objects.active = foreman
    # manually offset after join
    foreman.location = (-6.0, 0.0, 0.0)
    
    # Mechanic (center)
    print("  Building Mechanic...")
    mechanic = build_figure("Mechanic", skin_color=(0.55, 0.38, 0.26),
                            coat_color=(0.18, 0.15, 0.12))
    mechanic.name = "Mechanic_Figure"
    mechanic.location = (0.0, 0.0, 0.0)
    
    # Worker (right)
    print("  Building Worker...")
    worker = build_figure("Worker", skin_color=(0.58, 0.42, 0.33),
                          coat_color=(0.20, 0.16, 0.11))
    worker.name = "Worker_Figure"
    worker.location = (6.0, 0.0, 0.0)
    
    # ---- Lighting ----
    print("Setting up lighting...")
    setup_scene_lighting()
    setup_cinematic_camera()
    
    # ---- Export FBX ----
    print("Exporting FBX (static meshes only)...")
    # Deselect all then select all mesh objects
    bpy.ops.object.select_all(action='DESELECT')
    # Select only mesh type objects in collection
    mesh_objs = [ob for ob in bpy.context.collection.objects if ob.type == 'MESH']
    for ob in mesh_objs:
        ob.select_set(True)
    if mesh_objs:
        bpy.context.view_layer.objects.active = mesh_objs[0]
        bpy.ops.export_scene.fbx(
            filepath=r"D:\programming\RussoBaltTheRoad\unity-project/Assets/Resources/Origins/Origins_Workshop.fbx",
            check_existing=False,
            use_selection=True,
            global_scale=1.0,
            apply_unit_scale=True,
            apply_scale_options='FBX_SCALE_UNITS',
            axis_forward='-Z',
            axis_up='Y',
            object_types={'MESH'},
            mesh_smooth_type='FACE',
            use_mesh_modifiers=True,
            add_leaf_bones=False,
            path_mode='COPY',
            embed_textures=True,
            bake_anim=False,
        )
        print(f"Exported {len(mesh_objs)} mesh objects to FBX")
        # Save blend
        bpy.ops.wm.save_as_mainfile(filepath=r"D:\programming\RussoBaltTheRoad\game_assets\origins\Origins_Workshop.blend", check_existing=False)
        print(f"Saved .blend")
    else:
        print("No mesh objects found for export!")
    
    print("\n=== Build complete ===")
    return True

