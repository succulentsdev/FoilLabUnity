"""TOPAZ (J8, 2015, Hoek Design / Holland Jachtbouw) carbon Bermudan sloop rig: visual reference + dimension source.

build(bpy, cad, P) puts everything in collection RIG_REFERENCE (reference renders, never ships), named Rig_*, and then
calls ship(): pivot-local, merged-by-material copies named Glb* in EXPORT_RIG under Pivot_Mast / Pivot_Boom / Pivot_Jib,
which is what `export --ship-rig` puts in the GLB for Unity's GlbHardwareDriver to swing (see ship()).
Pivot_Mast / Pivot_Boom empties go to PIVOTS.
Blender frame here: +X bow, +Y PORT (gltf z_stbd = -Y), +Z up. B(x, up, stbd) maps gltf-style coords in.
Returns a dict of dimensions (also what RIG_DIMENSIONS.md lists). See ArtSource/blend/j-class/RIG_DIMENSIONS.md.
"""
import math

# ---- rig numbers (m). Sourced: Southern Spars carbon mast 54 m overall (TOPAZ_REF.md); upwind area 959.7 m2.
# Estimated: ~2 m of mast below deck => 52.0 m above deck (= params.MAST_HEIGHT_ABOVE_DECK, no override needed);
# freeboard at mast 7.1-4.65 = 2.45 m => masthead 54.45 m above waterline. Spreaders: 3 swept pairs (+ jumper), ref best guess.
MAST_HOUND_FWD = 48.2        # headstay hound height above deck
MAST_HOUND_STAY = 28.0       # inner forestay (staysail) hound
SPREADER_H = (13.5, 26.5, 39.0)
SPREADER_LEN = (2.7, 2.3, 1.6)
SPREADER_SWEEP = math.radians(18)
HEAD_ABOVE_DECK = 49.8       # main head height above deck
MAIN_ROACH = 1.0
MAIN_OUTHAUL_SHY = 1.4       # clew sits this far forward of the boom end (m)
MAIN_BATTENS = 7             # full battens (photos: J-class mains are full-battened)
STAYSAIL = False             # racing J8 set: main + one big overlapping genoa; True adds the staysail
BOOM_LEN_OVERRIDE = None     # params.BOOM_LENGTH 19.5 (Hoek drawing); gooseneck 2.9 m above deck
TARGET_AREA = 959.7          # JClass Association upwind (main + genoa + staysail)
# deck.py attachments (glTF x, mirrored here: deck.py's bow fittings are still at the Topaz furler/forestay x).
BOWSPRIT_TIP_DX = 1.25       # deck.py: bowspritTip = (X_BOW + 1.25, deck_y(X_BOW) + 0.40)
FORESTAY_DECK_X = 11.8       # deck.py: forestayDeck x
BACKSTAY_DECK_X = -20.15     # X_STERN + 1.2 (deck.py's -19.0 is the Topaz stern; override reported)


def _tube(cad, name, p0, p1, r0, r1=None, mat=None, n=6, col="RIG_REFERENCE"):
    import numpy as np
    r1 = r0 if r1 is None else r1
    a = np.array(p0, float); b = np.array(p1, float)
    d = b - a; L = np.linalg.norm(d)
    if L < 1e-6:
        return None
    d /= L
    ref = np.array([0, 0, 1.0]) if abs(d[2]) < 0.9 else np.array([1.0, 0, 0])
    u = np.cross(d, ref); u /= np.linalg.norm(u); v = np.cross(d, u)
    rings = []
    for p, r in ((a, r0), (b, r1)):
        rings.append([tuple(p + r * (math.cos(2 * math.pi * k / n) * u + math.sin(2 * math.pi * k / n) * v)) for k in range(n)])
    verts, faces, uvs, _ = cad.loft_rings(rings, close_ring=True, cap_start=True, cap_end=True)
    return cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=[mat], collection=col, sharp_deg=45.0)


def _spar(cad, name, stations, mat, n=14, col="RIG_REFERENCE"):
    """stations: [(centre xyz, chord_x, thick_y)] elliptical section lofted bottom to top."""
    rings = []
    for (cx, cy, cz), a, b in stations:
        rings.append([(cx + a * 0.5 * math.cos(2 * math.pi * k / n), cy + b * 0.5 * math.sin(2 * math.pi * k / n), cz) for k in range(n)])
    verts, faces, uvs, _ = cad.loft_rings(rings, close_ring=True, cap_start=True, cap_end=True)
    return cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=[mat], collection=col, sharp_deg=45.0)


SAIL_T = 0.003               # cloth shell thickness (m): sails are closed thin solids (0 non-manifold edges)
SAIL_SETS = ("cream", "racing_black")  # default first


