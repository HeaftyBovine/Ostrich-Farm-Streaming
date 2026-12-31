#!/usr/bin/env python3
"""Builds every Phase 1 model as a GLB. The results are ordinary glTF files: open them in Blender, improve
them and save over the originals. For ostrich.glb keep the bone names; everything else is free to change.

Usage: python tools/build_assets.py        (needs numpy and scipy)
"""
import json, math, struct, sys
from pathlib import Path
import numpy as np
from scipy.spatial import ConvexHull

OUT = Path(__file__).resolve().parent.parent / "game/assets/models"
rng = np.random.default_rng(7)
V = lambda *a: np.array(a, float)

def rot(axis, deg):
    a = math.radians(deg); c, s = math.cos(a), math.sin(a)
    return np.array({"x": [[1,0,0],[0,c,-s],[0,s,c]], "y": [[c,0,s],[0,1,0],[-s,0,c]], "z": [[c,-s,0],[s,c,0],[0,0,1]]}[axis], float)

# ---------------------------------------------------------------- GLB writer
def write_glb(name, pos, nrm, idx, color=None, uv=None, joints=None, weights=None, bones=None):
    blob, views, acc = bytearray(), [], []
    def add(arr, ctype, kind, target=None, norm=False):
        while len(blob) % 4: blob.append(0)
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": arr.nbytes, **({"target": target} if target else {})})
        blob.extend(arr.tobytes())
        a = {"bufferView": len(views)-1, "componentType": ctype, "count": len(arr), "type": kind}
        if norm: a["normalized"] = True
        if target == 34962 and kind == "VEC3": a["min"], a["max"] = arr.min(0).tolist(), arr.max(0).tolist()
        acc.append(a); return len(acc)-1
    f = lambda a: np.asarray(a, np.float32)
    attrs = {"POSITION": add(f(pos), 5126, "VEC3", 34962), "NORMAL": add(f(nrm), 5126, "VEC3", 34962)}
    if uv is not None: attrs["TEXCOORD_0"] = add(f(uv), 5126, "VEC2", 34962)
    if color is not None: attrs["COLOR_0"] = add(f(color), 5126, "VEC3", 34962)
    mesh_node = {"name": name, "mesh": 0}
    nodes, scene, extra = [mesh_node], [0], {}
    if bones:
        attrs["JOINTS_0"] = add(np.asarray(joints, np.uint8), 5121, "VEC4", 34962)
        attrs["WEIGHTS_0"] = add(f(weights), 5126, "VEC4", 34962)
        names = list(bones)
        for n, (parent, p) in bones.items():
            base = bones[parent][1] if parent else V(0,0,0)
            nodes.append({"name": n, "translation": (p-base).tolist()})
        for i, (n, (parent, _)) in enumerate(bones.items()):
            if parent: nodes[1+names.index(parent)].setdefault("children", []).append(1+i)
            else: scene.append(1+i)
        ibm = np.array([np.block([[np.eye(3), -p[:,None]],[np.zeros((1,3)), np.ones((1,1))]]).T.flatten() for _, p in bones.values()], np.float32)
        extra["skins"] = [{"name": "rig", "joints": [1+i for i in range(len(names))], "skeleton": 1, "inverseBindMatrices": add(ibm, 5126, "MAT4")}]
        mesh_node["skin"] = 0
    ind = add(np.asarray(idx, np.uint32).flatten(), 5125, "SCALAR", 34963)
    doc = {"asset": {"version": "2.0", "generator": "ostrich-farm build_assets.py"}, "scene": 0, "scenes": [{"nodes": scene}], "nodes": nodes,
           "materials": [{"name": "farm", "pbrMetallicRoughness": {"metallicFactor": 0, "roughnessFactor": 0.9}}],
           "meshes": [{"name": name, "primitives": [{"attributes": attrs, "indices": ind, "material": 0}]}], "bufferViews": views, "accessors": acc, **extra}
    while len(blob) % 4: blob.append(0)
    doc["buffers"] = [{"byteLength": len(blob)}]
    j = json.dumps(doc, separators=(",", ":")).encode(); j += b" " * (-len(j) % 4)
    data = struct.pack("<III", 0x46546C67, 2, 28+len(j)+len(blob)) + struct.pack("<II", len(j), 0x4E4F534A) + j + struct.pack("<II", len(blob), 0x004E4942) + blob
    (OUT/f"{name}.glb").write_bytes(data)
    print(f"{name:14s} {len(idx):6d} triangles  {len(data)//1024:5d} KB")

# ---------------------------------------------------------------- flat-shaded prop builder
def srgb(h):
    c = np.array([int(h[i:i+2], 16) for i in (1,3,5)])/255
    return np.where(c <= .04045, c/12.92, ((c+.055)/1.055)**2.4)

class Prop:
    def __init__(s): s.p, s.n, s.c = [], [], []
    def tris(s, tri, col):
        for k, t in enumerate(tri):
            n = np.cross(t[1]-t[0], t[2]-t[0]); l = np.linalg.norm(n)
            if l < 1e-10: continue
            s.p.extend(t); s.n.extend([n/l]*3)
            c = col(t.mean(0), n/l) if callable(col) else col
            s.c.extend([c]*3)
    def hull(s, pts, col):
        h = ConvexHull(pts, qhull_options="QJ Pp"); cen = pts.mean(0); out = []
        for f in h.simplices:
            t = pts[f]
            out.append(t if np.dot(np.cross(t[1]-t[0], t[2]-t[0]), t.mean(0)-cen) > 0 else t[::-1])
        s.tris(out, col)
    def box(s, c, size, col, r=None, bevel=.03, vary=.05):
        h = np.array(size)/2; b = min(bevel, h.min()*.6); pts = []
        for sx in (-1,1):
            for sy in (-1,1):
                for sz in (-1,1):
                    q = V(sx,sy,sz)
                    for k in range(3):
                        e = h-b; e = e.copy(); e[k] = h[k]; pts.append(q*e)
        pts = np.array(pts)
        if r is not None: pts = pts @ r.T
        col = (srgb(col) if isinstance(col, str) else col)*(1+rng.uniform(-vary, vary)*2)
        s.hull(pts+np.array(c, float), col)
    def beam(s, a, b, w, col, d=None):
        a, b = np.array(a, float), np.array(b, float); L = np.linalg.norm(b-a); z = (b-a)/L
        up = V(0,1,0) if abs(z[1]) < .95 else V(1,0,0)
        x = np.cross(up, z); x /= np.linalg.norm(x); y = np.cross(z, x)
        s.box((a+b)/2, (w, d or w, L), col, np.stack([x,y,z], 1), bevel=w*.15)
    def cyl(s, a, b, ra, rb, col, n=12):
        a, b = np.array(a, float), np.array(b, float); z = (b-a)/np.linalg.norm(b-a)
        x = np.cross(V(0,1,0) if abs(z[1]) < .9 else V(1,0,0), z); x /= np.linalg.norm(x); y = np.cross(z, x)
        t = np.arange(n)*2*math.pi/n; ring = np.outer(np.cos(t), x)+np.outer(np.sin(t), y)
        col = srgb(col) if isinstance(col, str) else col
        s.hull(np.vstack([a+ring*ra, b+ring*max(rb,1e-3)]), col)
    def blob(s, c, r, lo, hi, sub=2, rough=.12, squash=(1,1,1)):
        p, f = icosphere(sub); d = 1+rng.uniform(-rough, rough, len(p)); q = p*d[:,None]*np.array(squash)*r+np.array(c, float)
        lo, hi = srgb(lo), srgb(hi); y0, y1 = q[:,1].min(), q[:,1].max()
        s.tris([q[list(t)] for t in f], lambda m, n: (lo+(hi-lo)*np.clip((m[1]-y0)/(y1-y0)*.7+n[1]*.3, 0, 1))*rng.uniform(.94, 1.06))
    def save(s, name): write_glb(name, s.p, s.n, np.arange(len(s.p)).reshape(-1,3), color=np.clip(s.c, 0, 1))

