# San Diego-Coronado Bridge (1969): 3.4 km curved orthotropic steel box girder, 29 m wide deck, 61 m (200 ft) navigation clearance, 4.67 %
# approach grades, 232 m main span between two hammerhead main piers, then twin tapered columns every 64 m on the approaches. Painted pale
# concrete grey-white (Frank McKenna / user aerial). From the water (100-1000 m) the read is: a trapezoid box with sloped webs and chamfered
# soffit, cantilever wings under a jersey barrier + rail, a girder that deepens into a haunch over the main piers, flared cap + paired tapered
# columns with a tie beam, a row of light poles. Hero frame: heading 90 => x = east, y = north, origin at the
# crown (32.6906,-117.1517, Wikipedia infobox), z = 0 water line. The girder is cut where the underside drops to ~5 m (low ramps meet land).
# CENTRELINE: bay.osm contains no highway/bridge ways (buildings only), so it cannot correct the line. Only the Barrio Logan end was moved
# (Chicano Park sits directly under the approach at ~32.699,-117.1425; the old end was ~700 m too far east). The rest stay estimates (+-100 m).
# NOTE: VenueProps.cs already skips the generic procedural "Coronado Bridge" girder; the catalog entry still feeds route pier avoidance.
import math, random

def coronado_bridge():
    lat0, lon0 = 32.6906, -117.1517
    mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat0))
    pts_ll = [(32.6997, -117.1398), (32.6950, -117.1440), (32.6906, -117.1517), (32.6862, -117.1572), (32.6815, -117.1612), (32.6770, -117.1630)]
    P = [((lo - lon0) * mlon, (la - lat0) * mlat) for la, lo in pts_ll]
    dense = []
    for i in range(len(P) - 1):
        p0, p1, p2, p3 = P[max(i - 1, 0)], P[i], P[i + 1], P[min(i + 2, len(P) - 1)]
        for k in range(40):
            t = k / 40.0
            dense.append(tuple(0.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t * t + (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t ** 3) for j in (0, 1)))
    dense.append(P[-1])
    acc = [0.0]
    for i in range(1, len(dense)): acc.append(acc[-1] + math.hypot(dense[i][0] - dense[i - 1][0], dense[i][1] - dense[i - 1][1]))
    def at(s):
        s = max(0.0, min(acc[-1], s))
        for i in range(1, len(acc)):
            if acc[i] >= s:
                f = (s - acc[i - 1]) / max(acc[i] - acc[i - 1], 1e-9)
                return (dense[i - 1][0] + (dense[i][0] - dense[i - 1][0]) * f, dense[i - 1][1] + (dense[i][1] - dense[i - 1][1]) * f)
    sc = min(zip(acc, dense), key=lambda a: math.hypot(a[1][0], a[1][1]))[0]
    NAV, GRADE, ZMIN, SPAN, MAINP = 61.0, 0.0467, 5.0, 64.0, 116.0
    rnd = random.Random(1969)
    def grade(d):   # soffit line of the thin box: crest parabola then 4.67 % grade
        d = abs(d); return NAV - GRADE * d * d / 200.0 if d < 100.0 else NAV - GRADE * 50.0 - GRADE * (d - 100.0)
    def depth(d):   # box depth, haunched over the main piers
        d = abs(d); k = max(0.0, 1.0 - abs(d - MAINP) / 70.0); k = k * k * (3 - 2 * k)
        return 3.4 + 2.8 * k
    zt_of = lambda d: grade(d) + 3.4
    # stations: main piers at +-116, approach piers every 64 m beyond; girder sub-divided (main span 8 pieces, approaches 2)
    piers = [0.0 - MAINP, MAINP]
    k = 1
    while True:
        d = MAINP + SPAN * k
        if zt_of(d) - depth(d) < ZMIN + 2.0: break
        piers += [-d, d]; k += 1
    d_end = MAINP + SPAN * k
    bounds = sorted(set(piers + [-d_end, d_end]))
    ss = []
    for a, b in zip(bounds, bounds[1:]):
        n = 8 if (a < 0 < b) else 2
        for i in range(n): ss.append(a + (b - a) * i / n)
    ss.append(bounds[-1])
    ss = [sc + d for d in ss if 0.0 <= sc + d <= acc[-1]]
    h = Hero("San Diego-Coronado Bridge", lat0, lon0, 90.0, 1.0, 1.0, on_water=True)
    HW, HBT, HB = 14.5, 8.3, 6.2
    def frame(s):
        a, b = at(s - 8.0), at(s + 8.0); tx, ty = b[0] - a[0], b[1] - a[1]; l = math.hypot(tx, ty)
        return at(s), (tx / l, ty / l)
    st = []
    for s in ss:
        c, t = frame(s); d = s - sc
        st.append(dict(c=c, t=t, n=(-t[1], t[0]), zt=zt_of(d), dp=depth(d), d=d))
    def P3(S, off, z): return (S["c"][0] + S["n"][0] * off, S["c"][1] + S["n"][1] * off, z)
    def fq(g, pts, want):
        n = cross(tuple(pts[1][i] - pts[0][i] for i in range(3)), tuple(pts[2][i] - pts[0][i] for i in range(3)))
        if sum(n[i] * want[i] for i in range(3)) < 0: pts = list(reversed(pts))
        h.poly(g, pts)
    def band(g, a, b, sd, p0, p1, hint):   # face between profile points p0=(off,zrel), p1 on side sd, outward hint=(lateral, vertical)
        f = lambda S, p: P3(S, sd * p[0], S["zt"] + (p[1] if p[1] > -50 else -S["dp"]))
        fq(g, [f(a, p0), f(b, p0), f(b, p1), f(a, p1)], (sd * a["n"][0] * hint[0], sd * a["n"][1] * hint[0], hint[1]))
    DP = (0, -99)  # marker: bottom depth
    def prof(S, sd):   # half profile, centre -> edge, absolute z = zt + rel
        dp = S["dp"]
        return dict(tip=(HW, -0.55), wing=(HBT, -1.7), web=(HB, -dp + 0.8), bot=(HB - 0.8, -dp))
    seg = 0
    for a, b in zip(st, st[1:]):
        seg += 1
        webg = "precast" if rnd.random() < 0.16 else "concrete"
        # deck surface (asphalt) and barrier
        fq("deck", [P3(a, HW - 0.45, a["zt"]), P3(a, -HW + 0.45, a["zt"]), P3(b, -HW + 0.45, b["zt"]), P3(b, HW - 0.45, b["zt"])], (0, 0, 1))
        for sd in (1, -1):
            nrm = lambda S: (sd * S["n"][0], sd * S["n"][1])
            q = lambda S, off, z: P3(S, sd * off, z)
            fq("concrete", [q(a, HW, a["zt"] - 0.55), q(b, HW, b["zt"] - 0.55), q(b, HW, b["zt"] + 1.1), q(a, HW, a["zt"] + 1.1)], (nrm(a)[0], nrm(a)[1], 0))          # barrier + edge outer face
            fq("concrete", [q(a, HW, a["zt"] + 1.1), q(b, HW, b["zt"] + 1.1), q(b, HW - 0.45, b["zt"] + 1.1), q(a, HW - 0.45, a["zt"] + 1.1)], (0, 0, 1))                 # barrier top
            fq("metal", [q(a, HW - 0.2, a["zt"] + 1.1), q(b, HW - 0.2, b["zt"] + 1.1), q(b, HW - 0.2, b["zt"] + 1.75), q(a, HW - 0.2, a["zt"] + 1.75)], (nrm(a)[0], nrm(a)[1], 0))   # rail
            fq("concrete", [q(a, HW, a["zt"] - 0.55), q(a, HBT, a["zt"] - 1.7), q(b, HBT, b["zt"] - 1.7), q(b, HW, b["zt"] - 0.55)], (nrm(a)[0] * 0.2, nrm(a)[1] * 0.2, -1))          # wing soffit
            fq(webg, [q(a, HBT, a["zt"] - 1.7), q(a, HB, a["zt"] - a["dp"] + 0.8), q(b, HB, b["zt"] - b["dp"] + 0.8), q(b, HBT, b["zt"] - 1.7)], (nrm(a)[0], nrm(a)[1], -0.5))      # sloped web
            fq(webg, [q(a, HB, a["zt"] - a["dp"] + 0.8), q(a, HB - 0.8, a["zt"] - a["dp"]), q(b, HB - 0.8, b["zt"] - b["dp"]), q(b, HB, b["zt"] - b["dp"] + 0.8)], (nrm(a)[0] * 0.7, nrm(a)[1] * 0.7, -0.7))  # chamfer
        fq("concrete", [P3(a, -HB + 0.8, a["zt"] - a["dp"]), P3(a, HB - 0.8, a["zt"] - a["dp"]), P3(b, HB - 0.8, b["zt"] - b["dp"]), P3(b, -HB + 0.8, b["zt"] - b["dp"])], (0, 0, -1))   # soffit
    for S, sg in ((st[0], -1), (st[-1], 1)):   # end diaphragm so the box is not hollow where it is cut
        ring = [(-HW, -0.55), (-HBT, -1.7), (-HB, -S["dp"] + 0.8), (-HB + 0.8, -S["dp"]), (HB - 0.8, -S["dp"]), (HB, -S["dp"] + 0.8), (HBT, -1.7), (HW, -0.55), (HW, 1.1), (-HW, 1.1)]
        fq("concrete", [P3(S, o, S["zt"] + z) for o, z in ring], (sg * S["t"][0], sg * S["t"][1], 0))
    # light poles (crossed tapered quads, both edges)
    for si, S in enumerate(st):
        if si % 2: continue   # poles every ~64 m on the approaches
        for sd in (1, -1):
            if S is st[0] or S is st[-1]: continue
            o = sd * (HW - 0.35); H = 9.0; w0, w1 = 0.22, 0.1
            b0, b1 = P3(S, o, S["zt"] + 1.1), P3(S, o, S["zt"] + H)
            t, n = S["t"], S["n"]
            h.poly("metal", [(b0[0] - t[0] * w0, b0[1] - t[1] * w0, b0[2]), (b0[0] + t[0] * w0, b0[1] + t[1] * w0, b0[2]), (b1[0] + t[0] * w1, b1[1] + t[1] * w1, b1[2]), (b1[0] - t[0] * w1, b1[1] - t[1] * w1, b1[2])])
            h.poly("metal", [(b0[0] + t[0] * w0, b0[1] + t[1] * w0, b0[2]), (b0[0] - t[0] * w0, b0[1] - t[1] * w0, b0[2]), (b1[0] - t[0] * w1, b1[1] - t[1] * w1, b1[2]), (b1[0] + t[0] * w1, b1[1] + t[1] * w1, b1[2])])
            h.poly("metal", [(b0[0] - n[0] * w0, b0[1] - n[1] * w0, b0[2]), (b0[0] + n[0] * w0, b0[1] + n[1] * w0, b0[2]), (b1[0] + n[0] * w1, b1[1] + n[1] * w1, b1[2]), (b1[0] - n[0] * w1, b1[1] - n[1] * w1, b1[2])])
            h.poly("metal", [(b0[0] + n[0] * w0, b0[1] + n[1] * w0, b0[2]), (b0[0] - n[0] * w0, b0[1] - n[1] * w0, b0[2]), (b1[0] - n[0] * w1, b1[1] - n[1] * w1, b1[2]), (b1[0] + n[0] * w1, b1[1] + n[1] * w1, b1[2])])
    # piers
    def loft(g, rings):
        for r0, r1 in zip(rings, rings[1:]):
            cen = tuple(sum(p[i] for p in r0) / 4 for i in range(3))
            for i in range(4):
                p, q = r0[i], r0[(i + 1) % 4]; m = tuple((p[j] + q[j]) / 2 - cen[j] for j in range(3))
                fq(g, [p, q, r1[(i + 1) % 4], r1[i]], (m[0], m[1], 0.0))
    def ring3(S, cl, z, hl, ht):   # rectangle centred at lateral cl, half sizes along n (hl) and t (ht), CCW seen from above
        pts = ((-ht, -hl), (ht, -hl), (ht, hl), (-ht, hl))
        return [(S["c"][0] + S["n"][0] * (cl + y) + S["t"][0] * x, S["c"][1] + S["n"][1] * (cl + y) + S["t"][1] * x, z) for x, y in pts]
    for S in st:
        if not any(abs(S["d"] - p) < 0.5 for p in piers): continue
        zb = S["zt"] - S["dp"]; main = abs(abs(S["d"]) - MAINP) < 0.5
        if main:
            for sd in (1, -1):   # two curved legs: splayed at the waterline, leaning in and tapering under the haunch
                rings = []
                for i in range(7):
                    u = i / 6.0; z = -6.0 + (zb - 3.8 + 6.0) * u
                    cl = sd * (9.0 - 4.4 * u ** 1.7)
                    rings.append(ring3(S, cl, z, 2.3 - 1.0 * u, 2.2 - 1.0 * u))
                loft("concrete", rings)
            capb, capt = ring3(S, 0, zb - 4.4, 6.6, 1.3), ring3(S, 0, zb, 7.4, 2.4)
            loft("concrete", [capb, capt])
            h.poly("concrete", [(p[0], p[1], p[2]) for p in reversed(capb)])
            loft("concrete", [ring3(S, 0, -3.0, 11.0, 3.4), ring3(S, 0, 1.6, 10.0, 3.0)])   # pile cap at the waterline
            continue
        for sd in (1, -1):
            loft("concrete", [ring3(S, sd * 4.8, -6.0, 1.7, 1.35), ring3(S, sd * 4.8, zb - 3.4, 1.15, 0.9)])
        loft("concrete", [ring3(S, 0, zb - 3.4, 6.0, 0.9), ring3(S, 0, zb, 6.2, 1.6)])           # flared cap under the box
        h.poly("concrete", list(reversed(ring3(S, 0, zb - 3.4, 6.0, 0.9))))
        if zb > 22.0:   # tie beam between the columns on the tall ones
            zt2 = zb * 0.45
            loft("concrete", [ring3(S, 0, zt2 - 0.8, 3.6, 0.75), ring3(S, 0, zt2 + 0.8, 3.6, 0.75)])

coronado_bridge()