def _sail_mat(bpy, name, base, tape, seam, rough, sheen, n_seams, seam_w, stripes=(), stripe_w=0.006):
    """Node material: base colour + horizontal panel seams (UV v) + luff/leech tape (UV u) + optional white stripes."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N = nt.nodes.new
    out = N("ShaderNodeOutputMaterial"); bsdf = N("ShaderNodeBsdfPrincipled")
    uv = N("ShaderNodeTexCoord"); sep = N("ShaderNodeSeparateXYZ")
    nt.links.new(uv.outputs["UV"], sep.inputs["Vector"])
    U, V = sep.outputs["X"], sep.outputs["Y"]

    def math(op, a, b=None, clamp=False):
        n = N("ShaderNodeMath"); n.operation = op; n.use_clamp = clamp
        for k, x in enumerate((a, b)):
            if x is None:
                continue
            if isinstance(x, (int, float)):
                n.inputs[k].default_value = x
            else:
                nt.links.new(x, n.inputs[k])
        return n.outputs[0]

    seam_m = math("LESS_THAN", math("FRACT", math("MULTIPLY", V, float(n_seams))), seam_w)
    tape_m = math("ADD", math("LESS_THAN", U, 0.010), math("GREATER_THAN", U, 0.990), clamp=True)
    tape_m = math("ADD", tape_m, math("LESS_THAN", V, 0.004), clamp=True)
    for c in stripes:
        tape_m = math("ADD", tape_m, math("LESS_THAN", math("ABSOLUTE", math("SUBTRACT", V, c)), stripe_w), clamp=True)

    def mix(fac, c1, c2):
        n = N("ShaderNodeMixRGB"); n.blend_type = "MIX"
        nt.links.new(fac, n.inputs["Fac"])
        for k, c in ((1, c1), (2, c2)):
            if isinstance(c, tuple):
                n.inputs[k].default_value = (c[0], c[1], c[2], 1.0)
            else:
                nt.links.new(c, n.inputs[k])
        return n.outputs[0]

    col = mix(seam_m, tuple(base), tuple(seam))
    col = mix(tape_m, col, tuple(tape))
    nt.links.new(col, bsdf.inputs["Base Color"])
    for names, val in ((("Roughness",), rough), (("Metallic",), 0.0), (("Sheen Weight", "Sheen"), sheen)):
        for nm in names:
            if nm in bsdf.inputs:
                bsdf.inputs[nm].default_value = val
                break
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    m.diffuse_color = (base[0], base[1], base[2], 1.0)
    m.use_backface_culling = False
    return m


def _sail(cad, name, tack, head, clew, roach, camber, mats, headw=0.3, twist=5.0, sheet_y=0.0, foot_round=0.0,
          luff_fn=None, n_u=22, n_v=44, col="RIG_REFERENCE", battens=0, batten_mat=None, t=SAIL_T):
    """Closed thin-shell cloth solid. tack/head/clew Blender xyz in the XZ plane; roach (m, + aft bulge, - hollow leech);
    camber = draft fraction of chord at the lower third (tapers to ~55% at head); twist = leech fall-off at head (deg, to +Y/leeward);
    sheet_y = clew offset to leeward. Returns (obj, flat_area, leech_len, batten_objs)."""
    import numpy as np
    tk, hd, cl = (np.array(p, float) for p in (tack, head, clew))
    ep_top = hd + np.array([-headw, 0.0, 0.0])
    ld = ep_top - cl; leech_len = float(np.linalg.norm(ld))
    nrm = np.array([-ld[2], 0.0, ld[0]]); nrm /= np.linalg.norm(nrm)
    if nrm[0] > 0:
        nrm = -nrm   # aft
    P = np.zeros((n_v, n_u, 3)); UV = np.zeros((n_v, n_u, 2))
    for j in range(n_v):
        v = j / (n_v - 1)
        lp = tk * (1 - v) + hd * v
        if luff_fn:
            lp = np.array([luff_fn(lp[2]), 0.0, lp[2]])
        ep = cl * (1 - v) + ep_top * v + nrm * roach * (math.sin(math.pi * v ** 0.8) ** 1.0) * (1.0 - 0.25 * v)
        chord = float(np.hypot(ep[0] - lp[0], ep[2] - lp[2]))
        cv = camber * (1.0 if v <= 0.33 else 1.0 - 0.45 * ((v - 0.33) / 0.67)) * (0.28 + 0.72 * min(1.0, v * 9.0) ** 0.5)
        tw = math.tan(math.radians(twist) * v ** 1.5)
        for i in range(n_u):
            u = i / (n_u - 1)
            p = lp * (1 - u) + ep * u
            y = cv * chord * math.sin(math.pi * u ** 0.72) + u * chord * tw + u * sheet_y * (1.0 - 0.5 * v)
            z = p[2] + foot_round * math.sin(math.pi * u) * math.exp(-v * 14.0)
            P[j, i] = (p[0], y, z); UV[j, i] = (u, v)
    verts = []; uvs = []; faces = []
    for sgn in (1, -1):
        for j in range(n_v):
            for i in range(n_u):
                x, y, z = P[j, i]
                verts.append((x, y + sgn * t * 0.5, z)); uvs.append(tuple(UV[j, i]))
    F = lambda j, i: j * n_u + i                       # noqa: E731
    Bk = lambda j, i: n_u * n_v + j * n_u + i          # noqa: E731
    for j in range(n_v - 1):
        for i in range(n_u - 1):
            faces.append((F(j, i), F(j, i + 1), F(j + 1, i + 1), F(j + 1, i)))
            faces.append((Bk(j, i), Bk(j + 1, i), Bk(j + 1, i + 1), Bk(j, i + 1)))
    for j in range(n_v - 1):
        faces.append((F(j, 0), F(j + 1, 0), Bk(j + 1, 0), Bk(j, 0)))
        faces.append((F(j + 1, n_u - 1), F(j, n_u - 1), Bk(j, n_u - 1), Bk(j + 1, n_u - 1)))
    for i in range(n_u - 1):
        faces.append((F(0, i + 1), F(0, i), Bk(0, i), Bk(0, i + 1)))
        faces.append((F(n_v - 1, i), F(n_v - 1, i + 1), Bk(n_v - 1, i + 1), Bk(n_v - 1, i)))
    area = 0.0
    for j in range(n_v - 1):
        for i in range(n_u - 1):
            q = [np.array([P[a, b, 0], P[a, b, 2]]) for a, b in ((j, i), (j, i + 1), (j + 1, i + 1), (j + 1, i))]
            area += 0.5 * abs(np.cross(q[1] - q[0], q[2] - q[0])) + 0.5 * abs(np.cross(q[2] - q[0], q[3] - q[0]))
    if name is None:
        return None, float(area), leech_len, []
    ob = cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=list(mats), collection=col, sharp_deg=60.0)
    bobs = []
    for k in range(battens):
        vb = (k + 1) / (battens + 1) * 0.92 + 0.02
        j = int(round(vb * (n_v - 1)))
        rings = []
        for i in range(1, n_u):
            x, y, z = P[j, i]
            y += t * 0.5
            w = 0.5 * (0.10 if i < n_u - 1 else 0.07); h = 0.025
            rings.append([(x, y - 0.002, z - w), (x, y + h, z - w * 0.7), (x, y + h, z + w * 0.7), (x, y - 0.002, z + w)])
        vv, ff, uu, _ = cad.loft_rings(rings, close_ring=True, cap_start=True, cap_end=True)
        bobs.append(cad.new_mesh_obj(f"{name}_Batten{k + 1}", vv, ff, uvs=uu, mats=list(batten_mat or mats), collection=col, sharp_deg=45.0))
    return ob, float(area), leech_len, bobs


def apply_sail_set(bpy, which=None):
    """Switch every Rig_Sail* object (sails + battens) to one of SAIL_SETS. which=None reads Rig collection property `sail_set`."""
    col = bpy.data.collections.get("RIG_REFERENCE")
    if which is None:
        which = col.get("sail_set", "cream") if col else "cream"
    if which not in SAIL_SETS:
        raise ValueError(f"sail_set must be one of {SAIL_SETS}")
    if col:
        col["sail_set"] = which
    ex = bpy.data.collections.get("EXPORT_RIG")
    if ex:
        ex["sail_set"] = which
        for ob in ex.objects:
            if ob.name in ("GlbMainsail", "GlbSailBattens", "GlbJib"):
                ob["sail_set"] = which
    idx = {"racing_black": 0, "cream": 1}[which]   # material slot order: 0 racing, 1 cream
    for ob in bpy.data.objects:
        if ob.type == "MESH" and (ob.name.startswith("Rig_Sail") or ob.name in ("GlbMainsail", "GlbSailBattens", "GlbJib")):
            for p in ob.data.polygons:
                p.material_index = idx
    return which


def build(bpy, cad, P):
    import numpy as np
    col = cad.ensure_collection("RIG_REFERENCE")
    mx = P.MAST_X; deck0 = P.DECK_Y_MID
    B = lambda x, up, stbd=0.0: (x, -stbd, up)           # noqa: E731
    D = lambda x, h, stbd=0.0: B(x, deck0 + h, stbd)     # height above mast-foot deck
    carbon = cad.mat_gelcoat("Rig_Carbon", (0.86, 0.87, 0.89), 0.30, 0.3)   # photos: white/light-grey painted carbon mast+boom
    steel = cad.mat_metal("Rig_Steel", (0.07, 0.07, 0.075), 0.35, 0.8)
    rope = cad.mat_metal("Rig_Rope", (0.12, 0.12, 0.13), 0.55, 0.2)
    dim = {}

    # ---- mast: tapered carbon, 1.2 x 0.75 m at deck to 0.36 x 0.25 m at the head
    H = P.MAST_HEIGHT_ABOVE_DECK
    sts = []
    for k in range(13):
        t = k / 12.0
        s = 1.0 - 0.70 * (t ** 1.4) if t > 0.22 else 1.0 - 0.1 * t
        cz = deck0 + t * H
        sts.append(((mx, 0.0, cz), 1.2 * s, 0.75 * s))
    _spar(cad, "Rig_Mast", sts, carbon)
    # masthead cap + hound band
    _tube(cad, "Rig_MastheadCap", D(mx, H - 0.5), D(mx, H + 0.4), 0.15, 0.1, steel, col=col)

    # ---- boom (gooseneck at Pivot_Boom)
    boom_len = BOOM_LEN_OVERRIDE or P.BOOM_LENGTH
    gx = mx - 0.55; gz = P.BOOM_Y
    ex = gx - boom_len; ez = gz - 0.6
    boom_rings = []
    nb = 9
    for k in range(nb):
        t = k / (nb - 1)
        w = 0.62 - 0.16 * abs(2 * t - 1) ** 2 * 0.0 - 0.22 * t * t   # deeper forward, slender aft
        hgt = 0.50 - 0.18 * t * t
        cx = gx + (ex - gx) * t; cz = gz + (ez - gz) * t
        boom_rings.append([(cx, 0.5 * w * math.cos(2 * math.pi * q / 12) , cz + 0.5 * hgt * math.sin(2 * math.pi * q / 12)) for q in range(12)])
    verts, faces, uvs, _ = cad.loft_rings(boom_rings, close_ring=True, cap_start=True, cap_end=True)
    cad.new_mesh_obj("Rig_Boom", verts, faces, uvs=uvs, mats=[carbon], collection=col, sharp_deg=45.0)
    _tube(cad, "Rig_Gooseneck", B(mx - 0.2, gz), B(gx - 0.1, gz), 0.12, 0.12, steel)

    # ---- spreaders (double, swept aft)
    tips = []
    for si, (h, ln) in enumerate(zip(SPREADER_H, SPREADER_LEN)):
        tr = 1.0 - 0.70 * ((h / H) ** 1.4)
        row = {}
        for side, nm in ((1, "Stbd"), (-1, "Port")):
            x0 = mx - 0.1 * tr; x1 = mx - ln * math.sin(SPREADER_SWEEP)
            tip = D(x1, h + 0.25, side * ln * math.cos(SPREADER_SWEEP))
            _tube(cad, f"Rig_Spreader{si + 1}_{nm}", D(x0, h, side * 0.18), tip, 0.075, 0.055, carbon)
            row[side] = np.array(tip)
        tips.append(row)

    # ---- standing rigging (3 spreader pairs: cap shroud, intermediates, lowers, jumper)
    ch_x = mx - 0.5
    chain = {s_: D(ch_x, 0.15, s_ * (P.deck_half_beam(ch_x) - 0.28)) for s_ in (1, -1)}
    ch_low_x = mx + 0.2
    chain_low = {s_: D(ch_low_x, 0.15, s_ * (P.deck_half_beam(ch_low_x) - 0.28)) for s_ in (1, -1)}
    top = H - 3.2
    for s_, nm in ((1, "Stbd"), (-1, "Port")):
        t3, t2, t1 = tips[2][s_], tips[1][s_], tips[0][s_]
        _tube(cad, f"Rig_ShroudCap_{nm}_a", D(mx, top, 0.05 * s_), tuple(t3), 0.032, 0.032, rope)
        _tube(cad, f"Rig_ShroudCap_{nm}_b", tuple(t3), tuple(t2), 0.032, 0.032, rope)
        _tube(cad, f"Rig_ShroudCap_{nm}_c", tuple(t2), tuple(t1), 0.032, 0.032, rope)
        _tube(cad, f"Rig_ShroudCap_{nm}_d", tuple(t1), chain[s_], 0.032, 0.032, rope)
        _tube(cad, f"Rig_ShroudInt2_{nm}", D(mx, SPREADER_H[2] - 1.2, 0.05 * s_), tuple(t2), 0.026, 0.026, rope)
        _tube(cad, f"Rig_ShroudInt1_{nm}", D(mx, SPREADER_H[1] - 1.2, 0.05 * s_), tuple(t1), 0.026, 0.026, rope)
        _tube(cad, f"Rig_ShroudLow_{nm}_fwd", D(mx + 0.2, SPREADER_H[0] - 1.0, 0.05 * s_), chain_low[s_], 0.026, 0.026, rope)
        _tube(cad, f"Rig_ShroudLow_{nm}_aft", D(mx - 0.2, SPREADER_H[0] - 1.0, 0.05 * s_), chain[s_], 0.024, 0.024, rope)
    # jumper strut + stays near the head (carbon rig)
    js_h = H - 8.5
    js_tip = D(mx + 1.0, js_h)
    _tube(cad, "Rig_JumperStrut", D(mx + 0.3, js_h), js_tip, 0.06, 0.045, carbon)
    _tube(cad, "Rig_JumperStay_Up", js_tip, D(mx + 0.2, H - 1.8), 0.02, 0.02, rope)
    _tube(cad, "Rig_JumperStay_Dn", js_tip, D(mx + 0.2, js_h - 6.0), 0.02, 0.02, rope)
    # backstay (headstay-tension), running backstays (deck abaft, +/- 2.4 m), checkstays
    bs_x = BACKSTAY_DECK_X
    _tube(cad, "Rig_Backstay", D(mx - 0.1, H - 1.6), B(bs_x, P.deck_y(bs_x) + 0.2), 0.034, 0.034, rope)
    for s_, nm in ((1, "Stbd"), (-1, "Port")):
        _tube(cad, f"Rig_Runner_{nm}", D(mx - 0.1, MAST_HOUND_FWD - 1.2, 0.04 * s_), D(mx - 10.0, 0.2, s_ * 2.4), 0.03, 0.03, rope)
        _tube(cad, f"Rig_Checkstay_{nm}", D(mx - 0.1, 33.0, 0.04 * s_), D(mx - 7.0, 0.2, s_ * 1.2), 0.024, 0.024, rope)

    # ---- headstay (genoa luff) and inner forestay (staysail)
    bowsprit_x = P.X_BOW + BOWSPRIT_TIP_DX
    tack_g = B(bowsprit_x, P.deck_y(P.X_BOW) + 0.50)     # deck.py tack tang plate
    head_g = D(mx + 0.4, MAST_HOUND_FWD)
    _tube(cad, "Rig_Bowsprit", B(P.X_BOW - 0.8, P.deck_y(P.X_BOW) + 0.28), B(bowsprit_x - 0.1, P.deck_y(P.X_BOW) + 0.40), 0.075, 0.055, carbon)
    _tube(cad, "Rig_Headstay", tack_g, D(mx + 0.4, MAST_HOUND_FWD + 0.6), 0.034, 0.034, steel)

    # ---- sails (closed 3 mm cloth solids). Main fixed; genoa clew x solved so main+genoa(+staysail) = TARGET_AREA
    def mast_aft_x(h_world_z):
        tt = max(0.0, min(1.0, (h_world_z - deck0) / H))
        s_ = 1.0 - 0.70 * (tt ** 1.4) if tt > 0.22 else 1.0 - 0.1 * tt
        return mx - 0.6 * s_ - 0.035
    sail_set = col.get("sail_set", "cream") if "sail_set" in col.keys() else "cream"
    col["sail_set"] = sail_set
    mats_r = _sail_mat(bpy, "Rig_Sail_Racing", (0.060, 0.066, 0.092), (0.80, 0.82, 0.85), (0.075, 0.082, 0.112), 0.42, 0.6, 16, 0.006,
                       stripes=(0.19, 0.40, 0.60, 0.80), stripe_w=0.0045)
    mats_c = _sail_mat(bpy, "Rig_Sail_Cream", (0.87, 0.83, 0.71), (0.93, 0.91, 0.84), (0.66, 0.61, 0.48), 0.72, 0.25, 26, 0.012)
    pk_r = _sail_mat(bpy, "Rig_SailPocket_Racing", (0.085, 0.092, 0.125), (0.80, 0.82, 0.85), (0.085, 0.092, 0.125), 0.45, 0.6, 1, 0.0)
    pk_c = _sail_mat(bpy, "Rig_SailPocket_Cream", (0.93, 0.90, 0.80), (0.93, 0.91, 0.84), (0.93, 0.90, 0.80), 0.75, 0.25, 1, 0.0)
    smats = [mats_r, mats_c]; pmats = [pk_r, pk_c]
    m_tack = B(mast_aft_x(gz + 0.25), gz + 0.25); m_clew = B(ex + MAIN_OUTHAUL_SHY, ez + 0.28)
    m_head = B(mast_aft_x(deck0 + HEAD_ABOVE_DECK), deck0 + HEAD_ABOVE_DECK)
    main, a_main, l_main, mb = _sail(cad, "Rig_Sail_Main", m_tack, m_head, m_clew, MAIN_ROACH, 0.11, smats, headw=0.32, twist=6.0,
                                      luff_fn=mast_aft_x, battens=MAIN_BATTENS, batten_mat=pmats)
    stay = None; a_stay = 0.0; l_stay = 0.0
    tack_s = B(FORESTAY_DECK_X, P.deck_y(FORESTAY_DECK_X) + 0.27)
    head_s = D(mx + 0.4, MAST_HOUND_STAY)
    st_clew = D(mx - 0.3, 3.2)
    if STAYSAIL:
        stay, a_stay, l_stay, _ = _sail(cad, "Rig_Sail_Staysail", tack_s, head_s, st_clew, 0.25, 0.10, smats, headw=0.2, twist=4.0, sheet_y=1.0, n_u=16, n_v=32)
        _tube(cad, "Rig_InnerForestay", tack_s, head_s, 0.03, 0.03, steel)
    GZ = 1.5   # genoa clew height above deck
    G_KW = dict(roach=-0.25, camber=0.10, mats=smats, headw=0.22, twist=5.0, sheet_y=1.9, foot_round=0.35, n_u=20, n_v=44)
    lo, hi = mx - 9.0, mx + 14.0
    for _ in range(40):
        cx = 0.5 * (lo + hi)
        _, ag, _, _ = _sail(cad, None, tack_g, head_g, B(cx, deck0 + GZ), **G_KW)
        if a_main + a_stay + ag > TARGET_AREA:
            lo = cx
        else:
            hi = cx
    gen_clew = B(cx, deck0 + GZ)
    gen, a_gen2, l_gen, _ = _sail(cad, "Rig_Sail_Genoa", tack_g, head_g, gen_clew, **G_KW)
    total = a_main + a_stay + a_gen2
    sail_objs = (main, stay, gen)
    apply_sail_set(bpy, sail_set)

    # ---- vang + sheets + halyard sheaves (dim sources)
    _tube(cad, "Rig_Vang", D(mx + 0.55, 0.45), B(gx - 3.2, gz - 0.2), 0.07, 0.07, steel)
    _tube(cad, "Rig_MainSheet", B(ex + 0.6, ez - 0.2), B(ex + 0.6, P.deck_y(ex) + 0.2), 0.03, 0.03, rope)
    # stowed spinnaker pole on the mast face, forward side
    _tube(cad, "Rig_SpinnakerPole_Stowed", D(mx + 0.75, 3.5), D(mx + 0.75, 13.5), 0.09, 0.07, carbon)

    # ---- pivots
    pivots = {"Pivot_Mast": [mx, deck0, 0.0], "Pivot_Boom": [gx, gz, 0.0]}
    cad.place_pivots(pivots, loa=P.LOA, collection="PIVOTS")

    # keep only RIG_REFERENCE linkage: sails are single-sided surfaces, make them double-sided in preview
    for ob in bpy.data.objects:
        if ob.name.startswith("Rig_") and ob.type == "MESH":
            cad.link_to_collection(ob, col)

    ml = math.hypot(*(np.array(m_head)[[0, 2]] - np.array(m_tack)[[0, 2]]))
    mf = math.hypot(*(np.array(m_clew)[[0, 2]] - np.array(m_tack)[[0, 2]]))
    gl = float(np.linalg.norm(np.array(head_g) - np.array(tack_g)))
    gf = float(np.linalg.norm(np.array(gen_clew) - np.array(tack_g)))
    sl = float(np.linalg.norm(np.array(head_s) - np.array(tack_s)))
    sf = float(np.linalg.norm(np.array(st_clew) - np.array(tack_s)))
    g = cad.blender_to_gltf
    dim.update(
        mast_x=mx, mast_height_above_deck=H, mast_head_y_up=deck0 + H, mast_foot_y_up=deck0, mast_head_above_wl=deck0 + H - P.DRAFT, mast_total_len=H + 2.0, spreaders_n=len(SPREADER_H), spreader_len=SPREADER_LEN,
        boom_len=boom_len, gooseneck=g(B(gx, gz)), boom_end=g(B(ex, ez)),
        main=dict(area=a_main, luff=ml, foot=mf, leech=l_main, tack=g(m_tack), head=g(m_head), clew=g(m_clew), roach=MAIN_ROACH),
        genoa=dict(area=a_gen2, luff=gl, foot=gf, leech=l_gen, tack=g(tack_g), head=g(head_g), clew=g(gen_clew)),
        staysail=dict(area=a_stay, luff=sl, foot=sf, leech=l_stay, tack=g(tack_s), head=g(head_s), clew=g(st_clew)),
        headstay_tack=g(tack_g), headstay_hound=g(D(mx + 0.4, MAST_HOUND_FWD)),
        total_area=total, spreaders_h=SPREADER_H, pivots=pivots,
    )
    ship(bpy, cad, P)
    print(f"[rig] areas main {a_main:.1f} genoa {a_gen2:.1f} staysail {a_stay:.1f} total {total:.1f} m2 (target {TARGET_AREA})")
    return dim


# ---------------------------------------------------------------------------------------------------------------
# Shipped rig (EXPORT_RIG). Unity contract (GlbHardwareDriver): a GlbMainsail child of Pivot_Boom is yawed by the main sheet angle with
# its camber mirrored to leeward (GlbMainsail and GlbSail* nodes, camber modelled to glTF +z = Blender -Y); a GlbJib child of Pivot_Jib
# is yawed by the jib angle about the headstay (Pivot_Jib's local up IS the headstay). Everything is authored in pivot-local space
# (parent inverse identity) so a node's transform is the pivot's and the mesh sits where it does in the world.
GLB_GROUPS = (   # (node, pivot, source objects (prefix match when ending in *), mirror camber to +z, material class)
    ("GlbMast", "Pivot_Mast", ("Rig_Mast",), False),
    ("GlbMastheadCap", "Pivot_Mast", ("Rig_MastheadCap",), False),
    ("GlbSpreaders", "Pivot_Mast", ("Rig_Spreader*", "Rig_JumperStrut"), False),
    ("GlbSpinnakerPole", "Pivot_Mast", ("Rig_SpinnakerPole_Stowed",), False),
    ("GlbShrouds", "Pivot_Mast", ("Rig_Shroud*", "Rig_JumperStay*"), False),
    ("GlbBackstays", "Pivot_Mast", ("Rig_Backstay", "Rig_Runner*", "Rig_Checkstay*"), False),
    ("GlbHeadstay", "Pivot_Mast", ("Rig_Headstay",), False),
    ("GlbBoom", "Pivot_Boom", ("Rig_Boom",), False),
    ("GlbBoomHardware", "Pivot_Boom", ("Rig_Gooseneck", "Rig_Vang"), False),
    ("GlbMainSheet", "Pivot_Boom", ("Rig_MainSheet",), False),
    ("GlbMainsail", "Pivot_Boom", ("Rig_Sail_Main",), True),
    ("GlbSailBattens", "Pivot_Boom", ("Rig_Sail_Main_Batten*",), True),
    ("GlbJib", "Pivot_Jib", ("Rig_Sail_Genoa",), True),
)
GENOA_SHEET_Y = 1.9   # rig.build()'s genoa clew offset to leeward; the shipped genoa is centred (the jib angle sheets it)
SAIL_NODES = ("GlbMainsail", "GlbSailBattens", "GlbJib")


def _sail_texture(bpy, name, base, tape, seam, n_seams, seam_w_px, stripes=(), stripe_w=0.0045, w=256, h=2048):
    """Panel seams (horizontal, UV v), luff/leech/foot tape (UV u/v edges) and optional stripes as a packed image: the GLB cannot carry
    rig.py's node-built seams, so they are baked here with numpy."""
    import numpy as np
    img = bpy.data.images.get(name)
    if img is not None:
        bpy.data.images.remove(img)
    img = bpy.data.images.new(name, w, h, alpha=False)
    u = (np.arange(w) + 0.5) / w
    v = (np.arange(h) + 0.5) / h
    col = np.empty((h, w, 4), np.float32)
    col[...] = (*base, 1.0)
    period = h / n_seams
    seam_rows = (np.arange(h) % period) < seam_w_px
    col[seam_rows] = (*seam, 1.0)
    tape_m = np.zeros((h, w), bool)
    tape_m[:, (u < 0.010) | (u > 0.990)] = True
    tape_m[v < 0.004, :] = True
    for c in stripes:
        tape_m[np.abs(v - c) < stripe_w, :] = True
    col[tape_m] = (*tape, 1.0)
    img.pixels.foreach_set(col.ravel())
    import os, tempfile   # a generated image does not survive a save: write a PNG, reload it and pack that
    path = os.path.join(tempfile.gettempdir(), name + ".png")
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    img = bpy.data.images.load(path)
    img.name = name
    img.colorspace_settings.name = "sRGB"
    img.pack()
    return img