def icosphere(sub):
    t = (1+5**.5)/2
    p = [V(*x)/math.hypot(1,t) for x in [(-1,t,0),(1,t,0),(-1,-t,0),(1,-t,0),(0,-1,t),(0,1,t),(0,-1,-t),(0,1,-t),(t,0,-1),(t,0,1),(-t,0,-1),(-t,0,1)]]
    f = [(0,11,5),(0,5,1),(0,1,7),(0,7,10),(0,10,11),(1,5,9),(5,11,4),(11,10,2),(10,7,6),(7,1,8),(3,9,4),(3,4,2),(3,2,6),(3,6,8),(3,8,9),(4,9,5),(2,4,11),(6,2,10),(8,6,7),(9,8,1)]
    for _ in range(sub):
        mid, g = {}, []
        def m(a, b):
            k = (min(a,b), max(a,b))
            if k not in mid: q = p[a]+p[b]; p.append(q/np.linalg.norm(q)); mid[k] = len(p)-1
            return mid[k]
        for a, b, c in f: x, y, z = m(a,b), m(b,c), m(c,a); g += [(a,x,z),(b,y,x),(c,z,y),(x,y,z)]
        f = g
    return np.array(p), f

WOOD, WOOD2, DARK, RED, WHITE, HAY, METAL, ROOF = "#9b7448", "#86623c", "#4d3a29", "#a43e30", "#ece4d4", "#d9b45a", "#8d989c", "#59504a"

def props():
    p = Prop()                                                            # fence: 2.5 m along X
    for x in (-1.25, 0): p.box((x,.62,0), (.16,1.3,.16), WOOD2, rot("z", rng.uniform(-2,2)))
    for y in (.38,.76,1.12): p.box((0,y,.1), (2.52,.15,.06), WOOD, rot("z", rng.uniform(-1.2,1.2)))
    p.save("fence")

    p = Prop()                                                            # gatepost
    p.box((0,1.15,0), (.28,2.4,.28), WOOD2); p.box((0,2.4,0), (.38,.12,.38), WHITE); p.save("gatepost")

    p = Prop()                                                            # barn 8 x 6, open front (+Z)
    W, D, H, R = 8., 6., 3.3, 5.6
    def planks(a, b, h0, h1, n):                                          # wall from a to b with a height profile
        a, b = np.array(a, float), np.array(b, float); yaw = math.degrees(math.atan2(-(b-a)[1], (b-a)[0])); w = np.linalg.norm(b-a)/n
        for i in range(n):
            t = (i+.5)/n; c = a+(b-a)*t; lo, hi = h0(t), h1(t)
            if hi-lo > .05: p.box((c[0],(lo+hi)/2,c[1]), (w*.985,hi-lo,.12), RED, rot("y", yaw), bevel=.012, vary=.07)
    gable = lambda t: H+(R-H)*(1-abs(t-.5)*2)
    planks((-W/2,-D/2), (W/2,-D/2), lambda t: 0, gable, 16)
    planks((-W/2,D/2), (-W/2,-D/2), lambda t: 0, lambda t: H, 11); planks((W/2,D/2), (W/2,-D/2), lambda t: 0, lambda t: H, 11)
    planks((-W/2,D/2), (W/2,D/2), lambda t: 3.0 if abs(t-.5) < .3 else 0, gable, 20)
    for sx in (-1,1):                                                     # roof
        L = math.hypot(W/2+.45, (R-H)*(W/2+.45)/(W/2)); ang = math.degrees(math.atan2(R-H, W/2))
        for i in range(7):
            z = -D/2-.4+(D+.8)*(i+.5)/7
            c = V(sx*(W/4+.22), (R+H)/2+.0, z); p.box(c+V(0,.06,0), (L,.14,(D+.8)/7*.98), ROOF, rot("z", -sx*ang), bevel=.03, vary=.08)
        p.beam((sx*2.4,0,D/2+.08), (sx*2.4,3.05,D/2+.08), .2, WHITE, .08)
        p.beam((sx*(W/2),0,D/2+.08), (sx*(W/2),H,D/2+.08), .22, WHITE, .1)
        p.beam((sx*(W/2+.1),H-.02,D/2+.12), (0,R+.05,D/2+.12), .22, WHITE, .1)
        p.box((sx*3.55,1.5,D/2+.24), (2.15,2.95,.1), RED)                 # doors slid open
        dx = 1.0
        for q in ((-1,-1),(-1,1)):
            p.beam((sx*3.55+q[0]*dx,1.5+q[1]*1.4,D/2+.32), (sx*3.55-q[0]*dx,1.5-q[1]*1.4,D/2+.32), .15, WHITE, .05)
        for a, b in (((-1,-1),(1,-1)),((-1,1),(1,1)),((-1,-1),(-1,1)),((1,-1),(1,1))):
            p.beam((sx*3.55+a[0]*dx,1.5+a[1]*1.4,D/2+.33), (sx*3.55+b[0]*dx,1.5+b[1]*1.4,D/2+.33), .15, WHITE, .05)
    p.beam((-2.5,3.05,D/2+.1), (2.5,3.05,D/2+.1), .2, WHITE, .1)
    p.box((0,4.2,D/2+.1), (1.1,1.0,.08), DARK)
    for a, b in (((-.6,3.7),(.6,3.7)),((-.6,4.7),(.6,4.7)),((-.6,3.7),(-.6,4.7)),((.6,3.7),(.6,4.7)),((0,3.7),(0,4.7)),((-.6,4.2),(.6,4.2))):
        p.beam((a[0],a[1],D/2+.17), (b[0],b[1],D/2+.17), .1, WHITE, .05)
    p.box((0,.03,0), (W-.3,.06,D-.3), "#a8874a", vary=0)
    for x, z in ((-3,-2.2),(-1.9,-2.3),(-2.5,-2.25)): p.box((x,.3 if x!=-2.5 else .88,z), (1.05,.55,.6), HAY)
    p.save("barn")

    p = Prop()                                                            # silo
    p.cyl((0,0,0), (0,8,0), 1.7, 1.7, "#b7bdbd", 18)
    for y in (1.2,2.8,4.4,6,7.6): p.cyl((0,y,0), (0,y+.14,0), 1.76, 1.76, METAL, 18)
    p.cyl((0,8,0), (0,9.4,0), 1.85, .25, RED, 18); p.save("silo")

    p = Prop()                                                            # windmill tower (rotor is separate)
    for sx in (-1,1):
        for sz in (-1,1): p.beam((sx*1.1,0,sz*1.1), (sx*.22,8,sz*.22), .15, WOOD2)
    for y0, y1 in ((0,2.4),(2.4,4.6),(4.6,6.6)):
        a, b = 1.1-.88*y0/8, 1.1-.88*y1/8
        for q in range(4):
            r = rot("y", 90*q); p.beam(r@V(-a,y0,a), r@V(b,y1,b), .07, WOOD); p.beam(r@V(-b,y1,b), r@V(b,y1,b), .09, WOOD)
    p.box((0,8.1,-.1), (.5,.45,1.0), METAL); p.box((0,8.1,-1.3), (.06,1.0,1.4), RED); p.save("windmill")
    p = Prop()
    for i in range(12):
        r = rot("z", 30*i); p.box(r@V(0,1.05,0), (.36,1.45,.04), "#dfe3e0", r@rot("y",28), bevel=.01)
    p.cyl((0,0,-.12), (0,0,.14), .22, .16, RED); p.save("windmill_rotor")

    p = Prop()                                                            # feed trough 5 m
    for x in (-2.1,0,2.1):
        for z in (-.3,.3): p.beam((x,0,z*1.2), (x,.62,z*.8), .12, WOOD2)
    p.box((0,.48,0), (5,.08,.6), WOOD2)
    for z in (-1,1): p.box((0,.66,z*.36), (5.06,.4,.08), WOOD, rot("x", z*14))
    for x in (-2.5,2.5): p.box((x,.64,0), (.08,.42,.8), WOOD)
    for i in range(46): p.box((rng.uniform(-2.35,2.35),rng.uniform(.64,.76),rng.uniform(-.22,.22)), (.32,.12,.24), "#cfa24a", rot("y",rng.uniform(0,180)), vary=.12)
    p.save("feed_trough")

    p = Prop()                                                            # water trough 2.6 m
    p.box((0,.32,0), (2.6,.1,.9), METAL)
    for z in (-1,1): p.box((0,.5,z*.46), (2.7,.5,.09), METAL)
    for x in (-1,1): p.box((x*1.32,.5,0), (.09,.5,.95), METAL); p.box((x*.95,.14,0), (.16,.3,.8), WOOD2)
    p.box((0,.62,0), (2.56,.04,.84), "#6fb3c9", vary=0); p.save("water_trough")

    p = Prop()                                                            # hay rack
    for sx in (-1,1):
        for sz in (-1,1): p.beam((sx*1.2,0,sz*.45), (sx*1.2,1.25,sz*.45), .12, WOOD2)
    for z in (-1,1):
        p.beam((-1.3,1.2,z*.45), (1.3,1.2,z*.45), .1, WOOD); p.beam((-1.3,.45,z*.3), (1.3,.45,z*.3), .1, WOOD)
        for x in np.linspace(-1.1,1.1,8): p.beam((x,.45,z*.3), (x,1.2,z*.45), .05, WOOD)
    p.blob((0,.95,0), .5, "#b58f3c", "#e6c66e", 2, .18, (2.3,.95,.85)); p.save("hay_rack")

    p = Prop(); p.box((0,.35,0), (1.25,.68,.75), HAY, bevel=.07)          # hay bale
    for x in (-.32,.32): p.box((x,.35,0), (.05,.71,.78), "#8f6f35", bevel=.01)
    for _ in range(26): p.box((rng.uniform(-.6,.6),rng.uniform(.05,.72),rng.choice([-1,1])*.375), (.18,.03,.03), "#efd183", rot("z",rng.uniform(-40,40)), bevel=.005)
    p.save("hay_bale")
    p = Prop(); p.cyl((-.62,.7,0), (.62,.7,0), .7, .7, HAY, 20)           # round bale
    for x in (-.35,0,.35): p.cyl((x-.025,.7,0), (x+.025,.7,0), .712, .712, "#a98440", 20)
    p.save("hay_round")

    p = Prop(); p.box((0,.5,0), (.92,.92,.92), "#a27c4d")                 # crate
    for s1 in (-1,1):
        for s2 in (-1,1):
            p.beam((s1*.46,.04,s2*.46), (s1*.46,.96,s2*.46), .13, WOOD2); p.beam((-.5,.5+s1*.44,s2*.46), (.5,.5+s1*.44,s2*.46), .12, WOOD2); p.beam((s2*.46,.5+s1*.44,-.5), (s2*.46,.5+s1*.44,.5), .12, WOOD2)
        p.beam((-.4,.1,s1*.48), (.4,.9,s1*.48), .11, WOOD, .05); p.beam((s1*.48,.1,-.4), (s1*.48,.9,.4), .05, WOOD, .11)
    p.save("crate")

    p = Prop()                                                            # barrel
    for y0, y1, a, b in ((0,.3,.34,.42),(.3,.7,.42,.42),(.7,1,.42,.34)): p.cyl((0,y0,0), (0,y1,0), a, b, "#93663a", 14)
    for y, r in ((.12,.385),(.32,.435),(.68,.435),(.88,.385)): p.cyl((0,y-.03,0), (0,y+.03,0), r, r, "#5b5f61", 14)
    p.save("barrel")

    p = Prop(); G = "#3f7d46"                                             # tractor, facing +Z
    p.box((0,1.0,.75), (.85,.75,1.7), G, bevel=.1); p.box((0,.75,-.45), (1.0,.5,1.1), G, bevel=.08)
    p.box((0,1.2,-.75), (.65,.12,.6), DARK); p.box((0,1.5,-1.02), (.65,.6,.1), DARK, rot("x",-10))
    for sx in (-1,1):
        p.cyl((sx*.55,.85,-.75), (sx*.98,.85,-.75), .85, .85, "#34312f", 20); p.cyl((sx*.9,.85,-.75), (sx*1.0,.85,-.75), .5, .46, "#e0b13e", 14)
        p.cyl((sx*.5,.45,1.2), (sx*.78,.45,1.2), .45, .45, "#34312f", 16); p.cyl((sx*.72,.45,1.2), (sx*.8,.45,1.2), .26, .24, "#e0b13e", 12)
        p.box((sx*.77,1.72,-.75), (.5,.08,1.2), G, bevel=.03); p.box((sx*.28,1.15,1.6), (.17,.17,.06), "#f3e9bd")
        p.beam((sx*.45,1.0,-1.1), (sx*.45,2.5,-1.0), .07, DARK); p.beam((sx*.45,1.3,.15), (sx*.45,2.5,.05), .07, DARK)
    p.box((0,2.55,-.48), (1.25,.09,1.45), G); p.cyl((.25,1.3,1.1), (.25,2.1,1.1), .05, .05, METAL, 8)
    p.cyl((0,1.45,.02), (0,1.5,-.02), .2, .2, DARK, 12); p.box((0,1.0,1.61), (.6,.5,.04), "#2f3331"); p.save("tractor")

    p = Prop()                                                            # scarecrow
    p.beam((0,0,0), (0,2.2,0), .1, WOOD2); p.beam((-.85,1.55,0), (.85,1.55,0), .08, WOOD2)
    p.box((0,1.25,0), (.55,.8,.3), "#4c6f94", bevel=.08)
    for s1 in (-1,1): p.box((s1*.5,1.53,0), (.55,.2,.2), "#4c6f94", bevel=.05); p.box((s1*.86,1.5,0), (.16,.12,.16), HAY)
    p.box((0,1.42,.17), (.22,.2,.04), RED, rot("z",12)); p.blob((0,1.98,0), .23, "#c9a468", "#e2c48c", 1, .05)
    p.cyl((0,2.1,0), (0,2.13,0), .42, .42, "#b48a3c", 12); p.cyl((0,2.12,0), (0,2.42,0), .24, .13, "#b48a3c", 10)
    for s1 in (-1,1): p.box((s1*.08,2.0,.21), (.05,.05,.03), DARK)
    p.save("scarecrow")

    p = Prop()                                                            # sign
    for x in (-.8,.8): p.beam((x,0,0), (x,2.0,0), .13, WOOD2)
    for i, y in enumerate((1.25,1.52,1.79)): p.box((0,y,.09), (2.1,.25,.07), WOOD, rot("z",rng.uniform(-1,1)))
    p.save("sign")

    p = Prop()                                                            # broadleaf tree
    p.cyl((0,0,0), (.08,2.3,0), .3, .19, "#6d5138", 9); p.cyl((.05,1.7,0), (.9,2.9,.2), .12, .07, "#6d5138", 7); p.cyl((.05,1.6,0), (-.8,2.8,-.2), .12, .07, "#6d5138", 7)
    for c, r in (((0,3.9,0),1.5),((1.05,3.2,.3),1.0),((-1.05,3.1,-.2),1.05),((.1,3.0,1.0),.95),((-.1,3.2,-1.0),.95)): p.blob(c, r, "#4a7038", "#93b454", 2, .09)
    p.save("tree_broad")
    p = Prop(); p.cyl((0,0,0), (0,1.2,0), .24, .2, "#6d5138", 8)          # cypress-like tree
    p.blob((0,3.4,0), 1, "#3d6237", "#7fa04c", 2, .08, (1.0,2.7,1.0)); p.save("tree_tall")
    p = Prop()
    for c, r in (((0,.45,0),.65),((.55,.35,.15),.45),((-.5,.33,-.1),.48)): p.blob(c, r, "#4d7339", "#9ab95a", 1, .1)
    p.save("bush")
    p = Prop(); p.blob((0,.22,0), .55, "#7f7b73", "#b3aea2", 1, .14, (1.15,.7,.9)); p.save("rock")
    p = Prop()
    for i in range(7):
        x, z, h = rng.uniform(-.35,.35), rng.uniform(-.35,.35), rng.uniform(.22,.4); p.beam((x,0,z), (x,h,z), .02, "#5d8a3f")
        c = ["#f2efe4","#eec64d","#d9705f"][i%3]
        for k in range(5): p.box((x+.055*math.cos(k*1.257),h,z+.055*math.sin(k*1.257)), (.07,.025,.07), c, rot("y",k*72), bevel=.01)
        p.box((x,h+.02,z), (.05,.03,.05), "#d79a2b", bevel=.01)
    p.save("flowers")
    p = Prop()                                                            # cloud
    for c, r in (((0,0,0),1.6),((1.7,-.2,.2),1.15),((-1.7,-.25,-.1),1.2),((.7,.6,-.3),1.1),((-2.8,-.5,0),.7),((2.8,-.5,0),.7)): p.blob(c, r, "#dfe6ec", "#ffffff", 2, .05, (1.15,.75,1))
    p.save("cloud")