def _glb_sail_mat(bpy, name, img, rough, sheen):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial"); bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = 0.0
    for nm in ("Sheen Weight", "Sheen"):
        if nm in bsdf.inputs:
            bsdf.inputs[nm].default_value = sheen
            break
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    m.use_backface_culling = False
    return m


def ship(bpy, cad, P=None):
    """Create/replace the EXPORT_RIG Glb* nodes from the Rig_* reference objects (idempotent; works at build time and on the saved
    master). Rig_* stay in RIG_REFERENCE for the reference renders; EXPORT_RIG holds the only copy that ships."""
    import bmesh
    import numpy as np
    from mathutils import Matrix, Vector

    ex = cad.ensure_collection("EXPORT_RIG")
    pv = cad.ensure_collection("PIVOTS")
    for ob in [o for o in bpy.data.objects if o.name.startswith("Glb") or o.name == "Pivot_Jib"]:
        bpy.data.objects.remove(ob, do_unlink=True)

    # Pivot_Jib: at the headstay tack, local up along the headstay (so a yaw about local y is a turn about the stay), identity about y otherwise.
    hs = bpy.data.objects["Rig_Headstay"]
    pts = np.array([hs.matrix_world @ v.co for v in hs.data.vertices])
    lo = pts[pts[:, 2] < pts[:, 2].min() + 0.05].mean(axis=0)
    hi = pts[pts[:, 2] > pts[:, 2].max() - 0.05].mean(axis=0)
    tack, head = Vector(lo), Vector(hi)
    zax = (head - tack).normalized(); yax = Vector((0.0, 1.0, 0.0)); xax = yax.cross(zax).normalized()
    rot = Matrix(((xax.x, yax.x, zax.x), (xax.y, yax.y, zax.y), (xax.z, yax.z, zax.z)))
    pj = bpy.data.objects.new("Pivot_Jib", None)
    pj.empty_display_type = "PLAIN_AXES"; pj.empty_display_size = 0.3
    pj.rotation_mode = "QUATERNION"; pj.rotation_quaternion = rot.to_quaternion(); pj.location = tack
    pv.objects.link(pj)
    bpy.context.view_layer.update()

    # sail materials/textures (cream default, racing black optional): slot 0 racing, slot 1 cream (apply_sail_set's order)
    img_r = _sail_texture(bpy, "Glb_SailTex_Racing", (0.060, 0.066, 0.092), (0.80, 0.82, 0.85), (0.075, 0.082, 0.112), 16, 1.5,
                          stripes=(0.19, 0.40, 0.60, 0.80))
    img_c = _sail_texture(bpy, "Glb_SailTex_Cream", (0.87, 0.83, 0.71), (0.93, 0.91, 0.84), (0.66, 0.61, 0.48), 26, 2.5)
    sail_mats = [_glb_sail_mat(bpy, "Glb_Sail_Racing", img_r, 0.42, 0.6), _glb_sail_mat(bpy, "Glb_Sail_Cream", img_c, 0.72, 0.25)]
    pocket = [bpy.data.materials["Rig_SailPocket_Racing"], bpy.data.materials["Rig_SailPocket_Cream"]]

    sail_set = bpy.data.collections["RIG_REFERENCE"].get("sail_set", "cream") if "RIG_REFERENCE" in bpy.data.collections else "cream"
    made = {}
    for node, pivot_name, srcs, mirror in GLB_GROUPS:
        piv = bpy.data.objects[pivot_name]
        objs = []
        for pat in srcs:
            objs += [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("Rig_") and
                     (o.name.startswith(pat[:-1]) if pat.endswith("*") else o.name == pat)]
        objs = sorted(set(objs), key=lambda o: o.name)
        if not objs:
            print(f"[rig.ship] {node}: no sources {srcs}")
            continue
        inv = piv.matrix_world.inverted()
        bm = bmesh.new()
        mats = []
        for o in objs:
            me = o.data.copy()
            me.transform(inv @ o.matrix_world)
            for slot, m in enumerate(o.data.materials):
                if m not in mats:
                    mats.append(m)
            remap = {i: mats.index(m) for i, m in enumerate(o.data.materials)}
            for pgn in me.polygons:
                pgn.material_index = remap.get(pgn.material_index, 0)
            bm.from_mesh(me)
            bpy.data.meshes.remove(me)
        if node in SAIL_NODES:
            if node == "GlbSailBattens":
                mats = list(pocket)
            else:
                mats = list(sail_mats)
        bm.verts.ensure_lookup_table()
        if node == "GlbJib":
            uv = bm.loops.layers.uv.active
            # undo rig.build()'s clew offset to leeward: y -= u * sheet * (1 - 0.5 v) (every loop of a vertex shares one uv)
            seen = set()
            for f in bm.faces:
                for lp in f.loops:
                    if lp.vert.index in seen:
                        continue
                    seen.add(lp.vert.index)
                    u, v = lp[uv].uv
                    lp.vert.co.y -= u * GENOA_SHEET_Y * (1.0 - 0.5 * v)
        if mirror:
            for vtx in bm.verts:
                vtx.co.y = -vtx.co.y
            bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
        me = bpy.data.meshes.new(node)
        bm.to_mesh(me); bm.free()
        for m in mats:
            me.materials.append(m)
        me.update()
        ob = bpy.data.objects.new(node, me)
        ex.objects.link(ob)
        ob.parent = piv
        ob.matrix_parent_inverse = Matrix.Identity(4)
        for pgn in me.polygons:
            pgn.use_smooth = False
        made[node] = ob
    for nm in SAIL_NODES:
        if nm in made:
            made[nm]["sail_set"] = sail_set
            made[nm]["sail_sets"] = "cream,racing_black"
    ex["sail_set"] = sail_set
    ex["sail_sets"] = "cream,racing_black"
    apply_sail_set(bpy, sail_set)
    bpy.context.view_layer.update()
    return made