# ---------------------------------------------------------------- ostrich
# Colour regions, read by ostrich.gdshader from UV.x. UV.y is a light/dark multiplier (0.5 = neutral).
FEATHER, PLUME, NECK, LEG, BEAK, EYE, GLINT, DOWN, CLAW, CREST = range(10)

BONES = {
    "root": (None, V(0,0,0)), "body": ("root", V(0,1.32,0)),
    "neck1": ("body", V(0,1.55,.44)), "neck2": ("neck1", V(0,1.80,.63)), "neck3": ("neck2", V(0,2.08,.70)), "neck4": ("neck3", V(0,2.36,.69)),
    "head": ("neck4", V(0,2.60,.72)), "jaw": ("head", V(0,2.60,.80)), "lid": ("head", V(0,2.70,.78)),
    "tail": ("body", V(0,1.55,-.58)),
}
for s_, sx_ in (("L",1),("R",-1)):
    BONES.update({f"wing{s_}": ("body", V(sx_*.40,1.62,.22)), f"tip{s_}": (f"wing{s_}", V(sx_*.50,1.48,-.18)),
        f"thigh{s_}": ("body", V(sx_*.22,1.24,.02)), f"shin{s_}": (f"thigh{s_}", V(sx_*.22,.98,.24)),
        f"foot{s_}": (f"shin{s_}", V(sx_*.22,.53,-.10)), f"toe{s_}": (f"foot{s_}", V(sx_*.22,.07,.04))})
BI = {n: i for i, n in enumerate(BONES)}

class Rigged:
    def __init__(s): s.p, s.f, s.uv, s.j, s.w, s.n = [], [], [], [], [], []
    def add(s, pts, faces, region, shade, weight):
        """weight: bone name, or function(point) -> {bone: weight}"""
        base = len(s.p); pts = np.asarray(pts, float); nrm = np.zeros_like(pts)
        for a, b, c in faces:
            n = np.cross(pts[b]-pts[a], pts[c]-pts[a]); nrm[a] += n; nrm[b] += n; nrm[c] += n
        nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
        for i, q in enumerate(pts):
            w = {weight: 1.} if isinstance(weight, str) else weight(q)
            it = sorted(w.items(), key=lambda kv: -kv[1])[:4]; tot = sum(v for _, v in it)
            it += [(it[0][0], 0.)]*(4-len(it))
            s.p.append(q); s.n.append(nrm[i]); s.uv.append(((region+.5)/16, shade(q, nrm[i]) if callable(shade) else shade))
            s.j.append([BI[b] for b, _ in it]); s.w.append([v/tot for _, v in it])
        s.f += [(a+base, b+base, c+base) for a, b, c in faces]
    def loft(s, centers, radii, region, shade, weight, seg=12):
        """Tube through centers; radii are (half width, half height) per ring. Both ends are closed."""
        c = np.asarray(centers, float); n = len(c); pts = []
        for i in range(n):
            t = c[min(i+1,n-1)]-c[max(i-1,0)]; t /= np.linalg.norm(t); x = V(1,0,0)-t*t[0]; x /= np.linalg.norm(x); y = np.cross(t, x)
            a = np.arange(seg)*2*math.pi/seg; pts.append(c[i]+np.outer(np.cos(a)*radii[i][0], x)+np.outer(np.sin(a)*radii[i][1], y))
        pts = np.vstack(pts+[c[:1], c[-1:]]); f = []
        for i in range(n-1):
            for k in range(seg):
                a, b = i*seg+k, i*seg+(k+1)%seg; f += [(a,b,b+seg), (a,b+seg,a+seg)]
        for k in range(seg): f += [(n*seg,(k+1)%seg,k), (n*seg+1,(n-1)*seg+k,(n-1)*seg+(k+1)%seg)]
        s.add(pts, f, region, shade, weight)
    def ball(s, c, r, region, shade, weight, sub=1):
        p, f = icosphere(sub); s.add(p*np.array(r)+np.array(c), f, region, shade, weight)
    def feather(s, base, direction, normal, length, width, curl, region, shade, weight, thick=.022):
        """Closed leaf shape that is wide in the middle and droops by curl towards the tip."""
        d = np.array(direction, float); d /= np.linalg.norm(d); n = np.array(normal, float); n -= d*np.dot(n, d); n /= np.linalg.norm(n); x = np.cross(n, d)
        prof = [(0,.45),(.3,.92),(.62,1.),(.86,.68),(1.,.12)]; top, bot = [], []
        for t, w in prof:
            c = np.array(base)+d*length*t-n*curl*length*t*t; h = width/2*w
            top.append([c-x*h, c+n*thick*(1.2-t), c+x*h]); bot.append(c-n*thick*(1.2-t)*.6)
        pts = [q for r in top for q in r]+bot; f = []; m = len(prof)
        for i in range(m-1):
            a, b = i*3, i*3+3
            f += [(a,a+1,b+1),(a,b+1,b),(a+1,a+2,b+2),(a+1,b+2,b+1),(a,b,m*3+i+1),(a,m*3+i+1,m*3+i),(a+2,m*3+i,m*3+i+1),(a+2,m*3+i+1,b+2)]
        f += [(0,m*3,1),(1,m*3,2)]
        L = float(length); b0 = np.array(base)
        s.add(pts, [(a, c, b) for a, b, c in f], region, lambda q, nn: float(np.clip(shade+.13*(np.dot(q-b0, d)/L-.45), .05, .95)), weight)

chain = ["body","neck1","neck2","neck3","neck4","head"]; joints = [BONES[b][1] for b in chain[1:]]
def neck_w(q):                                                        # smooth blend across each joint
    pts = np.array(joints); t = None; best = 9e9
    for i in range(len(pts)-1):
        d = pts[i+1]-pts[i]; u = np.clip(np.dot(q-pts[i], d)/np.dot(d, d), 0, 1); e = np.linalg.norm(pts[i]+d*u-q)
        if e < best: best, t = e, i+u
    t = np.clip(t+.5, 0, 4.999); i = int(t); fr = t-i; fr = fr*fr*(3-2*fr)
    return {chain[i]: 1-fr, chain[i+1]: fr}

def neck_path():
    """Centre line and radius of the bare neck, from the chest up to the head."""
    path = [V(0,1.44,.30)]+joints; dense = []
    for i in range(len(path)-1):
        p0, p1, p2, p3 = path[max(i-1,0)], path[i], path[i+1], path[min(i+2,len(path)-1)]
        for t in np.arange(0, 1, .25): dense.append(.5*((2*p1)+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t*t+(-p0+3*p1-3*p2+p3)*t**3))
    dense.append(path[-1]+V(0,.03,.02)); u = np.linspace(0, 1, len(dense)); r = .155-.085*np.minimum(1, u*1.35)+.012*np.maximum(0, u-.75)*4
    return dense, r

def ostrich():
    m = Rigged()
    # Body: a rounded egg, highest over the hips, tapering into the neck base.
    zs = np.array([-.70,-.62,-.46,-.24,0,.22,.40,.53,.60]); ys = np.array([1.52,1.50,1.46,1.42,1.40,1.41,1.45,1.50,1.53])
    rx = np.array([.05,.20,.34,.43,.46,.42,.32,.20,.10]); ry = np.array([.05,.18,.31,.39,.41,.37,.29,.19,.10])
    m.loft([(0,y,z) for y, z in zip(ys, zs)], list(zip(rx, ry)), FEATHER, lambda q, n: float(np.clip(.44+n[1]*.12, 0, 1)), "body", 16)
    # Shaggy coat: rows of overlapping feathers following the body surface.
    for row, (z0, lift) in enumerate(((.34,.0),(.12,.01),(-.12,.02),(-.34,.02))):
        i = int(np.clip(np.searchsorted(zs, z0), 1, len(zs)-1)); t = (z0-zs[i-1])/(zs[i]-zs[i-1])
        w, h, y = (a[i-1]+(a[i]-a[i-1])*t for a in (rx, ry, ys))
        for k in range(15):
            a = math.radians(-128+256*(k+.5*(row%2))/14)                  # around the back, open underneath
            n = V(math.sin(a), math.cos(a), 0); q = V(math.sin(a)*w, y+math.cos(a)*h, z0)
            m.feather(q-n*.03, V(n[0]*.18,-.16-.35*abs(math.sin(a)),-1), n, .42+rng.uniform(-.04,.05), .20, .10, FEATHER, .5+rng.uniform(-.07,.07), "body")
    for k in range(12):                                                   # fringe over the thighs
        for sx in (-1,1):
            z = -.42+.72*k/11; m.feather((sx*(.30+.05*math.sin(k)),1.22,z), V(sx*.18,-1,-.25), V(sx,.1,0), .30+rng.uniform(-.03,.05), .17, .05, FEATHER, .40+rng.uniform(-.05,.05), "body")
    # Down collar where the bare neck leaves the feathers.
    for k in range(14):
        a = 2*math.pi*k/14; n = V(math.cos(a), math.sin(a)*.8, .35); m.feather(V(math.cos(a)*.13,1.60+math.sin(a)*.12,.52), V(math.cos(a)*.7,math.sin(a)*.5-.25,-.75), n, .24, .15, .16, DOWN, .55, lambda q: {"body": .6, "neck1": .4})
    # Neck, head and beak.
    dense, r = neck_path()
    m.loft(dense, [(a, a*1.05) for a in r], NECK, lambda q, n: float(np.clip(.47+.06*n[1]+.04*math.sin(q[1]*60), 0, 1)), neck_w, 12)
    m.loft([(0,2.655,.60),(0,2.665,.63),(0,2.675,.70),(0,2.67,.79),(0,2.645,.88),(0,2.63,.93)], [(.03,.03),(.085,.075),(.125,.112),(.125,.112),(.085,.075),(.055,.045)], NECK, .52, "head", 14)
    m.loft([(0,2.650,.86),(0,2.643,.95),(0,2.625,1.05),(0,2.600,1.13),(0,2.585,1.155)], [(.092,.040),(.088,.036),(.076,.029),(.050,.020),(.018,.010)], BEAK, .54, "head", 10)
    m.loft([(0,2.606,.84),(0,2.598,.94),(0,2.587,1.04),(0,2.574,1.115),(0,2.570,1.13)], [(.080,.022),(.078,.022),(.066,.018),(.040,.013),(.014,.007)], BEAK, .40, "jaw", 10)
    for sx in (-1,1):
        m.ball((sx*.105,2.700,.775), (.040,.056,.056), EYE, .5, "head"); m.ball((sx*.137,2.722,.796), (.012,.016,.016), GLINT, .5, "head", 1)
        # The lid sits behind the eye and is scaled over it by the "lid" bone.
        m.ball((sx*.108,2.700,.775), (.046,.062,.062), NECK, .42, "lid")
        m.ball((sx*.05,2.665,.935), (.012,.008,.02), EYE, .5, "head", 1)
        for k in range(4):                                                # lashes
            m.feather((sx*.135,2.742,.735+.025*k), V(sx*1.,.75,(k-1.5)*.35), V(0,1,0), .055, .016, .2, EYE, .5, "head", .004)
    for k in range(9):                                                    # crown tuft
        a = (k-4)/4; m.feather((a*.05,2.775,.68), V(a*.8,1,-.5+.2*(k%2)), V(0,.4,1), .13+.03*(k%3), .03, .15, CREST, .5, "head", .006)
    # Wings: a feathered shoulder with pale plumes at the tip.
    for s, sx in (("L",1),("R",-1)):
        W, T = f"wing{s}", f"tip{s}"
        def ww(q, W=W, T=T): t = float(np.clip((.10-q[2])/.35, 0, 1)); return {W: 1-t, T: t}
        m.loft([(sx*.40,1.60,.34),(sx*.44,1.58,.22),(sx*.475,1.53,.02),(sx*.47,1.47,-.18),(sx*.45,1.43,-.32)], [(.03,.05),(.07,.17),(.075,.22),(.06,.17),(.02,.05)], FEATHER, .47, ww, 10)
        for k in range(6): m.feather((sx*(.49+.01*(k%2)),1.60-.055*k,.10-.02*k), V(sx*.10,-.30-.05*k,-1), V(sx,.25,0), .50, .17, .02, FEATHER, .50+rng.uniform(-.06,.06), ww)
        for k in range(8): m.feather((sx*(.485+.012*(k%2)),1.56-.045*k,-.14-.012*k), V(sx*.16,-.32-.10*k,-1), V(sx,.25,0), .50+.03*(k%3), .16, .10, PLUME, .50+rng.uniform(-.05,.05), T)
    # Tail: an upturned fan of plumes.
    for ring, (n, el, L) in enumerate(((9,38,.50),(8,14,.50),(6,-14,.42))):
        for k in range(n):
            a = math.radians(-62+124*k/(n-1)); e = math.radians(el+rng.uniform(-4,4))
            d = V(math.sin(a)*math.cos(e)*.8, math.sin(e), -math.cos(a)*math.cos(e)); m.feather((math.sin(a)*.13,1.54-.05*ring,-.55-.02*ring), d, V(math.sin(a)*.3,1,.35), L+rng.uniform(-.04,.04), .20, .30, PLUME, .52-.03*ring+rng.uniform(-.04,.04), "tail")
    # Legs: feathered drumstick, bare shank, two toes.
    for s, sx in (("L",1),("R",-1)):
        h, k, a, t = (BONES[f"{b}{s}"][1] for b in ("thigh","shin","foot","toe"))
        def lw(q, s=s, k=k, a=a):
            u = float(np.clip((k[1]-q[1])/.16+.5, 0, 1)); v = float(np.clip((a[1]-q[1])/.09+.5, 0, 1))
            return {f"thigh{s}": (1-u), f"shin{s}": u*(1-v), f"foot{s}": u*v+1e-6}
        m.loft([h+V(0,.10,-.03), h, h*.5+k*.5, k+V(0,.0,-.02), k*.72+a*.28, k*.45+a*.55], [(.06,.09),(.155,.20),(.165,.20),(.135,.155),(.095,.105),(.05,.055)], LEG, .47, lw, 12)
        m.loft([k*.55+a*.45, k*.2+a*.8, a+V(0,.03,.0), a+V(0,-.03,0), a*.75+t*.25, a*.3+t*.7, t+V(0,.02,0)], [(.056,.060),(.044,.047),(.056,.060),(.054,.056),(.040,.043),(.037,.040),(.045,.048)], LEG, lambda q, n: .5+.05*math.sin(q[1]*70), lw, 10)
        T = f"toe{s}"
        m.loft([t+V(0,.03,-.05), t+V(0,.005,.03), t+V(0,-.015,.14), t+V(0,-.035,.24), t+V(0,-.045,.29)], [(.035,.03),(.062,.048),(.052,.038),(.044,.030),(.022,.018)], LEG, .47, T, 10)
        m.loft([t+V(0,-.03,.265), t+V(0,-.04,.32), t+V(0,-.06,.365)], [(.026,.020),(.018,.014),(.004,.004)], CLAW, .5, T, 8)
        m.loft([t+V(sx*.02,.005,.0), t+V(sx*.065,-.02,.08), t+V(sx*.095,-.04,.15), t+V(sx*.105,-.05,.18)], [(.03,.03),(.032,.026),(.026,.021),(.010,.009)], LEG, .45, T, 8)
    write_glb("ostrich", m.p, m.n, m.f, uv=m.uv, joints=m.j, weights=m.w, bones=BONES)

# ---------------------------------------------------------------- other looks of the ostrich
# Same bones as ostrich.glb, so every pose fits. Two more colour regions: bare bone, and the light in the eye sockets.
BONE, GLOW = 10, 11

def leg_weights(s):
    k, a = BONES[f"shin{s}"][1], BONES[f"foot{s}"][1]
    def lw(q):
        u = float(np.clip((k[1]-q[1])/.16+.5, 0, 1)); v = float(np.clip((a[1]-q[1])/.09+.5, 0, 1))
        return {f"thigh{s}": (1-u), f"shin{s}": u*(1-v), f"foot{s}": u*v+1e-6}
    return lw

def wing_weights(s):
    def ww(q): t = float(np.clip((.10-q[2])/.35, 0, 1)); return {f"wing{s}": 1-t, f"tip{s}": t}
    return ww

def ostrich_low():
    """Few large faces. Used for paper, balloons and the wire frame."""
    m = Rigged()
    def leaf(base, d, n, length, width, region, shade, weight, thick=.05, curl=.12):
        d = np.array(d, float); d /= np.linalg.norm(d); n = np.array(n, float); n -= d*np.dot(n, d); n /= np.linalg.norm(n); x = np.cross(n, d); b = np.array(base, float); c = b+d*length*.5-n*curl*length*.3; t = b+d*length-n*curl*length
        pts = [b-x*width*.22, b+x*width*.22, c-x*width*.5, c+x*width*.5, c+n*thick, c-n*thick*.6, t]
        m.add(pts, [(1,0,4),(4,0,2),(3,1,4),(4,2,6),(3,4,6),(0,1,5),(2,0,5),(1,3,5),(6,2,5),(3,6,5)], region, shade, weight)
    m.loft([(0,1.52,-.66),(0,1.47,-.44),(0,1.42,-.12),(0,1.42,.22),(0,1.50,.50)], [(.12,.12),(.36,.33),(.47,.42),(.42,.37),(.18,.18)], FEATHER, lambda q, n: float(np.clip(.44+n[1]*.12, 0, 1)), "body", 8)
    path = [V(0,1.46,.36)]+joints+[V(0,2.64,.74)]; m.loft(path, [(r, r) for r in (.165,.135,.105,.085,.074,.072,.066)], NECK, .48, neck_w, 6)
    m.loft([(0,2.655,.60),(0,2.68,.70),(0,2.665,.82),(0,2.63,.93)], [(.05,.045),(.13,.115),(.118,.105),(.055,.045)], NECK, .53, "head", 8)
    m.loft([(0,2.650,.87),(0,2.630,1.02),(0,2.585,1.155)], [(.092,.040),(.080,.032),(.016,.010)], BEAK, .54, "head", 6); m.loft([(0,2.606,.85),(0,2.590,1.00),(0,2.570,1.13)], [(.080,.022),(.070,.019),(.014,.007)], BEAK, .40, "jaw", 6)
    for sx in (-1,1):
        p = V(sx*.112,2.70,.775); m.add([p+V(0,.055,0), p+V(0,0,.055), p+V(0,-.055,0), p+V(0,0,-.055), p+V(sx*.035,0,0), p-V(sx*.03,0,0)], [(0,1,4),(1,2,4),(2,3,4),(3,0,4),(1,0,5),(2,1,5),(3,2,5),(0,3,5)] if sx > 0 else [(1,0,4),(2,1,4),(3,2,4),(0,3,4),(0,1,5),(1,2,5),(2,3,5),(3,0,5)], EYE, .5, "head")
        m.ball((sx*.142,2.722,.796), (.012,.017,.017), GLINT, .5, "head", 0); m.ball((sx*.108,2.700,.775), (.050,.066,.066), NECK, .42, "lid", 0)
    for k in range(3): leaf((.05*(k-1),2.77,.68), V(.6*(k-1),1,-.4), V(0,.4,1), .17, .07, CREST, .5, "head", .012)
    for s, sx in (("L",1),("R",-1)):
        ww = wing_weights(s); m.loft([(sx*.40,1.60,.36),(sx*.455,1.57,.16),(sx*.475,1.50,-.10),(sx*.45,1.43,-.34)], [(.02,.04),(.075,.20),(.07,.20),(.02,.05)], FEATHER, .50, ww, 6)
        for k in range(4): leaf((sx*.485,1.58-.09*k,-.12-.02*k), V(sx*.16,-.30-.18*k,-1), V(sx,.25,0), .56, .24, PLUME, .52-.03*k, f"tip{s}")
        h, k_, a, t = (BONES[f"{b}{s}"][1] for b in ("thigh","shin","foot","toe")); lw = leg_weights(s)
        m.loft([h+V(0,.12,-.03), h*.6+k_*.4, k_+V(0,0,-.02), k_*.45+a*.55, a+V(0,.03,0), a+V(0,-.03,0), a*.4+t*.6, t+V(0,.02,0)], [(.10,.13),(.165,.20),(.14,.16),(.055,.060),(.056,.060),(.052,.055),(.038,.041),(.045,.048)], LEG, .47, lw, 6)
        m.loft([t+V(0,.03,-.05), t+V(0,-.005,.10), t+V(0,-.045,.33)], [(.035,.03),(.062,.045),(.012,.010)], LEG, .47, f"toe{s}", 6); m.loft([t+V(sx*.02,.005,0), t+V(sx*.07,-.02,.09), t+V(sx*.105,-.05,.19)], [(.03,.03),(.032,.024),(.008,.007)], LEG, .45, f"toe{s}", 6)
    for k in range(5):
        a = math.radians(-56+28*k); e = math.radians(34 if k % 2 == 0 else 20); leaf((math.sin(a)*.12,1.55,-.52), V(math.sin(a)*math.cos(e)*.8, math.sin(e), -math.cos(a)*math.cos(e)), V(math.sin(a)*.3,1,.35), .55, .30, PLUME, .54-.02*(k%2), "tail", .05, .25)
    write_glb("ostrich_low", m.p, m.n, m.f, uv=m.uv, joints=m.j, weights=m.w, bones=BONES)

def ostrich_skeleton():
    m = Rigged()
    def bone(a, b, r, weight, end=1.7, seg=7, bend=None):
        a, b = np.array(a, float), np.array(b, float); mid = (a+b)/2+(np.array(bend, float) if bend is not None else 0)
        pts = [a, a*.86+b*.14, a*.62+b*.38, mid, a*.38+b*.62, a*.14+b*.86, b]; pts[2] += (mid-(a+b)/2)*.8; pts[4] += (mid-(a+b)/2)*.8
        m.loft(pts, [(r*x, r*x) for x in (end*.8, end, 1.05, .9, 1.05, end, end*.8)], BONE, lambda q, n: float(np.clip(.52+.08*n[1], 0, 1)), weight, seg)
    def tube(pts, r, weight, seg=6): m.loft(pts, [(x, x) for x in (r if hasattr(r, "__len__") else [r]*len(pts))], BONE, .50, weight, seg)
    # Spine with small spikes, hips and breastbone.
    zs = np.linspace(-.62, .42, 14)
    for z in zs:
        y = 1.66-.16*((z+.05)/.6)**2; m.ball((0,y,z), (.050,.048,.036), BONE, .53, "body"); m.loft([(0,y+.02,z),(0,y+.075,z-.015),(0,y+.105,z-.03)], [(.018,.024),(.014,.018),(.005,.006)], BONE, .56, "body", 5)
    for sx in (-1,1):
        m.loft([(sx*.05,1.60,.02),(sx*.14,1.55,-.10),(sx*.19,1.45,-.26),(sx*.15,1.36,-.48),(sx*.06,1.36,-.62)], [(.03,.05),(.045,.10),(.035,.09),(.025,.05),(.012,.02)], BONE, .48, "body", 7)
        for k, z in enumerate(np.linspace(-.02, .40, 6)):                  # ribs
            w = .37-.10*max(0, (z-.18)/.22)**1.5; y = 1.63-.16*((z+.05)/.6)**2; low = 1.13+.10*max(0, (z-.10)/.3); a = np.linspace(0, 1, 8); mid, half = (y+low)/2, (y-low)/2
            tube([(sx*(w*math.sin(t*math.pi*.92)+.012), mid+half*math.cos(t*math.pi*.92), z+.13*math.sin(t*math.pi*.8)) for t in a], [.020,.020,.019,.018,.017,.016,.016,.015], "body", 5)
    m.loft([(0,1.13,-.02),(0,1.09,.14),(0,1.11,.34),(0,1.19,.50)], [(.04,.015),(.11,.028),(.10,.028),(.03,.015)], BONE, .50, "body", 8)
    dense, r = neck_path(); dense = np.array(dense); d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(dense, axis=0), axis=1))]); n = 19
    for i, u in enumerate(np.linspace(.03, d[-1]-.03, n)):                # neck vertebrae
        q = np.array([np.interp(u, d, dense[:, k]) for k in range(3)]); t = np.array([np.interp(min(u+.02, d[-1]), d, dense[:, k]) for k in range(3)])-q; t /= np.linalg.norm(t); k = 1-.35*i/n
        m.loft([q-t*.024, q, q+t*.024], [(.030*k,.030*k),(.050*k,.046*k),(.032*k,.032*k)], BONE, .53, neck_w, 7); up = np.cross(t, V(1,0,0)); m.loft([q-up*.02, q-up*.075*k], [(.014,.014),(.005,.005)], BONE, .50, neck_w, 5)
        for sx in (-1,1): m.loft([q+V(sx*.02,0,0), q+V(sx*.075*k,0,0)-t*.012], [(.014,.016),(.006,.007)], BONE, .47, neck_w, 5)
    # Skull.
    m.loft([(0,2.66,.59),(0,2.675,.63),(0,2.69,.70),(0,2.675,.78),(0,2.65,.87),(0,2.63,.93)], [(.03,.03),(.085,.07),(.112,.095),(.098,.085),(.070,.055),(.052,.036)], BONE, .54, "head", 12)
    m.loft([(0,2.650,.88),(0,2.640,.97),(0,2.622,1.06),(0,2.585,1.15)], [(.075,.034),(.074,.030),(.060,.024),(.014,.009)], BEAK, .54, "head", 9); m.loft([(0,2.606,.72),(0,2.592,.86),(0,2.585,1.02),(0,2.570,1.13)], [(.088,.014),(.080,.018),(.062,.016),(.012,.007)], BEAK, .42, "jaw", 9)
    for sx in (-1,1):
        m.ball((sx*.085,2.700,.775), (.040,.062,.062), EYE, .5, "head"); m.ball((sx*.112,2.702,.780), (.020,.026,.026), GLOW, .5, "head"); m.ball((sx*.100,2.700,.775), (.040,.066,.066), BONE, .44, "lid"); m.ball((sx*.050,2.664,.945), (.010,.008,.022), EYE, .5, "head", 0)
    for s, sx in (("L",1),("R",-1)):
        a, b = BONES[f"wing{s}"][1], BONES[f"tip{s}"][1]; W, T = f"wing{s}", f"tip{s}"; bone((sx*.10,1.60,.34), a+V(0,0,.02), .020, "body", 1.5); m.loft([(sx*.38,1.62,.24),(sx*.22,1.63,.10),(sx*.13,1.62,-.10)], [(.02,.03),(.015,.045),(.008,.02)], BONE, .48, "body", 6)
        bone(a, b, .026, W); c = b+V(sx*.02,-.10,-.24); bone(b+V(sx*.012,0,0), c, .015, T, 1.6, 6); bone(b-V(sx*.022,.012,0), c-V(sx*.02,.012,0), .013, T, 1.6, 6)
        for k in range(3): e = c+V(sx*(.01+.03*k),-.04-.05*k,-.20+.035*k); bone(c, e, .010, T, 1.5, 5); bone(e, e+V(0,-.03,-.09), .008, T, 1.4, 5)
        h, k_, f_, t = (BONES[f"{x}{s}"][1] for x in ("thigh","shin","foot","toe")); m.ball(h, (.058,.058,.058), BONE, .5, "body"); bone(h, k_, .036, f"thigh{s}", 1.75, 8); m.ball(k_+V(0,.01,.05), (.036,.044,.030), BONE, .56, f"shin{s}")
        bone(k_, f_, .034, f"shin{s}", 1.8, 8); bone(k_+V(sx*.040,-.03,0), k_*.45+f_*.55+V(sx*.03,0,0), .012, f"shin{s}", 1.4, 5); bone(f_, t+V(0,.03,0), .030, f"foot{s}", 1.7, 8); T = f"toe{s}"; at = t+V(0,.012,-.01)
        for o, seg, size in ((V(0,0,0), V(0,-.017,.095), .024), (V(sx*.02,0,0), V(sx*.030,-.018,.058), .017)):
            p = at+o
            for j in range(3): q = p+seg*(1-.1*j); bone(p, q, size*(1-.14*j), T, 1.35, 6); p = q
            m.loft([p, p+seg*.45, p+seg*.85+V(0,-.012,0)], [(size*.8,size*.7),(size*.55,size*.5),(.003,.003)], CLAW, .5, T, 6)
    for k in range(6): z = -.64-.055*k; m.ball((0,1.545+.022*k,z), (.040-.004*k,.040-.004*k,.030), BONE, .52, "tail")
    for sx in (-1,0,1): m.loft([(sx*.02,1.65,-.93),(sx*.10,1.74,-1.06),(sx*.14,1.78,-1.16)], [(.022,.012),(.016,.010),(.004,.003)], BONE, .5, "tail", 5)
    write_glb("ostrich_skeleton", m.p, m.n, m.f, uv=m.uv, joints=m.j, weights=m.w, bones=BONES)

def ostrich_balloon():
    """Tied together from long balloons, pinched where they meet."""
    m = Rigged()
    def balloon(a, b, r, region, weight, squash=1., seg=14, tip=.35, shade=.52, rings=9):
        a, b = np.array(a, float), np.array(b, float); u = np.linspace(0, 1, rings)
        w = np.clip(np.sin(np.pi*np.clip(u, .035, .965))**.42, tip*.5, 1); m.loft([a+(b-a)*t for t in u], [(r*k*squash, r*k) for k in w], region, shade, weight, seg)
    m.loft([(0,1.49,z) for z in np.linspace(-.66,.56,13)], [(.47*k, .43*k) for k in np.clip(np.sqrt(1-np.linspace(-.985,.985,13)**2), .1, 1)], FEATHER, .5, "body", 18)
    path = [V(0,1.52,.42)]+joints; n = 21; d = np.concatenate([[0], np.cumsum([np.linalg.norm(path[i+1]-path[i]) for i in range(len(path)-1)])]); us = np.linspace(0, d[-1], n)
    m.loft([[np.interp(u, d, [q[k] for q in path]) for k in range(3)] for u in us], [(r, r) for r in .118*np.clip(np.sin(np.pi*np.linspace(.06,.95,n))**.35, .3, 1)], NECK, .5, neck_w, 14)
    m.ball((0,2.70,.745), (.165,.155,.185), NECK, .53, "head", 3); balloon((0,2.660,.86), (0,2.625,1.17), .062, BEAK, "head", 1.5, 12); balloon((0,2.612,.84), (0,2.575,1.12), .036, BEAK, "jaw", 1.7, 10, shade=.44)
    for sx in (-1,1):
        m.ball((sx*.118,2.745,.800), (.050,.066,.062), EYE, .5, "head", 2); m.ball((sx*.150,2.772,.826), (.014,.020,.020), GLINT, .5, "head", 1); m.ball((sx*.116,2.745,.800), (.060,.076,.072), NECK, .42, "lid", 2)
    for k in range(3): balloon((.02*(k-1),2.82,.70), (.10*(k-1),3.00-.02*abs(k-1),.64), .034, CREST, "head", 1, 8, rings=7)
    for s, sx in (("L",1),("R",-1)):
        ww = wing_weights(s); balloon((sx*.42,1.62,.36), (sx*.50,1.50,-.20), .185, FEATHER, ww, .42, shade=.55)
        for k in range(3): balloon((sx*.49,1.58-.10*k,-.14), (sx*(.56+.02*k),1.44-.17*k,-.62+.05*k), .088, PLUME, f"tip{s}", .7, 10, shade=.53-.03*k)
        h, k_, a, t = (BONES[f"{b}{s}"][1] for b in ("thigh","shin","foot","toe"))
        balloon(h+V(0,.16,-.04), k_+V(0,-.06,0), .165, LEG, f"thigh{s}", .9); balloon(k_+V(0,.05,0), a+V(0,-.01,0), .088, LEG, f"shin{s}"); balloon(a+V(0,.02,0), t+V(0,.02,0), .068, LEG, f"foot{s}")
        balloon(t+V(0,.005,-.07), t+V(0,-.012,.33), .055, LEG, f"toe{s}", 1.15, 10); balloon(t+V(sx*.02,.0,-.02), t+V(sx*.125,-.018,.19), .042, LEG, f"toe{s}", 1.1, 10, shade=.48)
    for k in range(5):
        a = math.radians(-50+25*k); e = math.radians(40 if k % 2 == 0 else 24); d_ = V(math.sin(a)*math.cos(e)*.85, math.sin(e), -math.cos(a)*math.cos(e)); b = V(math.sin(a)*.10,1.55,-.55); balloon(b, b+d_*.50, .098, PLUME, "tail", 1, 10, shade=.54-.03*(k%2))
    write_glb("ostrich_balloon", m.p, m.n, m.f, uv=m.uv, joints=m.j, weights=m.w, bones=BONES)

if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    if "--looks" in sys.argv: ostrich_low(); ostrich_skeleton(); ostrich_balloon(); sys.exit()
    props(); ostrich(); ostrich_low(); ostrich_skeleton(); ostrich_balloon()
