#!/usr/bin/env python3
"""Builds the models of the themed worlds: game/assets/models/worlds/<world>_<part>.glb

Usage: python tools/build_worlds.py [world ...]
Parts replace the farm's objects on the same footprint, so navigation, cameras and shows work in every world:
hall 8x6 m with an open front, tower 3.4 m wide, mark (the windmill's place), rotor (its moving part), fence 2.5 m with
a rail at 1.2 m, post, arch 5 m wide, ride 2x3.4 m, figure, tree1, tree2, back (far scenery).
Surfaces drawn with glow > 0 shine by themselves; the strength is stored in UV.x.
"""
import math, sys
from contextlib import contextmanager
import numpy as np
import build_assets as B
from build_assets import V, rot, srgb, icosphere
import build_cosmetics as C
from build_cosmetics import star, heart, ngon

B.OUT = B.OUT.parent/"worlds"
rng = np.random.default_rng(11); U = rng.uniform
PARTS = []
def part(world, name):
    def deco(f): PARTS.append((world, name, f)); return f
    return deco

class W(C.Item):
    def __init__(s): super().__init__("root"); s.g, s.glow = [], 0.
    def tris(s, tri, col): n = len(s.p); super().tris(tri, col); s.g += [s.glow]*(len(s.p)-n)
    @contextmanager
    def lit(s, k=1.): o = s.glow; s.glow = k; yield s; s.glow = o
    def save(s, name): B.write_glb(name, s.p, s.n, np.arange(len(s.p)).reshape(-1,3), color=np.clip(s.c, 0, 1), uv=[(g, 0) for g in s.g])
    def cone(s, c, r, h, col, n=10): s.cyl(c, V(*c)+V(0,h,0), r, .01, col, n)
    def bulb(s, c, r, col, k=1.6): 
        with s.lit(k): s.dot(c, r, col, 0)
    def slab(s, poly, c, thick, col, r=np.eye(3), k=1.): 
        with s.at(c, r, k): s.plate(poly, thick, col)

# ---------------------------------------------------------------- shared construction
def walls(p, col, top=lambda x: 3.3, side=3.3, board=.5, flush=False, vary=.06):
    """Hall walls around the open front. top: height of the front and back above x."""
    n = round(8/board); b = .004 if flush else .012; f = 1.0 if flush else .985; q = lambda i: col[i%len(col)] if isinstance(col, (list,tuple)) else col
    for i in range(n):
        x = -4+(i+.5)*8/n; h = top(x)
        p.box((x,h/2,-3), (8/n*f,h,.14), q(i), bevel=b, vary=vary); lo = 3.0 if abs(x) < 2.38 else 0
        if h-lo > .05: p.box((x,(lo+h)/2,3), (8/n*f,h-lo,.14), q(i), bevel=b, vary=vary)
    m = round(6/board)
    for s in (-1,1):
        for i in range(m): p.box((s*4,side/2,-3+(i+.5)*6/m), (.14,side,6/m*f), q(i), bevel=b, vary=vary)
def floor(p, col): p.box((0,.03,0), (7.7,.06,5.7), col, vary=0)
def gable(p, col, H=3.3, R=5.6, over=.45, rows=7, thick=.14):
    L = math.hypot(4+over, (R-H)*(4+over)/4); a = math.degrees(math.atan2(R-H, 4)); q = lambda i: col[i%len(col)] if isinstance(col, (list,tuple)) else col
    for s in (-1,1):
        for i in range(rows): p.box((s*(2+over/2),(R+H)/2+.06,-3-.4+6.8*(i+.5)/rows), (L,thick,6.8/rows*.98), q(i), rot("z",-s*a), bevel=.03, vary=.07)
tri = lambda H=3.3, R=5.6: (lambda x: H+(R-H)*(1-abs(x)/4))
def frame_door(p, col, w=.2, k=0.):
    with p.lit(k):
        for s in (-1,1): p.beam((s*2.42,0,3.1), (s*2.42,3.05,3.1), w, col, .1)
        p.beam((-2.52,3.05,3.1), (2.52,3.05,3.1), w, col, .1)
def window(p, c, w, h, glass, bar, k=1.2, r=np.eye(3)):
    with p.at(c, r):
        with p.lit(k): p.box((0,0,0), (w,h,.06), glass, bevel=.01, vary=0)
        for x in (-w/2,0,w/2): p.box((x,0,.04), (.06,h+.08,.05), bar, bevel=.01)
        for y in (-h/2,0,h/2): p.box((0,y,.04), (w+.08,.06,.05), bar, bevel=.01)
def rail_fence(p, post, rail, ys=(.38,.76,1.12), post_h=1.27, pw=.16, k=0., thick=.06):
    for x in (-1.25,0): p.box((x,post_h/2,0), (pw,post_h,pw), post, bevel=.02)
    for y in ys:
        with p.lit(k): p.box((0,y,.1), (2.52,.15,thick), rail, bevel=.012)
def branch(p, a, d, L, r, col, depth, spread=38, shrink=.72, tips=None):
    """Random bare tree."""
    d = V(*d)/np.linalg.norm(d); b = V(*a)+d*L; p.cyl(a, b, r, r*.68, col, 6)
    if depth == 0:
        if tips is not None: tips.append(b)
        return
    for k in range(2 if depth < 3 else 3):
        ax = rot("y", U(0,360))@rot("x", U(spread*.5,spread)); up = V(0,1,0); z = d; x = np.cross(up, z) if abs(z[1]) < .95 else V(1,0,0); x /= np.linalg.norm(x); y = np.cross(z, x)
        q = ax@V(0,1,0); branch(p, b-d*L*.08, x*q[0]+z*q[1]+y*q[2]+V(0,.10,0), L*shrink*U(.85,1.1), r*.62, col, depth-1, spread, shrink, tips)
def ngon3(c, r, n=24, a0=0, tilt=None): R = tilt if tilt is not None else np.eye(3); return [V(*c)+R@V(r*math.cos(a0+2*math.pi*k/n), r*math.sin(a0+2*math.pi*k/n), 0) for k in range(n)]
def simple_arch(p, col, h=4.4, w=.3):
    for s in (-1,1): p.box((s*2.5,h/2,0), (w,h,w), col, bevel=.04)
def wheel(p, c, r, col, hub, spokes=8, w=.07):
    p.tube(ngon3(c, r, 18, 0, rot("y",90)), w, col, 6, True); p.cyl(V(*c)-V(.09,0,0), V(*c)+V(.09,0,0), .10, .10, hub, 8)
    for k in range(spokes): a = 2*math.pi*k/spokes; p.beam(c, V(*c)+V(0,math.sin(a)*r,math.cos(a)*r), .05, hub)

# ================================================================ western
SAND, OLD, OLD2 = "#c9995f", "#a98357", "#7d5c3b"
@part("western","hall")
def _(p):
    walls(p, ["#b58a5a","#aa7f50","#bb9264"], lambda x: 5.6 if abs(x) < 3.0 else 4.9, 3.3); floor(p, "#8a6a45")
    p.box((0,3.5,-.1), (8.1,.14,6.1), "#6e5136"); p.box((0,5.72,3.05), (6.3,.22,.34), "#7b3f2a"); [p.box((s*3.6,5.0,3.05), (1.1,.2,.32), "#7b3f2a") for s in (-1,1)]
    p.box((0,4.75,3.16), (4.6,.95,.1), "#3d2a1c"); p.box((0,4.75,3.2), (4.4,.76,.08), "#e2c48c")
    p.box((0,3.12,3.8), (8.2,.12,1.7), "#7a5a3a", rot("x",7)); [p.beam((x,0,4.45), (x,3.05,4.45), .16, "#8f6b43") for x in (-3.9,-2.45,2.45,3.9)]
    frame_door(p, "#7b3f2a"); [window(p, (s*3.2,1.75,3.1), .95, 1.2, "#ffd98a", "#5b3a23", .9) for s in (-1,1)]
@part("western","tower")
def _(p):
    for a in range(4): r = rot("y",90*a+45); p.beam(r@V(1.75,0,0), r@V(1.25,5,0), .2, OLD2); q = rot("y",90*a); p.beam(q@V(-1.15,.6,1.15), q@V(.95,4.3,.95), .09, OLD2); p.beam(q@V(-1.0,2.6,1.0), q@V(1.0,2.6,1.0), .1, OLD2)
    p.cyl((0,5,0), (0,5.15,0), 1.95, 1.95, OLD2, 14); n = 18
    for k in range(n): a = 2*math.pi*k/n; p.box((math.sin(a)*1.6,6.5,math.cos(a)*1.6), (.55,2.7,.12), [OLD,"#9c774c"][k%2], rot("y",math.degrees(a)), bevel=.02)
    [p.ring(1.68,.05,"#5b5148",20,5,wave=lambda a, y=y: y) for y in (5.5,6.5,7.5)]; p.cone((0,7.85,0), 1.95, 1.3, "#7b3f2a", 14)
@part("western","arch")
def _(p):
    [p.beam((s*2.5,0,0), (s*2.45,4.7,0), .28, OLD2) for s in (-1,1)]; p.beam((-3.0,4.6,0), (3.0,4.6,0), .3, OLD); p.box((0,4.05,.02), (3.2,.62,.1), "#c79f6b")
    with p.at((0,5.15,.12), k=1.25): p.dot((0,0,0), .2, "#f1e6cf", 1); p.hull(np.array([V(x,y,z) for x, y, z in ((-.13,-.05,.05),(.13,-.05,.05),(-.07,-.42,.12),(.07,-.42,.12),(0,-.2,-.05))]), "#f1e6cf"); [p.tube([V(s*.15,.05,0),V(s*.42,.12,0),V(s*.62,.36,0)], lambda t: .07*(1-t)+.012, "#e7d7b7", 6) for s in (-1,1)]; [p.dot((s*.08,-.02,.17), .045, "#2b2119") for s in (-1,1)]
@part("western","ride")
def _(p):
    p.box((0,.95,0), (1.5,.5,2.9), "#8b5a33", bevel=.03)
    n = 9; P = [[V(math.sin(a)*(.92+.05*abs(z)), 1.25+1.25*math.cos(a)+(.10*abs(z)), z) for a in np.linspace(1.5,-1.5,n)] for z in np.linspace(-1.5,1.5,7)]; p.sheet(np.array(P), .03, lambda i, j: "#efe5cf" if i%2 else "#e2d5b8")
    for s in (-1,1): wheel(p, (s*.92,.72,-.95), .70, "#5d3f26", "#8a6a45"); wheel(p, (s*.92,.58,1.0), .56, "#5d3f26", "#8a6a45")
    p.beam((0,.7,1.3), (0,.55,1.75), .1, "#5d3f26")
def cactus(p, h=3.2, col="#5f8d4e"):
    p.cyl((0,0,0), (0,h*.92,0), .3, .27, col, 9); p.dot((0,h*.92,0), .275, col, 1)
    for s, y, u in ((-1,h*.42,h*.30),(1,h*.55,h*.25)): p.cyl((0,y,0), (s*.72,y+.05,0), .17, .17, col, 8); p.dot((s*.72,y+.05,0), .175, col, 1); p.cyl((s*.72,y+.05,0), (s*.72,y+u,0), .175, .155, col, 8); p.dot((s*.72,y+u,0), .158, col, 1)
@part("western","figure")
def _(p):
    cactus(p, 2.1); p.lathe([(0,.36),(.17,.35),(.22,.04),(.5,.0),(.5,-.05),(.2,-.03)], "#8a5a33", 16); 
    with p.at((0,1.98,0)): p.lathe([(0,.38),(.2,.36),(.27,.05),(.56,.06),(.57,.0),(.25,-.02)], "#7d4a2a", 16, wave=lambda a, r: max(0,r-.28)*1.0*abs(math.sin(a))**3)
    p.lathe([(.32,.14),(.36,.02),(.3,-.1)], "#c23b35", 12) if False else None
    [p.dot((s*.11,1.72,.26), .05, "#1e1a16") for s in (-1,1)]; p.tube([V(-.15,1.55,.28),V(-.04,1.6,.31),V(0,1.57,.31),V(.04,1.6,.31),V(.15,1.55,.28)], .035, "#4b3320", 5)
@part("western","tree1")
def _(p): cactus(p, 3.6)
@part("western","tree2")
def _(p):
    branch(p, (0,0,0), (0.05,1,0), 1.25, .2, "#8d7355", 3, 48, .74)
@part("western","bush")
def _(p):
    for k in range(9): a = U(0,180); p.tube(ngon3((0,.5,0), U(.36,.5), 10, U(0,6), rot("y",a)@rot("x",U(0,180))), .022, ["#a8834f","#8f6d3f","#bd9760"][k%3], 4, True)
def mesa(p, x, z, w, h, cols=("#b5613c","#a5502f","#c67a4e","#d08d60")):
    for i in range(4): k = 1-.10*i-(.12 if i else 0); y0, y1 = h*(0,.30,.52,.74)[i], h*(.30,.52,.74,1)[i]; a = np.arange(11)*2*math.pi/11; j = U(.9,1.1,11); p.hull(np.array([V(x+math.cos(t)*w*k*q*(1.14 if y == y0 else 1), y, z+math.sin(t)*w*.7*k*q*(1.14 if y == y0 else 1)) for y in (y0,y1) for t, q in zip(a, j)]), cols[i])
@part("western","back")
def _(p): [mesa(p, *m) for m in ((-46,-6,13,20),(-14,-20,9,15),(24,-14,15,23),(58,-4,11,16),(4,-34,20,13))]

# ================================================================ horror
SOOT, BONE, BLOODY = "#3a3640", "#d8d0bd", "#7c1f24"
@part("horror","hall")
def _(p):
    walls(p, ["#4a4450","#413c47","#524b58"], tri(3.3,6.6), 3.3); floor(p, "#2f2a30"); gable(p, ["#2a2730","#322e39"], 3.3, 6.6); frame_door(p, "#262229", .26)
    for x, y in ((-3.2,1.8),(3.2,1.8),(-1.3,4.3),(1.3,4.3)): window(p, (x,y,3.12), .8, 1.15, "#ff9a3c", "#1f1b22", 2.2, rot("z",U(-5,5)))
    window(p, (0,5.35,3.1), .5, .5, "#d33a2a", "#1f1b22", 2.6); [p.beam((x,y,3.22), (x+.9*d,y+.35,3.22), .16, "#5d5560", .05) for x, y, d in ((-3.7,1.5,1),(2.7,2.1,1))]
    p.box((2.3,6.1,-1.2), (.8,2.4,.8), "#4d3a3a", rot("z",4)); p.box((2.2,7.3,-1.2), (1.0,.2,1.0), "#3a2c2c", rot("z",4)); [p.cone((x,3.35+3.3*(1-abs(x)/4)+.1,3.4), .07, .5, "#1f1b22", 6) for x in (-3.6,-2,0,2,3.6)]
    for x in (-2.4,2.2): p.tube([V(x,3.02,3.2),V(x+.1,2.7,3.2),V(x-.05,2.45,3.2)], .02, "#8d8794", 4)
@part("horror","tower")
def _(p):
    for i in range(9): p.box((U(-.05,.05),.5+i,U(-.05,.05)), (2.7-i*.07,1.0,2.7-i*.07), ["#4b4752","#403c47"][i%2], rot("y",U(-2,2)), bevel=.05)
    for a in range(4):
        with p.at((0,7.2,0), rot("y",90*a)): 
            with p.lit(1.8): p.plate(ngon(.75,20), .06, "#f3d79b"); 
            [s for s in ()]
    for a in range(4):
        with p.at((0,7.2,0), rot("y",90*a)@np.eye(3)):
            with p.at((0,0,1.16)):
                with p.lit(1.6): p.plate(ngon(.72,20), .08, "#f0cf8a")
                p.beam((0,0,.08), (.12,.5,.08), .07, "#1f1b22", .03); p.beam((0,0,.08), (-.32,-.12,.08), .08, "#1f1b22", .03); p.tube(ngon3((0,0,.05), .76, 20), .06, "#1f1b22", 5, True)
    p.cone((0,9,0), 1.75, 3.4, "#28252e", 4); p.cyl((0,12.3,0), (0,13,0), .04, .03, "#1f1b22", 5)
@part("horror","mark")
def _(p):
    tips = []; branch(p, (0,0,0), (.05,1,0), 2.7, .75, "#2f2a2c", 4, 46, .74, tips); 
    for s in (-1,1):
        with p.lit(3): p.slab([(-.2,-.05),(0,-.14),(.2,-.02),(.16,.12),(-.12,.07)], (s*.27,2.05,.58), .06, "#ff5a1f", rot("z",s*14))
    with p.lit(2.4): p.slab([(-.4,.05),(-.22,-.12),(-.1,0),(.02,-.16),(.14,-.02),(.26,-.13),(.42,.06),(.2,.1),(0,.03),(-.2,.1)], (0,1.45,.68), .06, "#ff5a1f")
    for t in tips[::7]: p.tube([t,t-V(0,.7,0)], .012, "#6b646e", 4); p.box(t-V(0,.85,0), (.22,.3,.22), "#1f1b22", bevel=.03); p.bulb(t-V(0,.85,0), .15, "#ffb45a", 2.2)
def spear(p, x, y0, y1, r, col): p.cyl((x,y0,0), (x,y1-.12,0), r, r, col, 5); p.cone((x,y1-.14,0), r*2.2, .16, col, 4)
@part("horror","fence")
def _(p):
    [spear(p, x, 0, 1.2, .028, "#23202a") for x in np.arange(-1.14,1.2,.19)]; [p.box((0,y,0), (2.52,.07,.09), "#2b2733", bevel=.01) for y in (.22,1.14)]
    p.box((-1.25,.62,0), (.22,1.24,.22), "#4b4752"); p.dot((-1.25,1.3,0), .12, "#5a5562", 1)
@part("horror","post")
def _(p): p.box((0,1.2,0), (.42,2.4,.42), "#4b4752", bevel=.05); p.box((0,2.45,0), (.55,.14,.55), "#3a3640"); p.dot((0,2.72,0), .2, BONE, 1); [p.bulb((s*.075,2.74,.17), .045, "#ff3a1f", 3) for s in (-1,1)]; p.hull(np.array([V(x,y,z) for x in (-.09,.09) for y in (2.52,2.62) for z in (.02,.17)]), BONE)
@part("horror","arch")
def _(p):
    simple_arch(p, "#3f3b46", 4.2, .34); P = [V(math.cos(a)*2.5,4.1+math.sin(a)*1.1,0) for a in np.linspace(0,math.pi,15)]; p.tube(P, .06, "#23202a", 5); p.tube([q-V(0,.45,0) for q in P], .05, "#23202a", 5); [p.tube([P[i],P[i]-V(0,.45,0)], .025, "#23202a", 4) for i in range(1,14)]; [p.cone(P[i], .07, .3, "#23202a", 5) for i in range(1,14,2)]
    for x in (-1.2,1.2): p.tube([V(x,4.6,0),V(x,3.95,0)], .015, "#6b646e", 4); p.box((x,3.75,0), (.26,.36,.26), "#1f1b22", bevel=.04); p.bulb((x,3.75,0), .19, "#ff8a3a", 2.6)
@part("horror","ride")
def _(p):
    p.box((0,.75,0), (1.3,.24,2.8), "#2b2529", bevel=.03); [wheel(p, (s*.85,.6,z), .58, "#1f1b22", "#5a4a42") for s in (-1,1) for z in (-.95,.95)]
    P = lambda y, k: [V(x*k,y,z*k) for x, z in ((-.30,1.15),(.30,1.15),(.55,.5),(.30,-1.2),(-.30,-1.2),(-.55,.5))]
    p.hull(np.array(P(.88,.92)+P(1.4,1)), "#5b3a29"); p.hull(np.array(P(1.42,1.03)+P(1.55,.93)), "#6d4732"); p.box((0,1.58,.35), (.12,.06,1.1), "#c9b27a"); p.box((0,1.58,.55), (.5,.06,.12), "#c9b27a")
    [(p.cyl((s*.5,.88,z),(s*.5,1.75,z),.03,.03,"#1f1b22",5), p.bulb((s*.5,1.85,z),.1,"#ffb45a",2.4)) for s in (-1,1) for z in (-1.3,1.3)]
@part("horror","figure")
def _(p):
    P = [[V(math.sin(a)*r*(1+.10*math.sin(a*5+y*3)), y, math.cos(a)*r*.8) for r, y in ((.10,2.05),(.27,1.95),(.32,1.65),(.40,1.3),(.42,.8),(.55,.3),(.48,.12))] for a in np.arange(16)*2*math.pi/16]; p.grid(P, "#232029", loop_u=True, flip=True)
    p.dot((0,1.78,.16), .17, BONE, 1); [p.bulb((s*.065,1.8,.31), .04, "#ff4a2a", 3) for s in (-1,1)]; p.tube([V(.55,0,.25),V(.5,2.5,.2)], .035, "#6b4c33", 6); p.sheet(np.array([[V(.5-t*1.05,2.5-.45*t*t-w*(.22*(1-t)+.02),.2) for w in (0,1)] for t in np.linspace(0,1,8)]), .03, "#c4c9d0"); p.tube([V(.3,1.45,.1),V(.52,1.3,.22)], .1, "#232029", 6)
@part("horror","tree1")
def _(p): branch(p, (0,0,0), (.1,1,.05), 1.7, .32, "#3b3437", 4, 50, .72)
@part("horror","tree2")
def _(p):
    p.cyl((0,0,0), (.1,5.6,0), .2, .03, "#352f33", 7)
    for i in range(16): y = 1.0+i*.27; a = i*2.4; L = 1.3*(1-i/18); p.cyl((.02*y,y,0), (math.cos(a)*L,y+U(-.25,.1),math.sin(a)*L), .05, .008, "#352f33", 5)
@part("horror","rock")
def _(p): p.hull(np.array([V(x,y,z) for z in (-.09,.09) for x, y in ((-.36,0),(.36,0),(.36,.72))]+[V(.36*math.cos(a),.72+.33*math.sin(a),z) for z in (-.09,.09) for a in np.linspace(0,math.pi,8)]), "#77747f"); p.box((0,.72,.1), (.07,.4,.04), "#53505a", bevel=.005); p.box((0,.8,.1), (.26,.07,.04), "#53505a", bevel=.005); p.box((0,.04,0), (.95,.12,.42), "#5d5a65")
@part("horror","bale")
def _(p): Q = lambda y, k: [V(x*k,y,z*k) for z, x in ((-.22,.62),(.22,.62),(.38,.25),(.22,-.62),(-.22,-.62),(-.38,.25))]; p.hull(np.array(Q(0,.95)+Q(.42,1)), "#5b3a29"); p.hull(np.array(Q(.44,1.03)+Q(.54,.93)), "#6d4732"); p.box((.1,.56,0), (.6,.04,.07), "#c9b27a"); p.box((.24,.56,0), (.07,.04,.28), "#c9b27a")
@part("horror","back")
def _(p):
    for x, w, h in ((-9,7,13),(-3,5,19),(3,8,15),(10,5,22),(15,6,12)):
        p.box((x,h/2,0), (w,h,5), "#1f1b28", bevel=.1, vary=.02); p.cone((x,h,0), w*.75, w*1.1, "#17141f", 4)
        for k in range(3): 
            with p.lit(2): p.box((x+U(-w*.3,w*.3),h*U(.4,.9),2.55), (.6,1.1,.06), "#ff9a3c", vary=0)

# ================================================================ sci-fi
HULL, HULL2, CY, OR = "#dfe6ec", "#aab6c2", "#4fe3ff", "#ff9a3c"
@part("scifi","hall")
def _(p):
    n = 15; A = np.linspace(0,math.pi,n); 
    for i in range(6):
        z0, z1 = -3+i, -2+i; P = [[V(math.cos(a)*4.1,1.6+math.sin(a)*3.7,z) for z in (z0+.02,z1-.02)] for a in A]; p.sheet(np.array(P)[::-1], .16, lambda u, v, i=i: HULL if (u+i)%4 else HULL2); [p.box((s*4.02,.8,z0+.5), (.18,1.6,.96), HULL2 if i%2 else HULL, bevel=.03) for s in (-1,1)]
    for z in (-3.0,3.05):
        with p.lit(2.2): p.tube([V(math.cos(a)*4.0,1.6+math.sin(a)*3.62,z) for a in A], .07, CY, 6)
    for x in np.linspace(-3.6,3.6,9): h = 1.6+3.6*math.sin(math.acos(min(1,abs(x)/4.1))); lo = 3.0 if abs(x) < 2.38 else 0; p.box((x,(h+lo)/2,2.95), (.88,h-lo,.14), HULL2, bevel=.02); p.box((x,h/2,-2.95), (.88,h,.14), HULL2, bevel=.02)
    floor(p, "#7f8b98"); frame_door(p, "#39424d", .3); frame_door(p, CY, .08, 2.4) ; p.box((0,3.75,3.1), (2.6,.62,.1), "#26303a")
    with p.lit(2): [p.box((x,3.75,3.17), (.3,.3,.04), c, vary=0) for x, c in ((-.8,CY),(-.3,CY),(.2,OR),(.75,CY))]
@part("scifi","tower")
def _(p):
    p.cyl((0,0,0), (0,.6,0), 1.75, 1.55, HULL2, 16); p.cyl((0,7.2,0), (0,7.9,0), 1.5, 1.7, HULL2, 16); [p.beam((math.cos(a)*1.45,.5,math.sin(a)*1.45), (math.cos(a)*1.45,7.3,math.sin(a)*1.45), .24, HULL) for a in np.arange(4)*math.pi/2+.78]
    with p.lit(1.7): p.cyl((0,.6,0), (0,7.2,0), .85, .85, "#38c6ff", 14)
    [(p.ring(1.1,.12,HULL,18,6,wave=lambda a, y=y: y)) for y in (1.8,3.2,4.6,6.0)]; p.dot((0,8.1,0), 1.1, HULL, 2)
    with p.lit(2.5): p.dot((0,9.5,0), .2, OR)
    p.cyl((0,9,0), (0,9.4,0), .06, .04, HULL2, 6)
@part("scifi","mark")
def _(p):
    p.cyl((0,0,0), (0,.7,0), 1.5, 1.2, HULL2, 8); p.cyl((0,.7,0), (0,7.4,0), .55, .32, HULL, 10); p.cyl((0,7.4,0), (0,8.0,0), .6, .5, "#39424d", 10); 
    with p.lit(2.2): [p.ring(.5-.03*y,.05,CY,14,5,wave=lambda a, y=y: y) for y in (2,3.6,5.2,6.8)]
    p.box((0,8.1,.2), (.4,.4,.7), "#39424d")
@part("scifi","rotor")
def _(p):
    R = rot("x",90)
    for r, c in ((2.1,CY),(1.45,OR)):
        with p.lit(1.8):
            with p.at((0,0,0), R): p.ring(r,.055,c,30,6)
    for k in range(6): a = k*math.pi/3; p.beam((0,0,0), (math.cos(a)*2.1,math.sin(a)*2.1,0), .07, HULL); p.bulb((math.cos(a)*2.1,math.sin(a)*2.1,0), .16, CY, 2.4)
    p.dot((0,0,.05), .32, HULL, 1)
@part("scifi","fence")
def _(p):
    p.box((-1.25,.62,0), (.26,1.24,.26), HULL, bevel=.05); p.box((-1.25,.62,.14), (.10,.9,.03), "#39424d"); p.box((0,1.14,0), (2.5,.12,.2), HULL2, bevel=.03); p.box((0,.06,0), (2.5,.1,.2), HULL2, bevel=.03)
    with p.lit(2.0): [p.box((0,y,0), (2.4,.045,.04), CY, bevel=.005, vary=0) for y in (.32,.56,.80)]
@part("scifi","post")
def _(p): p.cyl((0,0,0), (0,2.4,0), .26, .2, HULL, 8); p.bulb((0,2.55,0), .22, CY, 2.2); [p.ring(.27,.04,"#39424d",10,5,wave=lambda a, y=y: y) for y in (.5,1.9)]
@part("scifi","arch")
def _(p):
    A = np.linspace(-.35,math.pi+.35,19); P = [V(math.cos(a)*2.55,2.3+math.sin(a)*2.6,0) for a in A]; p.tube(P, .2, HULL, 8); 
    with p.lit(2.2): p.tube([q*V(.9,1,1)+V(0,.18,0) for q in P], .05, CY, 5)
    for k in range(1,18,3): d = (P[k]-V(0,2.3,0)); d /= np.linalg.norm(d); p.box(P[k]+d*.12, (.4,.3,.5), "#39424d", rot("z",math.degrees(math.atan2(d[1],d[0]))-90), bevel=.05)
@part("scifi","ride")
def _(p):
    p.box((0,.95,0), (1.3,.5,2.7), HULL, bevel=.14); p.box((0,1.42,.2), (1.0,.55,1.2), "#22303d", bevel=.16); [p.cyl((s*.62,.42,z), (s*1.0,.42,z), .42, .42, "#3a4048", 12) for s in (-1,1) for z in (-1.1,0,1.1)]; [p.cyl((s*1.0,.42,z), (s*1.03,.42,z), .2, .18, OR, 10) for s in (-1,1) for z in (-1.1,0,1.1)]
    p.cyl((.35,1.2,-1), (.35,2.3,-1), .03, .03, HULL2, 6); p.lathe([(0,0),(.2,.05),(.34,.16)], HULL, 12) if False else None; p.slab(ngon(.3,14), (.35,2.35,-.95), .06, HULL2, rot("x",-35)); [p.bulb((s*.42,1.0,1.36), .1, "#fff3c4", 2.6) for s in (-1,1)]
@part("scifi","figure")
def _(p):
    p.box((0,1.25,0), (.72,.75,.5), HULL, bevel=.12); p.box((0,1.88,0), (.56,.44,.46), HULL2, bevel=.12); p.box((0,1.9,.22), (.42,.2,.05), "#1c2630", bevel=.03); [p.bulb((s*.11,1.9,.25), .05, CY, 3) for s in (-1,1)]
    for s in (-1,1): p.cyl((s*.2,0,0), (s*.2,.9,0), .1, .12, "#5a6570", 8); p.box((s*.2,.07,.06), (.24,.14,.4), HULL, bevel=.04); p.cyl((s*.44,1.5,0), (s*.62,.95,.12), .08, .07, "#5a6570", 7); p.dot((s*.62,.9,.13), .12, HULL)
    p.bulb((0,1.28,.26), .1, OR, 2.4); p.cyl((0,2.1,0), (0,2.35,0), .02, .02, "#5a6570", 5); p.bulb((0,2.38,0), .05, OR, 3)
@part("scifi","tree1")
def _(p):
    p.tube([V(0,0,0),V(.1,1.2,.05),V(-.1,2.4,0),V(0,3.2,0)], lambda t: .26-.12*t, "#4a5f7d", 8)
    for c, r, h in (((0,3.5,0),.95,"#6a4fd0"),((.95,2.7,.2),.55,"#3fb7d8"),((-.85,2.9,-.2),.6,"#c65ad0"),((.2,2.3,.9),.45,"#3fb7d8")):
        with p.lit(.5): p.blob(c, r, h, "#e5f6ff", 2, .03)
        p.tube([V(0,2.0,0),V(*c)-V(0,r*.8,0)], .06, "#4a5f7d", 5)
@part("scifi","tree2")
def _(p):
    for k in range(6): a = k*1.05; h = U(1.4,3.0) if k else 4.6; t = V(math.cos(a),0,math.sin(a))*(.55 if k else 0); 
    for k in range(6):
        a = k*1.05; h = U(1.4,3.0) if k else 4.6; o = V(math.cos(a),0,math.sin(a))*(.5 if k else 0); d = o*.7+V(0,h,0)
        with p.lit(.75): r = .3 if k else .42; ring = [V(math.cos(b),0,math.sin(b))*r for b in np.arange(6)*math.pi/3]; p.hull(np.array([o+q*.7 for q in ring]+[o+d*.72+q for q in ring]+[o+d]), ["#58d7ff","#9a6bff","#58d7ff","#ff7bd5"][k%4])
@part("scifi","back")
def _(p):
    with p.at((-34,40,-18), rot("z",24)): 
        with p.lit(.55): p.blob((0,0,0), 11, "#c9743f", "#f3c283", 3, .004)
        with p.lit(.8): p.lathe([(13.5,.05),(19,.05),(19,-.05),(13.5,-.05)], lambda i, j: "#f2dcb8", 40)
    with p.lit(.5): p.blob((38,46,-22), 4, "#5f7fa8", "#bcd4ee", 2, .01)
    with p.at((30,0,4), k=1.0): p.lathe([(0,24),(1.2,21),(2.4,16),(2.8,9),(2.5,3.4),(1.4,2.4)], lambda i, j: OR if j == 0 else HULL if i%4 else HULL2, 16); [p.hull(np.array([rot("y",a)@V(*q) for q in ((2.2,8,-.15),(2.2,8,.15),(5,.2,-.15),(5,.2,.15),(2.2,3,-.15),(2.2,3,.15))]), OR) for a in (0,120,240)]; [p.bulb((2.35*math.sin(.4),y,2.5), .5, CY, 1.6) for y in (16,12.5)]
    for x, h in ((-22,9),(-16,13),(-9,7),(12,11),(18,8),(44,12)): p.cyl((x,0,0), (x,h,0), 2.2, 1.6, "#6f7d92", 10); p.dot((x,h,0), 1.7, "#8fa0b8", 1); [p.bulb((x+U(-1,1),h*U(.3,.9),1.9), .22, CY, 2) for _ in range(4)]

# ================================================================ cyberpunk
NIGHT, CON, NP, NC, NY = "#1b1d2b", "#3a3f52", "#ff2e9a", "#22e6ff", "#ffe14a"
def neon_box(p, c, w, h, col, k=2.4, t=.05, z=.08):
    with p.lit(k): p.tube([V(c[0]+x*w/2,c[1]+y*h/2,c[2]+z) for x, y in ((-1,-1),(1,-1),(1,1),(-1,1))], t, col, 5, True)
def glyphs(p, c, n, size, col, k=2.4, vertical=False):
    """Invented lettering."""
    for i in range(n):
        o = V(*c)+(V(0,-i*size*1.35,0) if vertical else V((i-(n-1)/2)*size*1.25,0,0))
        with p.lit(k):
            for x0, y0, x1, y1 in [((-.4,.4,.4,.4),(-.4,.4,-.4,-.4),(.4,.4,.4,-.4),(-.4,-.4,.4,-.4),(-.4,0,.4,0),(0,.4,0,-.4),(-.4,-.4,.4,.4))[j] for j in rng.permutation(7)[:4]]: p.beam(o+V(x0,y0,0)*size, o+V(x1,y1,0)*size, size*.13, col, .04)
@part("cyberpunk","hall")
def _(p):
    walls(p, ["#363b4f","#2e3345"], lambda x: 4.7, 4.7, 1.0, True); floor(p, "#262a38"); p.box((0,4.8,0), (8.4,.24,6.4), "#23273a"); frame_door(p, "#151722", .34); frame_door(p, NC, .09, 2.6)
    p.box((0,3.85,3.2), (5.4,1.15,.16), "#12141f"); neon_box(p, (0,3.85,3.24), 5.3, 1.05, NP); p.box((3.45,2.6,3.4), (.7,3.2,.2), "#12141f"); neon_box(p, (3.45,2.6,3.46), .7, 3.2, NY, t=.04);
    window(p, (-3.2,1.6,3.1), 1.1, 1.3, "#ff7ac0", "#151722", 1.5); p.box((-2.3,5.4,-1), (1.4,1.0,1.4), "#4a5068"); [p.cyl((x,4.9,-2), (x,6.6,-2), .05, .03, "#4a5068", 5) for x in (1.2,1.7,2.4)]; p.bulb((2.4,6.65,-2), .1, "#ff3a3a", 3); p.tube([V(-4,4.6,3.1),V(-2,4.45,3.3),V(1,4.6,3.2)], .04, "#11131c", 5)
def highrise(p, x, z, w, h, seed, d=None):
    r = np.random.default_rng(seed); d = d or w; p.box((x,h/2,z), (w,h,d), ["#22263a","#1c2032","#2a2f45"][seed%3], bevel=.05, vary=.02); cols = ["#ffd58a","#7fe9ff","#ff8ac8","#ffd58a"]
    nx, ny = max(2,int(w/.75)), int(h/.95)
    for i in range(nx):
        for j in range(ny):
            if r.random() < .42:
                with p.lit(1.2): c = cols[r.integers(4)]; P = V(x-w/2+w*(i+.5)/nx,.7+j*.95,z+d/2+.02); q = V(w/nx*.30,0,0); u = V(0,.26,0); p.tris([np.array([P-q-u,P+q-u,P+q+u]), np.array([P-q-u,P+q+u,P-q+u])], c)
    if seed%2: 
        with p.lit(2.4): p.box((x,h+.05,z+d/2), (w,.1,.1), [NP,NC,NY][seed%3], vary=0)
@part("cyberpunk","tower")
def _(p): highrise(p, 0, 0, 3.3, 11, 5); p.box((0,7.5,1.75), (2.7,3.6,.12), "#10121b"); neon_box(p, (0,7.5,1.8), 2.7, 3.6, NC); glyphs(p, (-.6,8.6,1.88), 3, .8, NP, vertical=True); p.slab(heart(.55), (.65,7.4,1.88), .06, "#ffffff") if False else None; 
@part("cyberpunk","mark")
def _(p):
    [p.beam((s*.9,0,t*.9), (s*.35,8,t*.35), .16, "#4a5068") for s in (-1,1) for t in (-1,1)]; [p.box((0,y,0), (2.0-y*.14,.1,2.0-y*.14), "#4a5068") for y in (1.5,3.2,4.9,6.6)]; p.box((0,8.2,0), (1.1,.5,1.1), "#2a2f45"); p.box((0,4.6,1.35), (2.7,2.4,.14), "#10121b"); neon_box(p, (0,4.6,1.4), 2.7, 2.4, NP); glyphs(p, (0,5.05,1.5), 3, .7, NY); glyphs(p, (0,4.05,1.5), 4, .45, NC)
@part("cyberpunk","rotor")
def _(p):
    with p.at((0,.9,-.5), rot("x",90)):
        with p.lit(1.8): p.ring(1.7,.05,NC,28,5); p.ring(1.35,.035,NP,28,5)
    for k in range(4): a = k*math.pi/2; p.slab([(-.3,-.22),(.3,-.22),(.3,.22),(-.3,.22)], (math.cos(a)*1.7,.9+math.sin(a)*1.7,-.5), .05, "#10121b"); p.bulb((math.cos(a)*1.7,.9+math.sin(a)*1.7,-.44), .12, NY, 2.4)
@part("cyberpunk","fence")
def _(p):
    p.box((0,.5,0), (2.5,.75,.12), "#2c3144", bevel=.02); [p.hull(np.array([V(x+dx+sh,y,z) for z in (.06,.075) for dx in (0,.16) for y, sh in ((.18,0),(.5,.32))]), "#e2b93a") for x in np.arange(-1.15,.95,.42)]; p.box((-1.25,.62,0), (.2,1.24,.24), "#4a5068"); p.box((0,1.12,0), (2.52,.13,.18), "#4a5068", bevel=.02)
    with p.lit(2.4): p.box((0,1.0,.09), (2.5,.05,.04), NP, vary=0)
@part("cyberpunk","post")
def _(p): p.box((0,1.2,0), (.34,2.4,.34), "#2c3144"); [neon_box(p, (0,y,.12), .3, .3, NC, t=.03) for y in (.7,1.3,1.9)]; p.bulb((0,2.5,0), .14, NP, 3)
@part("cyberpunk","arch")
def _(p):
    simple_arch(p, "#2c3144", 4.6, .4); p.box((0,4.6,0), (6.2,.45,.5), "#2c3144"); p.box((0,3.95,0), (4.6,.62,.2), "#10121b"); [neon_box(p, (0,3.95,s*.1), 4.6, .62, NP, z=s*.05, t=.04) for s in (-1,1)]; glyphs(p, (0,3.95,.16), 7, .36, NC)
    with p.lit(2.6): p.box((0,4.88,0), (6.3,.07,.12), NC, vary=0); [p.box((s*2.5,2.2,.22), (.07,3.6,.05), NP, vary=0) for s in (-1,1)]
@part("cyberpunk","ride")
def _(p):
    H = lambda y, w, a, b: [V(s*w,y,z) for s in (-1,1) for z in (a,b)]; p.hull(np.array(H(.55,.85,-1.5,1.55)+H(.95,.98,-1.65,1.3)+H(1.0,.8,-1.4,1.0)), "#7a2bd0"); p.hull(np.array(H(.98,.78,-1.2,.75)+H(1.5,.55,-.85,.15)), "#131626"); p.box((0,.98,-1.45), (1.7,.12,.3), "#4a5068")
    with p.lit(2.6): p.box((0,.8,1.5), (1.5,.06,.12), NC, vary=0); p.box((0,.85,-1.66), (1.6,.08,.06), "#ff2a4a", vary=0); [p.box((s*.9,.5,0), (.08,.05,2.4), NP, vary=0) for s in (-1,1)]; [p.cyl((s*.6,.42,z), (s*.6,.5,z), .24, .28, NC, 10) for s in (-1,1) for z in (-1,1)]
@part("cyberpunk","figure")
def _(p): p.box((0,1.05,0), (.95,2.0,.7), "#c42a6a", bevel=.05); p.box((-.12,1.25,.36), (.62,1.25,.04), "#10121b"); neon_box(p, (-.12,1.25,.36), .62, 1.25, NC, t=.02, z=.04); [p.bulb((-.34+.22*i,1.65-.3*j,.42), .06, [NY,NC,"#7dff8a","#ff8ac8"][(i+j)%4], 1.4) for i in range(3) for j in range(4)]; p.box((.34,1.2,.36), (.14,.5,.04), "#e8ecf2"); p.box((-.1,.3,.36), (.5,.16,.05), "#10121b"); p.box((0,2.1,0), (.98,.16,.72), "#2c3144")
@part("cyberpunk","tree1")
def _(p):
    p.tube([V(0,0,0),V(.12,1.5,0),V(.3,3.0,0)], .07, "#4a5068", 6)
    for k in range(7):
        a = k*2*math.pi/7
        with p.lit(2.0): p.tube([V(.3,3.0,0),V(.3+math.cos(a)*.8,3.35,math.sin(a)*.8),V(.3+math.cos(a)*1.45,2.75,math.sin(a)*1.45)], .05, "#3dffa8" if k%2 else NC, 5)
    with p.lit(2.0): p.tube([V(.09,.4,.09),V(.2,1.5,.09),V(.36,2.9,.09)], .03, NP, 4)
@part("cyberpunk","tree2")
def _(p): highrise(p, 0, 0, 2.6, 8.5, 9); highrise(p, 1.6, -1.2, 2.0, 5.5, 4)
@part("cyberpunk","bush")
def _(p): p.box((0,.3,0), (.8,.6,.6), "#2c3144"); p.box((.5,.2,.2), (.5,.4,.5), "#3a3f52"); p.bulb((0,.45,.31), .05, "#7dff8a", 3)
@part("cyberpunk","back")
def _(p):
    for i, x in enumerate(np.linspace(-66,66,19)): highrise(p, x+U(-1.5,1.5), U(-8,4), U(5,7.5), U(14,38)*(1.25-abs(x)/110), i, 4)
    for x, y, c in ((-20,20,NP),(14,24,NC),(36,17,NY)): neon_box(p, (x,y,7), 5, 7, c, t=.16); glyphs(p, (x,y+2,7.2), 3, 1.5, c, vertical=True)

# ================================================================ magic
STO, STO2, PUR, VIO, MOONB = "#8f8aa3", "#7a758f", "#5a3f9e", "#b48aff", "#7fd8ff"
def stones(p, w, h, d, cols, row=.6, c=(0,0,0)):
    for i in range(int(h/row)): p.box(V(*c)+V(0,(i+.5)*row,0), (w,row*.97,d), cols[i%len(cols)], bevel=.04, vary=.05)
@part("magic","hall")
def _(p):
    walls(p, [STO,STO2,"#9a95ae"], tri(3.5,7.0), 3.5, .8, True); floor(p, "#5d5872"); gable(p, [PUR,"#523a92"], 3.5, 7.0); frame_door(p, "#6a647f", .34)
    for x, y, w, h, c in ((-3.2,1.9,.7,1.5,"#ffd27a"),(3.2,1.9,.7,1.5,"#ffd27a"),(0,4.9,1.5,1.7,"#9fd8ff")): window(p, (x,y,3.12), w, h, c, "#4d4763", 1.6)
    with p.lit(1.8): p.slab(star(.55,.45,6), (0,4.95,3.24), .05, "#ffe9a8")
    [p.cone((s*3.95,3.5,3.0), .38, 2.0, PUR, 8) for s in (-1,1)]; [p.cyl((s*3.95,0,3.05), (s*3.95,3.6,3.05), .33, .3, STO2, 8) for s in (-1,1)]; p.cone((0,7.0,3.2), .12, .9, "#e8c65a", 6); [p.bulb((s*3.95,5.6,3.0), .13, "#ffe9a8", 2.4) for s in (-1,1)]
@part("magic","tower")
def _(p):
    for i in range(12): p.cyl((0,i*.75,0), (0,i*.75+.73,0), 1.55-.025*i+(.45 if i > 9 else 0), 1.53-.025*i+(.5 if i > 9 else 0), [STO,STO2][i%2], 12)
    P = [V(0,9,0),V(0,10.6,0),V(.25,12.0,0),V(.8,13.0,0)]; p.tube(P, lambda t: 2.35*(1-t)**1.1+.03, lambda i, j: PUR if j%2 else "#6a4cb4", 14); [window(p, (math.sin(a)*1.5,y,math.cos(a)*1.5), .45, .85, "#ffd27a", "#4d4763", 1.8, rot("y",math.degrees(a))) for a, y in ((0,2.4),(.5,5.0),(-.6,7.8),(.35,8.2))]
    p.bulb((.85,13.15,0), .3, MOONB, 2.6)
@part("magic","mark")
def _(p):
    [p.cyl((0,i*.35,0), (0,i*.35+.34,0), 1.6-i*.28, 1.55-i*.28, [STO2,STO][i%2], 10) for i in range(4)]; r = [V(math.cos(b),0,math.sin(b)) for b in np.arange(6)*math.pi/3]
    with p.lit(1.1): p.hull(np.array([V(0,2.0,0)]+[V(0,4.4,0)+q*.95 for q in r]+[V(0,6.4,0)+q*.85 for q in r]+[V(0,8.6,0)]), "#8f7bff")
    for k in range(5): a = k*1.257; 
    for k in range(5):
        a = k*1.257
        with p.lit(1.2): o = V(math.cos(a)*1.7,3.2+.7*math.sin(k*2.),math.sin(a)*1.7); p.hull(np.array([o-V(0,.42,0),o+V(0,.42,0)]+[o+q*.2 for q in r]), [MOONB,"#ff9ae0"][k%2])
@part("magic","rotor")
def _(p):
    with p.at((0,-2.6,-.55)):
        with p.lit(2.0): p.tube(ngon3((0,0,0), 2.0, 36), .05, "#ffe08a", 5, True); p.tube(ngon3((0,0,0), 1.6, 36), .03, MOONB, 5, True); [p.slab([star(.2,.4,4),star(.2,.5,3),ngon(.13,5)][k%3], (math.cos(k*math.pi/4)*1.8,math.sin(k*math.pi/4)*1.8,0), .05, "#ffe08a") for k in range(8)]
@part("magic","fence")
def _(p):
    rail_fence(p, "#5d4668", "#74587f"); 
    for x in (-1.25,0): p.bulb((x,1.36,0), .10, [MOONB,VIO][x == 0], 2.2)
    with p.lit(1.8): [p.slab([star(.07,.4,4),ngon(.05,3),star(.07,.5,3)][i%3], (x,.76,.145), .02, "#ffe08a") for i, x in enumerate(np.arange(-1.0,1.1,.4))]
@part("magic","post")
def _(p): stones(p, .42, 2.4, .42, [STO,STO2], .4); p.cone((0,2.4,0), .32, .5, PUR, 6); p.bulb((0,2.98,0), .13, MOONB, 2.8)
@part("magic","arch")
def _(p):
    A = np.linspace(0,math.pi,17); P = [V(math.cos(a)*2.5,2.6+math.sin(a)*2.3,0) for a in A]; p.tube([V(2.5,0,0)]+P+[V(-2.5,0,0)], .2, "#6b4f3a", 7); Q = [V(math.cos(a)*(2.5+.2*math.sin(a*14)),2.6+math.sin(a)*2.3,.2*math.cos(a*14)) for a in np.linspace(0,math.pi,40)]; p.tube(Q, .06, "#4f8a56", 5); [p.dot(q, .13, ["#ff9ae0","#ffe08a",VIO][i%3], 0) for i, q in enumerate(Q[::4])]
    r = [V(math.cos(b),0,math.sin(b))*.28 for b in np.arange(6)*math.pi/3]
    with p.lit(1.6): p.hull(np.array([V(0,5.9,0),V(0,4.75,0)]+[V(0,5.4,0)+q for q in r]), MOONB)
@part("magic","ride")
def _(p):
    p.cyl((0,.02,0), (0,.12,0), .95, .95, "#4a4560", 14); [p.beam((math.cos(a)*.75,0,math.sin(a)*.75), (math.cos(a)*.6,.5,math.sin(a)*.6), .12, "#2b2833") for a in np.arange(3)*2.09]; p.lathe([(.72,1.45),(.86,1.42),(.86,1.32),(.98,1.0),(.9,.6),(.55,.35),(0,.3)], "#34303f", 18)
    with p.lit(1.6): p.cyl((0,1.30,0), (0,1.36,0), .74, .74, "#7dff9a", 16); [p.dot((U(-.5,.5),1.42,U(-.5,.5)), U(.07,.16), "#b6ffc6") for _ in range(7)]
    for i, c in enumerate(("#8b2f4a","#2f5a8b","#3f7a4a")): p.box((0,.12+i*.2,1.45), (.95-i*.08,.18,.62), c, rot("y",12*i-10), bevel=.02); p.box((.03,.12+i*.2,1.45), (.92-i*.08,.13,.58), CREAMY, rot("y",12*i-10), bevel=.01)
    p.beam((.3,1.2,.1), (.75,2.1,.4), .07, "#8a5a33")
CREAMY = "#f3ead8"
@part("magic","figure")
def _(p):
    P = [[V(math.sin(a)*r, y, math.cos(a)*r) for r, y in ((.13,1.7),(.26,1.55),(.33,1.1),(.42,.5),(.52,.1))] for a in np.arange(12)*2*math.pi/12]; p.grid(P, PUR, loop_u=True, flip=True); p.dot((0,1.86,0), .22, "#e6bd94", 1); p.lathe([(.42,.03),(.4,-.02),(.2,.0)], "#46307f", 16) if False else None
    with p.at((0,2.0,0)): p.lathe([(0,.8),(.09,.45),(.2,.04),(.46,.0),(.46,-.05),(.18,-.03)], "#46307f", 14)
    p.hull(np.array([V(x,y,z) for x, y, z in ((-.17,1.82,.14),(.17,1.82,.14),(-.12,1.6,.24),(.12,1.6,.24),(0,1.2,.3),(0,1.7,.28))]), "#efeaf4"); [p.dot((s*.08,1.9,.19), .035, "#1f1b22") for s in (-1,1)]; p.beam((.55,0,.2), (.5,2.2,.2), .06, "#8a5a33"); p.bulb((.5,2.32,.2), .16, MOONB, 2.6); p.tube([V(.25,1.4,.05),V(.5,1.25,.2)], .1, PUR, 6)
@part("magic","tree1")
def _(p):
    p.tube([V(0,0,0),V(.15,1.0,0),V(-.1,2.2,.05),V(0,3.0,0)], lambda t: .32-.16*t, "#6d5a78", 8)
    for c, r in (((0,3.8,0),1.4),((1.0,3.2,.3),.95),((-1.0,3.1,-.2),1.0),((.1,3.0,1.0),.9)): 
        with p.lit(.18): p.blob(c, r, "#7a4fc0", "#ff9ed8", 2, .08)
    [p.bulb((math.cos(a)*1.6,2.7+.4*math.sin(a*3),math.sin(a)*1.6), .08, "#ffe9a8", 2.4) for a in np.arange(7)*.9]
@part("magic","tree2")
def _(p):
    for x, z, h, r, c in ((0,0,3.6,1.5,"#4a6fd8"),(1.1,.4,2.0,.8,"#c85ad0"),(-.9,.6,1.4,.6,"#3fb7c8")):
        p.cyl((x,0,z), (x,h,z), .14+r*.12, .1+r*.08, "#efe6f4", 9)
        with p.at((x,h,z)):
            with p.lit(.35): p.lathe([(0,r*.7),(r*.45,r*.6),(r*.85,r*.3),(r,0),(r*.85,-.08),(.1,.05)], c, 16)
            [p.bulb((math.cos(a)*r*.62,r*.48,math.sin(a)*r*.62), r*.10, "#fff3c4", 1.6) for a in np.arange(5)*1.257]
@part("magic","flowers")
def _(p): [(p.cyl((x,0,z),(x,h,z),.02,.015,"#5a7f6a",5), p.bulb((x,h+.03,z), .07, c, 1.8)) for x, z, h, c in ((-.2,0,.3,MOONB),(.15,.2,.4,"#ff9ae0"),(.05,-.25,.25,"#ffe08a"),(.3,-.1,.33,VIO),(-.3,.3,.28,"#ffe08a"))]
@part("magic","back")
def _(p):
    cols = ["#5f5a7a","#55506e"]
    for x, w, h, r in ((-14,5,16,1),(-7,4,24,1),(0,9,14,0),(6,4.5,30,1),(13,5,19,1),(19,3.5,13,1),(-20,3.5,12,1)):
        p.cyl((x,0,0), (x,h,0), w*.5, w*.46, cols[int(h)%2], 12); 
        if r: p.cone((x,h,0), w*.68, w*1.5, "#463280", 12)
        for k in range(4):
            with p.lit(1.8): p.box((x+U(-w*.25,w*.25),h*U(.35,.92),w*.47), (.45,.9,.08), "#ffd27a", vary=0)
    p.box((0,6,0), (34,12,3), "#55506e", bevel=.1)
    for x, y, r in ((-40,22,5),(34,27,6.5),(48,18,3.5)): p.hull(np.array([V(x+math.cos(a)*r*U(.85,1.1),y,math.sin(a)*r) for a in np.arange(10)*.63]+[V(x+U(-1,1),y-r*1.3,0)]), "#6a5f80"); p.blob((x,y+.2,0), r*.9, "#4f8a5a", "#9ad07a", 2, .06, (1,.25,1)); p.cyl((x,y,0), (x,y+r*.8,0), .3, .2, "#6d5a78", 6); p.blob((x,y+r,0), r*.4, "#7a4fc0", "#ff9ed8", 2, .08)

# ================================================================ medieval kingdom
KS, KS2, KR, KB = "#b3aa98", "#9d9483", "#b5342f", "#2f5aa8"
def banner(p, c, w, h, col, emblem, r=np.eye(3)):
    with p.at(c, r): p.plate([(-w/2,0),(-w/2,-h*.82),(0,-h),(w/2,-h*.82),(w/2,0)], .05, col); p.box((0,.03,0), (w+.16,.08,.08), "#7d5330"); p.slab(emblem, (0,-h*.42,.04), .03, "#f0c95a")
def battlement(p, w, d, y, col, n=5, s=.42):
    for i in range(n):
        x = -w/2+(i+.5)*w/n; [p.box((x,y+s/2,t*d/2), (w/n*.55,s,.28), col, bevel=.02) for t in (-1,1)]
    m = max(2, int(n*d/w)); [p.box((t*w/2,y+s/2,-d/2+(i+.5)*d/m), (.28,s,d/m*.55), col, bevel=.02) for i in range(m) for t in (-1,1)]
def turret(p, x, z, r, h, cols, roof=None, n=12):
    for i in range(int(h/.8)): p.cyl((x,i*.8,z), (x,i*.8+.79,z), r*(1.02 if i%2 else 1), r, cols[i%2], n)
    H = int(h/.8)*.8; p.cyl((x,H,z), (x,H+.5,z), r*1.05, r*1.25, cols[0], n)
    if roof: p.cone((x,H+.5,z), r*1.45, r*2.1, roof, n); p.cyl((x,H+.5+r*2.0,z), (x,H+.5+r*2.0+.9,z), .04, .03, "#7d5330", 5); p.slab([(0,.2),(0,-.2),(.7,0)], (x,H+r*2.0+1.15,z), .04, KR)
    else: [p.box((x+math.sin(a)*r*1.12,H+.7,z+math.cos(a)*r*1.12), (r*.42,.5,.26), cols[0], rot("y",math.degrees(a)), bevel=.02) for a in np.arange(7)*2*math.pi/7]
    return H
@part("kingdom","hall")
def _(p):
    walls(p, [KS,KS2,"#bdb4a2"], lambda x: 4.6, 4.6, .8, True); floor(p, "#8d8371"); p.box((0,4.65,0), (8.3,.2,6.4), KS2); battlement(p, 8.2, 6.2, 4.75, KS, 7); frame_door(p, "#8a806e", .36)
    for s in (-1,1): turret(p, s*4.0, 3.05, .72, 5.8, (KS,KS2), KB); banner(p, (s*3.1,4.2,3.14), .85, 2.0, [KR,KB][s > 0], star(.22,.5,4) if s < 0 else [(-.16,.2),(.16,.2),(.16,-.05),(0,-.25),(-.16,-.05)])
    p.box((0,3.95,3.14), (1.4,.9,.1), KR, bevel=.02); p.slab([(-.45,-.25),(-.5,.25),(-.22,0),(0,.32),(.22,0),(.5,.25),(.45,-.25)], (0,3.95,3.21), .05, "#f0c95a")
@part("kingdom","tower")
def _(p): turret(p, 0, 0, 1.6, 8.6, (KS,KS2), KR); [window(p, (math.sin(a)*1.62,y,math.cos(a)*1.62), .4, .9, "#ffd98a", "#6f6657", .9, rot("y",math.degrees(a))) for a, y in ((0,2.6),(.5,5.0),(-.4,7.0))]
@part("kingdom","mark")
def _(p):
    for i in range(9): p.cyl((0,i*.8,0), (0,i*.8+.79,0), 1.65-i*.08, 1.6-i*.08, ["#cfc5b0","#c0b6a1"][i%2], 12)
    p.cone((0,7.2,0), 1.35, 1.9, "#7a4a34", 12); p.box((0,1.0,1.55), (.8,1.9,.2), "#6b4a2e"); p.cyl((0,8.1,-.2), (0,8.1,.45), .14, .14, "#6b4a2e", 8); p.box((0,8.0,-.1), (.7,.7,.9), "#7a4a34")
    window(p, (0,4.2,1.35), .5, .7, "#ffd98a", "#6f6657", .8)
@part("kingdom","rotor")
def _(p):
    for k in range(4):
        r = rot("z",90*k+20); p.beam(r@V(0,.1,0), r@V(0,3.3,0), .10, "#6b4a2e"); p.sheet(np.array([[r@V(x,y,.03) for x in (.08,.75)] for y in np.linspace(.8,3.2,7)]), .03, "#efe6d0"); [p.beam(r@V(.05,y,.05), r@V(.78,y,.05), .05, "#6b4a2e") for y in np.linspace(.8,3.2,7)]
    p.cyl((0,0,-.1), (0,0,.2), .22, .16, "#6b4a2e", 8)
@part("kingdom","fence")
def _(p):
    for i, x in enumerate(np.arange(-1.14,1.2,.25)): h = 1.10; p.cyl((x,0,0), (x,h,0), .105, .10, ["#8d6a43","#7d5c3a","#97734a"][i%3], 7); 
    [p.box((0,y,.12), (2.52,.10,.07), "#6b4a2e", bevel=.01) for y in (.35,.88)]; p.box((0,1.15,0), (2.52,.10,.24), "#6b4a2e", bevel=.02)
@part("kingdom","arch")
def _(p):
    [turret(p, s*2.6, 0, .62, 4.4, (KS,KS2)) for s in (-1,1)]; [p.box((x,4.55,0), (.72,1.0,.8), [KS,KS2][i%2], bevel=.03) for i, x in enumerate(np.linspace(-1.75,1.75,6))]; battlement(p, 4.2, .8, 5.05, KS, 6, .36); [p.beam((x,4.1,0), (x,3.75,0), .08, "#4a4038") for x in np.linspace(-1.8,1.8,9)]; banner(p, (0,5.0,.44), .9, 1.0, KR, star(.18,.5,4))
@part("kingdom","ride")
def _(p):
    [p.box((s*.62,.55,0), (.16,.22,3.0), "#7d5330") for s in (-1,1)]; [p.box((0,.55,z), (1.3,.2,.2), "#7d5330") for z in (-1.3,0,1.3)]; [wheel(p, (s*.85,.42,z), .40, "#5d3f26", "#8a6a45", 6) for s in (-1,1) for z in (-1.0,1.0)]
    [p.beam((s*.55,.6,.2), (s*.55,1.9,0), .15, "#8d6a43") for s in (-1,1)]; [p.beam((s*.55,.6,-.9), (s*.55,1.8,0), .11, "#8d6a43") for s in (-1,1)]; p.beam((-.7,1.85,0), (.7,1.85,0), .16, "#6b4a2e"); p.beam((0,1.0,-.9), (0,2.5,1.25), .15, "#97734a"); p.lathe([(.32,.18),(.30,0),(0,-.08)], "#5d3f26", 10) if False else None; p.dot((0,2.72,1.3), .28, "#8f8a80", 1); p.box((0,.95,-.95), (.7,.6,.5), "#6f6657", bevel=.04)
@part("kingdom","figure")
def _(p):
    M, M2 = "#c3cad1", "#98a1aa"; [p.cyl((s*.17,0,0), (s*.17,.95,0), .12, .13, M2, 8) for s in (-1,1)]; p.lathe([(.30,1.75),(.38,1.45),(.30,1.0),(.36,.85),(0,.85)], M, 12); p.dot((0,1.95,0), .23, M, 1); p.box((0,1.95,.17), (.3,.06,.12), "#22252a"); p.cone((0,2.12,0), .07, .15, M2, 6); p.tube([V(0,2.2,0),V(0,2.45,-.12),V(0,2.35,-.38)], .07, KR, 6); [p.dot((s*.42,1.62,0), .17, M, 1) for s in (-1,1)]; p.beam((.5,1.55,0), (.52,.95,.2), .13, M2); p.cyl((.55,0,.3), (.55,2.7,.3), .035, .035, "#7d5330", 6); p.cone((.55,2.7,.3), .09, .35, M, 6)
    with p.at((-.52,1.2,.22), rot("y",-12)): p.plate([(-.3,.4),(.3,.4),(.3,-.1),(0,-.5),(-.3,-.1)], .07, KB); p.slab(star(.18,.45,4), (0,.05,.05), .03, "#f0c95a")
@part("kingdom","back")
def _(p):
    K, K2 = "#a9a194", "#989082"
    for x, r, h, c in ((-20,3.2,17,KB),(-10,2.6,23,KR),(0,4.0,30,KB),(10,2.6,23,KR),(20,3.2,17,KB)): turret(p, x, 0, r, h, (K,K2), c, 14); [window(p, (x+dx*r,h*f,math.sqrt(1-dx*dx)*r+.02), .7, 1.6, "#ffe0a0", "#6f6657", .8) for dx, f in ((0,.5),(.3,.75))]
    p.box((0,6,-1), (40,12,3), K, bevel=.05); battlement(p, 40, 3, 12, K2, 22, .9)

# ================================================================ post-apocalypse
RU, RU2, RU3, HAZ = "#a0562f", "#7d4527", "#8a8478", "#e2b62f"
def hazard(p, c, w, h, n=6):
    p.box(c, (w,h,.05), "#24221f", bevel=.005); [p.hull(np.array([V(c[0]-w/2+w*(i+.15)/n+dx+sh,c[1]+y,c[2]+z) for z in (.03,.045) for dx in (0,w/n*.45) for y, sh in ((-h/2,0),(h/2,w/n*.35))]), HAZ) for i in range(n)]
def trefoil(p, c, r):
    with p.at(c): p.plate(ngon(r,20), .04, HAZ); [p.slab([(0,0)]+[(r*.85*math.cos(t),r*.85*math.sin(t)) for t in np.linspace(a,a+1.047,6)], (0,0,.03), .02, "#24221f") for a in (.52,2.62,4.71)]; p.slab(ngon(r*.24,12), (0,0,.045), .02, HAZ); p.slab(ngon(r*.15,12), (0,0,.055), .02, "#24221f")
@part("wasteland","hall")
def _(p):
    walls(p, [RU,RU2,"#8f6a52",RU3,"#955230"], lambda x: 4.1+.35*math.sin(x*2.1), 3.5, .57, vary=.12); floor(p, "#5d564c"); 
    for i in range(8): x = -3.9+i*1.11; p.box((x,3.95+.1*math.sin(i*2),0), (1.16,.08,6.9), [RU2,RU3,RU,"#6d655a"][i%4], rot("x",U(-2,2))@rot("z",U(-5,5)), vary=.1)
    frame_door(p, "#4d463c", .24); hazard(p, (0,3.45,3.14), 4.4, .45, 11); [p.box((x,y,3.16), (1.0,.8,.06), c, rot("z",U(-12,12)), vary=.1) for x, y, c in ((-3.3,1.2,"#6d655a"),(3.2,2.2,RU3),(3.5,.9,"#54708a"))]; trefoil(p, (-3.2,2.4,3.22), .42)
    p.cyl((2.6,4.1,-1.5), (2.6,5.6,-1.5), .16, .16, "#4d463c", 8); [p.tube(ngon3((-2+i*.85,4.35,2.4), .33, 12, 0, rot("x",90)), .13, "#2b2926", 6, True) for i in range(3)]
@part("wasteland","tower")
def _(p):
    p.lathe([(1.05,8.4),(.98,6.2),(1.12,3.4),(1.7,0)], lambda i, j: ["#9b958a","#8a8479"][(i//3)%2], 18); p.lathe([(.9,8.35),(.9,7.4),(0,7.4)][::-1], "#3a3630", 18); [p.box((math.sin(a)*1.35,3.0,math.cos(a)*1.35), (.5,.7,.1), RU2, rot("y",math.degrees(a)), bevel=.02) for a in (.4,1.9)]; trefoil(p, (0,4.8,1.12), .5)
    with p.lit(1.2): p.cyl((0,7.4,0), (0,7.9,0), .88, .88, "#9dff4a", 14)
@part("wasteland","mark")
def _(p):
    R = rot("z",4)
    with p.at((0,0,0), R): [p.beam((s*1.0,0,t*1.0), (s*.2,8.0,t*.2), .13, RU) for s in (-1,1) for t in (-1,1)]; [p.beam(rot("y",90*q)@V(-1+.1*y,y,1-.1*y), rot("y",90*q)@V(1-.1*(y+1.6),y+1.6,1-.1*(y+1.6)), .06, RU2) for y in np.arange(0,6.5,1.6) for q in range(4)]; p.slab(ngon(1.1,16), (.5,5.6,.75), .12, RU3, rot("x",-25)@rot("y",20)); p.bulb((0,8.2,0), .14, "#ff4a2a", 3)
@part("wasteland","rotor")
def _(p):
    for k in range(7):
        if k == 3: continue
        r = rot("z",360/7*k); p.box(r@V(0,.95,0), (.34,1.5,.05), [RU3,RU,"#6d655a"][k%3], r@rot("y",28), bevel=.01, vary=.12)
    p.cyl((0,0,-.1), (0,0,.14), .2, .16, RU2, 8)
@part("wasteland","fence")
def _(p):
    for i, x in enumerate(np.linspace(-1.05,1.05,5)): h = [.98,.88,1.0,.8,.94][i]; p.box((x,h/2+.05,U(-.03,.03)), (.5,h,.05), [RU,RU3,RU2,"#54708a","#6d655a"][i], rot("z",U(-3,3)), bevel=.01, vary=.12)
    [p.box((x,.62,-.08), (.12,1.24,.12), "#4d463c") for x in (-1.25,0)]; p.beam((-1.26,1.15,0), (1.26,1.15,0), .11, "#5d564c"); p.tube([V(-1.2+t*2.4,1.02+.07*math.cos(t*40),.07*math.sin(t*40)) for t in np.linspace(0,1,44)], .012, "#8f897c", 3)
@part("wasteland","post")
def _(p): p.cyl((0,0,0), (0,2.4,0), .14, .14, "#5d564c", 8); [p.tube(ngon3((0,.18+.24*i,0), .22, 12, 0, rot("x",90)), .11, "#2b2926", 6, True) for i in range(4)]; p.bulb((0,2.5,0), .13, "#ff5a2a", 2.6)
@part("wasteland","arch")
def _(p):
    [p.beam((s*2.5,0,0), (s*2.35,4.6,0), .26, RU2) for s in (-1,1)]; p.beam((-3.0,4.5,0), (2.9,4.75,0), .3, RU); hazard(p, (0,3.95,.05), 4.2, .5, 10); trefoil(p, (0,5.35,.05), .6); [p.tube(ngon3((x,4.95,0), .3, 12), .12, "#2b2926", 6, True) for x in (-1.6,1.7)]; [p.cone((s*2.4,4.6,0), .1, .7, RU3, 5) for s in (-1,1)]
@part("wasteland","ride")
def _(p):
    p.box((0,.85,0), (1.25,.45,2.7), RU, bevel=.06); p.box((0,.95,1.3), (1.35,.3,.3), "#5d564c"); [p.cyl((s*.6,.5,z), (s*1.0,.5,z), .5, .5, "#2b2926", 12) for s in (-1,1) for z in (-.95,.95)]; [p.cyl((s*1.0,.5,z), (s*1.02,.5,z), .22, .2, RU3, 8) for s in (-1,1) for z in (-.95,.95)]
    [p.tube([V(s*.55,1.0,.5),V(s*.5,1.9,.25),V(s*.5,1.9,-.7),V(s*.55,1.0,-1.1)], .05, "#6d655a", 6) for s in (-1,1)]; [p.beam((-.5,1.9,z), (.5,1.9,z), .08, "#6d655a") for z in (.25,-.7)]; p.box((0,1.15,-.5), (.8,.5,.5), "#3a3630"); [p.cone((x,.95,1.45), .07, .01, RU3) or p.cyl((x,.95,1.42), (x,.95,1.72), .07, .005, "#b5afa2", 5) for x in (-.5,-.17,.17,.5)]; [p.bulb((s*.42,1.12,1.32), .1, "#ffe9a8", 2) for s in (-1,1)]
@part("wasteland","figure")
def _(p):
    p.beam((0,0,0), (0,1.3,0), .1, "#5d564c"); p.beam((-.75,1.5,0), (.75,1.5,0), .08, "#5d564c"); p.box((0,1.25,0), (.55,.8,.3), "#6b6a4a", bevel=.08); [p.box((s*.5,1.5,0), (.5,.2,.2), "#6b6a4a", bevel=.05) for s in (-1,1)]; p.dot((0,1.92,0), .24, "#4d4a3a", 1); [p.cyl((s*.1,1.97,.16), (s*.1,1.97,.25), .08, .08, "#9fd84a", 8) for s in (-1,1)]; p.cyl((0,1.82,.18), (0,1.78,.38), .08, .1, "#2b2926", 8); trefoil(p, (0,1.28,.18), .16)
@part("wasteland","tree1")
def _(p): branch(p, (0,0,0), (.15,1,0), 1.4, .26, "#5d5145", 3, 52, .68)
@part("wasteland","tree2")
def _(p): 
    with p.at((0,0,0), rot("z",9)): p.cyl((0,0,0), (0,6,0), .16, .12, "#5d5145", 7); p.beam((-1.2,5.4,0), (1.2,5.4,0), .13, "#5d5145"); [p.cyl((x,5.45,0), (x,5.7,0), .06, .05, "#8fa8a0", 6) for x in (-1.1,-.5,.5,1.1)]; p.tube([V(1.1,5.6,0),V(1.7,3.4,.2),V(1.9,.6,.3)], .02, "#24221f", 4)
@part("wasteland","back")
def _(p):
    r = np.random.default_rng(5)
    for i, x in enumerate(np.linspace(-64,64,17)):
        w, h, z = r.uniform(4.5,7), r.uniform(8,27)*(1.2-abs(x)/130), r.uniform(-7,4); col = ["#6f6a62","#7d776d","#625d56"][i%3]
        with p.at((x,0,z), rot("z",r.uniform(-4,4))):
            p.hull(np.array([V(a*w/2,y,b*2) for a in (-1,1) for b in (-1,1) for y in (0,h*(.72 if a*(1 if i%2 else -1) > 0 else 1))]), col)
            for k in range(3): 
                for j in range(int(h/2.2)): 
                    if j*2.2+1.5 < h*.68: p.box(((k-1)*w*.28,1.4+j*2.2,2.0), (w*.17,1.1,.1), "#2f2c29", vary=0)
            [p.beam((a,h*.7,0), (a+r.uniform(-1,1),h*.72+r.uniform(1,3),0), .16, RU2) for a in (-w*.3,w*.2)]

# ================================================================ pirate cove
BAM, BAM2, THA, DECK = "#cfa95f", "#b58f4a", "#d9b867", "#8a5f3a"
def skull(p, c, k=1., col="#f4ecd8"):
    with p.at(c, np.eye(3), k): p.dot((0,.06,0), .3, col, 1); p.box((0,-.24,.05), (.3,.2,.3), col, bevel=.05); [p.dot((s*.12,.04,.24), .085, "#1e1a16") for s in (-1,1)]; p.dot((0,-.09,.27), .04, "#1e1a16")
def flag(p, c, w, h, col="#1e1c22"):
    p.sheet(np.array([[V(c[0]+w*t,c[1]-h*v+.12*math.sin(t*5),c[2]+.12*math.sin(t*6)) for v in (1,0)] for t in np.linspace(0,1,8)]), .03, col)
@part("pirate","hall")
def _(p):
    walls(p, [BAM,BAM2,"#d9b56c"], tri(3.2,5.4), 3.2, .4); floor(p, DECK); 
    for i in range(6): k = i/5; gable(p, [THA,"#cda957"], 3.2-.18*k+.10*i, 5.4+.10*i-.0, .75-.10*i, 9, .13) if i in (0,2,4) else None
    frame_door(p, "#7a5330"); p.box((0,3.75,3.2), (2.7,.8,.1), DECK); skull(p, (0,3.8,3.35), .95); [p.beam((s*.95-.35,3.5,3.28), (s*.95+.35,4.0,3.28), .08, "#f4ecd8", .04) for s in (-1,1)]; [window(p, (s*3.2,1.7,3.1), .8, .9, "#ffd98a", "#7a5330", 1.0) for s in (-1,1)]; [(p.cyl((s*4.3,0,3.6),(s*4.3,2.1,3.6),.07,.06,"#7a5330",6), p.bulb((s*4.3,2.3,3.6), .2, "#ffa53a", 2.4)) for s in (-1,1)]
@part("pirate","tower")
def _(p):
    for i in range(6): p.cyl((0,i*1.25,0), (0,i*1.25+1.24,0), 1.65-i*.14, 1.52-i*.14, ["#f4efe4","#d0453c"][i%2], 16)
    p.cyl((0,7.5,0), (0,7.7,0), 1.2, 1.2, "#3a3f4a", 14); 
    with p.lit(2.2): p.cyl((0,7.7,0), (0,8.6,0), .62, .62, "#ffe08a", 12)
    [p.beam((math.cos(a)*.85,7.7,math.sin(a)*.85), (math.cos(a)*.85,8.6,math.sin(a)*.85), .07, "#3a3f4a") for a in np.arange(6)*1.047]; p.cone((0,8.6,0), 1.15, .95, "#d0453c", 14)
@part("pirate","mark")
def _(p):
    p.hull(np.array([V(x,y,z) for x, y, z in ((-1.6,0,1.2),(1.6,0,1.2),(-1.9,1.6,1.4),(1.9,1.6,1.4),(-1.4,0,-1.3),(1.4,0,-1.3),(-1.6,2.4,-1.5),(1.6,2.4,-1.5))]), DECK); p.box((0,1.75,1.42), (3.9,.18,.2), "#6b4527"); p.cyl((0,1.5,0), (0,9.6,0), .2, .13, "#7a5330", 8)
    for y, w, h in ((7.6,3.6,1.8),(4.9,4.4,2.2)): p.beam((-w/2-.2,y,.1), (w/2+.2,y,.1), .13, "#7a5330"); p.sheet(np.array([[V(x*(1-.05*v),y-h*v,.15+.55*math.sin(v*math.pi)) for v in np.linspace(1,0,6)] for x in np.linspace(-w/2,w/2,7)]), .03, lambda i, j: "#efe5cf" if i%2 else "#e4d8bd")
    p.cyl((0,8.3,0), (0,8.9,0), .45, .55, "#6b4527", 9); flag(p, (.1,10.2,0), 1.5, .9); p.cyl((0,9.5,0), (0,10.3,0), .06, .05, "#7a5330", 5); skull(p, (.75,9.8,.12), .42)
@part("pirate","fence")
def _(p):
    [p.cyl((x,0,0), (x,1.26,0), .09, .085, BAM2, 7) for x in (-1.25,0)]; [p.cyl((-1.26,y,.05), (1.26,y,.05), .055, .055, BAM, 7) for y in (.4,.78,1.14)]; [p.ring(.105,.028,"#efe3c6",8,5,wave=lambda a, y=y: y) if x == 0 else None for x in (0,) for y in (.4,.78,1.12)]; [p.beam((x-.3,.4,.0), (x+.3,.78,.0), .06, BAM2) for x in (-.62,.62)]
@part("pirate","post")
def _(p): p.cyl((0,0,0), (0,2.3,0), .17, .15, DECK, 9); [p.ring(.17,.04,"#efe3c6",10,5,wave=lambda a, y=y: y) for y in (1.9,2.0,2.1)]; skull(p, (0,2.55,0), .75)
@part("pirate","arch")
def _(p):
    for z in (-.28,.28): P = [V(math.cos(a)*2.6,.1+math.sin(a)*4.9,z*(1-.3*math.sin(a))) for a in np.linspace(0,math.pi,21)]; p.tube(P, lambda t: .10+.09*abs(math.cos(t*math.pi)), "#efe6d2", 7)
    skull(p, (0,5.0,.35), 1.35); p.box((0,3.85,.05), (2.6,.6,.1), DECK, rot("z",-3)); [p.tube([V(s*1.1,4.75,.05),V(s*1.15,4.15,.05)], .02, "#d9c79a", 4) for s in (-1,1)]; p.slab([(-.8,.1),(.55,.1),(.55,.24),(.95,0),(.55,-.24),(.55,-.1),(-.8,-.1)], (0,3.85,.12), .03, "#d0453c", rot("z",-3))
@part("pirate","ride")
def _(p):
    Z = np.linspace(-1.6,1.6,9); w = lambda z: .85*(1-abs(z/1.75)**2.6)+.03; P = [[V(math.sin(a)*w(z)*(1 if abs(a) > .5 else 1),.95+.25*(abs(z)/1.6)**3-math.cos(a)*(.8*(1-abs(z/1.8)**3)),z) for a in np.linspace(-1.57,1.57,9)] for z in Z]; p.sheet(np.array(P), .06, lambda i, j: DECK if j%2 else "#9b6c43", "#6b4527"); [p.box((0,.85,z), (1.4,.08,.3), "#a87a4c") for z in (-.7,.5)]
    p.box((0,.75,-.15), (.75,.45,.5), "#7a4a28", bevel=.04); p.box((0,1.02,-.30), (.77,.12,.4), "#7a4a28", rot("x",-35)); [p.dot((U(-.28,.28),1.0+U(0,.08),U(-.3,.08)), .08, "#f4c63f", 0) for _ in range(14)]; p.bulb((0,1.1,-.1), .07, "#fff3b0", 1.2)
@part("pirate","figure")
def _(p):
    p.beam((0,.75,0), (0,1.6,0), .07, "#f0e8d4"); [p.tube([V(-.24,y,0),V(0,y-.03,.17),V(.24,y,0)], .03, "#f0e8d4", 5) for y in (1.5,1.36,1.22)]; [p.beam((s*.1,.8,0), (s*.17,0,.05), .07, "#f0e8d4") for s in (-1,1)]; p.beam((-.3,1.58,0), (.3,1.58,0), .07, "#f0e8d4"); p.beam((.3,1.58,0), (.62,1.25,.2), .06, "#f0e8d4"); p.beam((-.3,1.58,0), (-.55,1.2,.15), .06, "#f0e8d4"); skull(p, (0,1.92,0), .7); p.sheet(np.array([[V(.62+.12*math.sin(t*2),1.2+t*.9,.2+w) for w in (-.04,.07)] for t in np.linspace(0,1,6)]), .02, "#cfd6dc")
    with p.at((0,2.12,0), k=1.35): p.hull(np.array([V(x,y,z) for x, y, z in ((-.3,0,.12),(.3,0,.12),(-.3,0,-.12),(.3,0,-.12),(0,.24,.03),(-.16,.17,0),(.16,.17,0))]), "#26232a"); p.beam((-.3,.02,.13), (.3,.02,.13), .03, "#e8b93f")
def palm(p, bend, h, n=8, coco=True):
    P = [V(bend*(t**1.7),h*t,0) for t in np.linspace(0,1,8)]; [p.cyl(P[i], P[i+1]+(P[i+1]-P[i])*.05, .22-.012*i, .17-.012*i, ["#a5814f","#92703f"][i%2], 8) for i in range(7)]; T = P[-1]
    for k in range(n):
        a = k*2*math.pi/n+.3; L = U(1.9,2.4); d = V(math.cos(a),0,math.sin(a)); q = V(-d[2],0,d[0]); G = []
        for t in np.linspace(0,1,7): c = T+d*L*t+V(0,.75*t-1.75*t*t,0); w = .30*math.sin(math.pi*min(1,t*.9+.12)); G.append([c+q*w-V(0,.16*w/.3,0), c+V(0,.05,0), c-q*w-V(0,.16*w/.3,0)])
        p.sheet(np.array(G)[::-1] if True else G, .02, lambda i, j: "#5fa04a" if i%2 else "#4f8c3e")
    if coco: [p.dot(T+V(math.cos(a)*.2,-.14,math.sin(a)*.2), .13, "#6b4527", 1) for a in (0,2,4)]
@part("pirate","tree1")
def _(p): palm(p, .9, 4.6)
@part("pirate","tree2")
def _(p): palm(p, -1.5, 5.4, 7)
@part("pirate","back")
def _(p):
    with p.at((14,-3.4,0), rot("y",16), 1.25):
        Z = np.linspace(-1,1,11); G = [[V(z*13,5.2+2.8*abs(z)**3*(1.2 if z > 0 else 1)-math.cos(a)*5.0*(1-abs(z)**4),math.sin(a)*3.2*(1-abs(z)**3.2)) for a in np.linspace(-1.57,1.57,9)] for z in Z]; p.sheet(np.array(G)[::-1], .2, lambda i, j: ["#6b4527","#7a5330"][j%2], "#4d3220"); p.box((0,5.3,0), (20,.25,5), "#a87a4c"); p.box((-9.5,7.8,0), (5,3.2,4.6), "#7a5330"); [p.bulb((-11+i*1.6,8,2.4), .42, "#ffd98a", 1.6) for i in range(3)]; p.beam((11,7.5,0), (18,11,0), .4, "#7a5330")
        for x, h in ((-6,20),(1,24),(7.5,18)):
            p.cyl((x,5,0), (x,h,0), .35, .2, "#7a5330", 8)
            for v in range(3): y = h-1.5-v*(h-9)/3; w = 5.5+v*1.0; g = (h-9)/3-.4; p.beam((x-w/2,y,.3), (x+w/2,y,.3), .22, "#7a5330"); p.sheet(np.array([[V(x+q*w/2,y-g*t,.4+1.1*math.sin(t*math.pi)) for t in np.linspace(1,0,5)] for q in np.linspace(-1,1,6)]), .06, "#efe5cf")
        flag(p, (1.2,25.5,0), 3.5, 2.0)
    for x, r in ((-46,11),(-30,7),(52,9)): p.blob((x,-1,-6), r, "#6f8f56", "#a8c878", 2, .08, (1.5,.55,1)); palm(p, .5, 1) if False else None

# ================================================================ samurai
LAC, LAC2, INKK, PAPER = "#c5372c", "#9d2a22", "#2a2730", "#f6efdc"
def pagoda_roof(p, w, d, y, h, col=INKK, trim=LAC2, lift=.45):
    n = 9; e = [(1,0),(0,1),(-1,0),(0,-1)]
    for k in range(4):
        a, b = (w/2, d/2); c0 = [(-1,1),(1,1),(1,-1),(-1,-1)]; p0, p1 = c0[k], c0[(k+1)%4]; G = []
        for t in np.linspace(0,1,n):
            x = (p0[0]+(p1[0]-p0[0])*t); z = (p0[1]+(p1[1]-p0[1])*t); u = abs(2*t-1)**3*lift; G.append([V(x*a*q, y+h*(1-q)**1.35*1.0+(u*q**6), z*b*q) for q in (1,.82,.6,.38,.18)])
        p.sheet(np.array(G), .09, lambda i, j: col if i%2 else "#35313c", trim)
def shoji(p, c, w, h, n=3, r=np.eye(3)):
    with p.at(c, r):
        with p.lit(.45): p.box((0,0,0), (w,h,.05), PAPER, bevel=.005, vary=0)
        [p.box((-w/2+w*i/n,0,.04), (.05,h,.04), "#6b4a34", bevel=.005) for i in range(n+1)]; [p.box((0,-h/2+h*i/4,.04), (w,.045,.04), "#6b4a34", bevel=.005) for i in range(5)]
@part("samurai","hall")
def _(p):
    walls(p, ["#efe4cc","#e8dcc2"], lambda x: 3.6, 3.6, 1.0, True); floor(p, "#a8845a"); [p.box((x,1.8,3.08), (.24,3.6,.24), LAC) for x in (-4,-2.5,2.5,4)]; p.box((0,3.15,3.1), (8.3,.26,.26), LAC); p.box((0,3.6,3.1), (8.4,.2,.3), LAC2); [shoji(p, (s*3.25,1.7,3.1), 1.15, 2.6) for s in (-1,1)]
    pagoda_roof(p, 10.4, 8.6, 3.7, 1.9); p.box((0,5.05,0), (5.2,.9,3.6), "#efe4cc"); [p.box((x,5.05,1.82), (.16,.9,.1), LAC) for x in np.linspace(-2.5,2.5,6)]; pagoda_roof(p, 7.0, 5.4, 5.5, 1.8); p.box((0,7.15,0), (2.6,.22,.35), INKK); [p.cone((s*1.3,7.2,0), .14, .5, "#e8b93f", 6) for s in (-1,1)]
    [(p.tube([V(s*1.7,3.0,3.3),V(s*1.7,2.75,3.3)], .02, INKK, 4), p.bulb((s*1.7,2.5,3.3), .26, "#ff6a4a", 1.3)) for s in (-1,1)]
@part("samurai","tower")
def _(p):
    for i in range(4): w = 2.5-.3*i; y = i*2.15; p.box((0,y+.85,0), (w,1.7,w), "#efe4cc"); [p.box((sx*w/2,y+.85,sz*w/2), (.18,1.7,.18), LAC) for sx in (-1,1) for sz in (-1,1)]; shoji(p, (0,y+.85,w/2+.02), w*.5, 1.1); pagoda_roof(p, w+1.7, w+1.7, y+1.7, .75, lift=.3)
    p.cyl((0,9.0,0), (0,11.0,0), .07, .04, "#e8b93f", 6); [p.ring(.24-.03*k,.05,"#e8b93f",10,5,wave=lambda a, k=k: 9.4+k*.32) for k in range(4)]
@part("samurai","mark")
def _(p):
    p.box((0,.2,0), (2.4,.4,2.4), "#8f8a80"); [p.box((sx*.95,2.6,sz*.95), (.24,4.6,.24), LAC) for sx in (-1,1) for sz in (-1,1)]; [p.box((0,y,s*.95), (2.3,.2,.2), LAC2) for y in (4.2,4.8) for s in (-1,1)]; pagoda_roof(p, 4.4, 4.4, 4.95, 1.9); p.lathe([(0,4.35),(.42,4.25),(.55,3.8),(.6,2.9),(.72,2.55),(.62,2.55)], "#6f8a6a", 16); p.beam((1.2,3.0,1.2), (.4,3.0,1.0), .18, "#8a6a45"); p.cone((0,6.8,0), .16, .8, "#e8b93f", 6)
@part("samurai","fence")
def _(p):
    [p.box((x,.62,0), (.17,1.24,.17), LAC, bevel=.02) for x in (-1.25,0)]; p.box((0,1.13,0), (2.52,.13,.2), LAC, bevel=.02); p.box((0,.3,0), (2.52,.10,.12), LAC2, bevel=.01); [p.box((x,.7,0), (.055,.75,.055), LAC2, bevel=.005) for x in np.arange(-1.07,1.2,.178)]; p.cyl((-1.25,1.24,0), (-1.25,1.30,0), .12, .10, "#e8b93f", 8)
@part("samurai","post")
def _(p): p.box((0,.3,0), (.5,.6,.5), "#8f8a80"); p.box((0,1.1,0), (.24,1.2,.24), "#9d978c"); p.box((0,1.95,0), (.5,.55,.5), "#8f8a80"); p.bulb((0,1.95,.2), .17, "#ffd27a", 1.8); pagoda_roof(p, .95, .95, 2.22, .4, "#7d776d", "#6d675d", .1)
@part("samurai","arch")
def _(p):
    [p.cyl((s*2.6,0,0), (s*2.42,4.7,0), .26, .22, LAC, 12) for s in (-1,1)]; [p.cyl((s*2.6,0,0), (s*2.59,.5,0), .32, .31, INKK, 12) for s in (-1,1)]; p.box((0,3.85,0), (5.7,.34,.26), LAC); G = [[V(x,4.75+.35*(abs(x)/3.5)**2.5+y,z) for y, z in ((0,.24),(.42,.32),(.42,-.32),(0,-.24))] for x in np.linspace(-3.5,3.5,13)]; p.grid(G, lambda i, j: INKK if j == 1 else LAC, loop_v=True); [p.hull(np.array(g if False else [q for q in G[i]]+[q+V(.02*(1 if i else -1),0,0) for q in G[i]]), LAC2) for i in (0,-1)]; p.box((0,4.3,0), (.5,.6,.2), INKK); p.tube([V(x,3.55-.35*(1-(x/2.3)**2),.2) for x in np.linspace(-2.3,2.3,13)], .08, "#e6d3a0", 6); [p.slab([(0,0),(.14,-.18),(0,-.2),(.14,-.42),(-.1,-.24),(.02,-.22),(-.12,0)], (x,3.35,.24), .02, PAPER) for x in (-1.2,0,1.2)]
@part("samurai","ride")
def _(p):
    p.box((0,.75,0), (1.5,.14,2.8), "#8a6a45"); [wheel(p, (s*.88,.6,0), .6, "#5d3f26", "#c9a15a") for s in (-1,1)]
    for i, (x, y, z) in enumerate([(x,.82,z) for x in (-.4,.4) for z in (-.85,0,.85)]+[(0,1.52,z) for z in (-.42,.42)]):
        with p.at((x,y,z)): p.cyl((0,0,0), (0,.66,0), .34, .37, "#f0e2c0", 12); [p.ring(.36,.025,"#c9a15a",12,4,wave=lambda a, q=q: q) for q in (.12,.54)]; p.slab(ngon(.2,14), (0,.33,.365), .02, [LAC,"#2f5a8b","#3f7a4a"][i%3]); p.cyl((0,.66,0), (0,.7,0), .3, .3, "#c9a15a", 10)
@part("samurai","figure")
def _(p):
    A, A2 = "#8b2430", "#2f2b38"; [p.cyl((s*.18,0,0), (s*.18,.8,0), .12, .14, A2, 8) for s in (-1,1)]; [p.box((x,.85-.0,z), (.32,.5,.07), A, rot("x",t), bevel=.02) for x, z, t in ((-.17,.24,-14),(.17,.24,-14),(-.17,-.24,14),(.17,-.24,14))]; [p.box((0,1.12+.17*i,0), (.66-.02*i,.16,.46), [A,A2][i%2], bevel=.03) for i in range(4)]; [p.box((s*(.45+.06*i),1.62-.15*i,0), (.3,.13,.44), [A,A2][i%2], rot("z",-s*28), bevel=.02) for s in (-1,1) for i in range(3)]
    p.dot((0,1.98,0), .2, "#1f1b22", 1); p.box((0,1.9,.15), (.26,.2,.1), A, bevel=.03); p.lathe([(0,.3),(.2,.24),(.27,.06),(.42,-.12),(.40,-.14),(.24,0)], A2, 14) if False else None
    with p.at((0,2.0,0)): p.lathe([(0,.27),(.18,.21),(.25,.05),(.42,-.14),(.38,-.15),(.22,.0)], A2, 14); [p.tube([V(s*.08,.16,.2),V(s*.22,.34,.24),V(s*.26,.58,.18)], lambda t: .045*(1-t)+.01, "#e8b93f", 6) for s in (-1,1)]; p.slab(ngon(.08,10), (0,.17,.26), .03, "#e8b93f")
    p.beam((.62,.9,.25), (.62,2.2,-.1), .05, "#cfd6dc", .02); p.beam((.62,.65,.32), (.62,.92,.25), .06, INKK); [p.bulb((s*.07,2.0,.19), .025, "#ffd27a", 1.5) for s in (-1,1)]
def blossom(p, lo, hi, trunk="#5d4038", petals=None):
    p.tube([V(0,0,0),V(.25,1.0,.1),V(-.1,2.0,0),V(.15,2.9,0)], lambda t: .32-.17*t, trunk, 8); p.tube([V(-.05,1.8,0),V(-.9,2.7,.2)], .11, trunk, 6); p.tube([V(0,2.0,0),V(1.0,2.8,-.2)], .11, trunk, 6)
    for c, r in (((.1,3.7,0),1.35),((1.25,3.1,-.2),1.0),((-1.2,3.05,.25),1.05),((.1,3.2,1.0),.85),((-.1,3.3,-1.0),.9)): p.blob(c, r, lo, hi, 2, .10, (1.1,.75,1.1))
@part("samurai","tree1")
def _(p): blossom(p, "#e58aa8", "#ffe1ea")
@part("samurai","tree2")
def _(p):
    for k in range(9):
        a = k*2.4; r = .2+.09*k; x, z, h = math.cos(a)*r, math.sin(a)*r, U(3.8,5.6); lean = V(x*.35,h,z*.35); n = 6; [p.cyl(V(x,0,z)+lean*(i/n), V(x,0,z)+lean*((i+.96)/n), .06, .055, ["#7fae52","#8fbd60"][i%2], 6) for i in range(n)]
        for j in range(5): b = U(0,6.3); c = V(x,0,z)+lean*U(.55,1.0); d = V(math.cos(b),-.25,math.sin(b)); q = V(-d[2],0,d[0])*.10; t = [c, c+d*.35+q, c+d*.75, c+d*.35-q]; p.tris([np.array([t[0],t[1],t[2]]),np.array([t[0],t[2],t[3]]),np.array([t[2],t[1],t[0]]),np.array([t[3],t[2],t[0]])], "#6f9e48")
@part("samurai","back")
def _(p):
    r = np.random.default_rng(3); n = 26
    for x, z, w, h, cap in ((4,-20,40,34,.60),(-48,-4,20,13,2),(50,-6,22,15,2)):
        R = [[V(x+math.cos(a)*w*k*(1+.04*math.sin(a*7)),h*(1-k)**1.55*1.0,z+math.sin(a)*w*.5*k) for k in (.07,.16,.28,.42,.6,.8,1)] for a in np.arange(n)*2*math.pi/n]; p.grid(R, lambda i, j, cap=cap: ("#f6f8fc" if j <= 1+(i%3 == 0) and cap < 1 else ["#7f8fb0","#7485a6"][i%2] if cap < 1 else ["#7f9a7a","#738e70"][i%2]), loop_u=True, flip=True); 
        if cap < 1: p.hull(np.array([R[i][0] for i in range(n)]+[V(x,h*.86,z)]), "#ffffff")

# ================================================================ pizza town
CRUST, CRUST2, CHEESE, SAUCE, PEP, BASIL, KRAFT, KRAFT2, TEAL, CREAM = "#c98a45", "#b87636", "#f6cf62", "#c8452a", "#a83226", "#4f8f3a", "#c79a64", "#b5874f", "#2f7f86", "#f8ecd0"
def leaf3(p, c, r, k=1., col=BASIL):
    with p.at(c, r, k): p.plate([(0,0),(.20,.16),(.26,.40),(.17,.66),(0,.86),(-.17,.66),(-.26,.40),(-.20,.16)], .05, col)
def pizza(p, R, seed=4, slices=8, thick=.16, top=True):
    """Lies in the XY plane and faces +Z."""
    r = np.random.default_rng(seed); p.plate(ngon(R*.95, 32), thick, SAUCE); p.slab(ngon(R*.86, 32), (0,0,thick*.55), .06, CHEESE); p.tube(ngon3((0,0,.02), R*.95, 32), R*.075, CRUST, 7, True)
    for k in range(slices): a = 2*math.pi*k/slices; p.beam((0,0,thick*.55+.03), (math.cos(a)*R*.86,math.sin(a)*R*.86,thick*.55+.03), .045, "#d9a23f")
    if not top: return
    for k in range(slices):
        for q, f in ((.34,.5),(.66,.28),(.66,.74)): a = 2*math.pi*(k+f+r.uniform(-.06,.06))/slices; c = V(math.cos(a)*R*q,math.sin(a)*R*q,thick*.55+.05); pineapple(p, c, R*.10, 20*k)
        a = 2*math.pi*(k+.5)/slices; ham(p, (math.cos(a)*R*.52,math.sin(a)*R*.52,thick*.55+.05), R*.10, 50*k)
def pineapple(p, c, r, a=0):
    """A ring with golden edges."""
    with p.at(c, rot("z",a), r):
        n = 16; o, i = ngon3((0,0,0), 1.05, n), ngon3((0,0,0), .36, n)
        for k in range(n):
            q = (k+1)%n; z = V(0,0,.34); col = srgb("#ffb400" if k%2 else "#ffcc1f")
            for t in ((o[k]+z,o[q]+z,i[q]+z),(o[k]+z,i[q]+z,i[k]+z),(o[k],o[q],o[q]+z),(o[k],o[q]+z,o[k]+z),(i[q],i[k],i[k]+z),(i[q],i[k]+z,i[q]+z)): p.tris([np.array(t)], col if t[0][2] > .1 else srgb("#d98a10"))
def ham(p, c, r, a=0): 
    with p.at(c, rot("z",a), r): p.slab([(.95,.5),(.55,.95),(-.6,.9),(-.95,.3),(-.8,-.75),(.15,-.95),(.9,-.55)], (0,0,.12), .28, "#f0848e"); p.slab([(.5,.2),(.1,.45),(-.45,.3),(-.35,-.3),(.3,-.4)], (0,0,.28), .08, "#f8aeb2")
def slice_up(p, c, w, h, k=0., top=True):
    """A slice standing on its tip."""
    with p.at(c), p.lit(k):
        p.plate([(-w/2,h),(0,0),(w/2,h)], .22, CHEESE, SAUCE); p.beam((-w*.56,h,0), (w*.56,h,0), h*.17, CRUST, h*.17); top and [(pineapple if i%2 == 0 else ham)(p, (x*w,y*h,.11), w*.11, 40*i) for i, (x, y) in enumerate(((-.2,.78),(.17,.72),(.0,.48),(.0,.88)))]
def tomato(p, c, r):
    p.blob(c, r, "#b5301f", "#e8543a", 2, .02, (1,.86,1)); [p.slab([(0,0),(.09,.22),(0,.5),(-.09,.22)], V(*c)+V(0,r*.84,0), .02, BASIL, rot("y",72*k)@rot("x",78), r) for k in range(5)]; p.cyl(V(*c)+V(0,r*.8,0), V(*c)+V(0,r*1.08,0), r*.07, r*.05, "#4a7a34", 6)
def pin(p, x, h, r=.085):
    """A rolling pin standing on its handle."""
    p.cyl((x,0,0), (x,.16,0), r*.5, r*.5, "#8a5a33", 8); p.cyl((x,.16,0), (x,h-.16,0), r, r, "#d9ab6c", 12); p.cyl((x,h-.16,0), (x,h,0), r*.5, r*.5, "#8a5a33", 8); p.dot((x,h+.02,0), r*.62, "#8a5a33", 1)
@part("pizza","hall")
def _(p):
    walls(p, ["#a8553c","#b26146","#9d4d37","#ab5a40"], lambda x: 4.3, 4.3, .8); floor(p, "#d8c3a0"); r = np.random.default_rng(6)
    for s in (-1,1):                                                                             # single lighter bricks
        for i in range(16): p.box((s*r.uniform(2.75,3.85),.25+.24*i,3.085), (.34,.11,.03), ["#c67a5a","#8a4030","#d08c6c"][i%3], bevel=.005)
        for i in range(26): p.box((s*4.08,r.uniform(.2,4.0),r.uniform(-2.7,2.7)), (.03,.11,.34), ["#c67a5a","#8a4030","#d08c6c"][i%3], bevel=.005)
    p.box((0,4.36,0), (8.5,.2,6.5), CREAM); p.box((0,4.52,0), (8.2,.16,6.2), "#8d8276"); [p.box((x,4.62,z), sz, CREAM) for x, z, sz in ((0,3.12,(8.5,.36,.24)),(0,-3.12,(8.5,.36,.24)),(4.14,0,(.24,.36,6.2)),(-4.14,0,(.24,.36,6.2)))]
    for i in range(14): x = -3.9+.6*i; p.box((x,3.06,3.68), (.59,.07,1.35), [TEAL,CREAM][i%2], rot("x",24), bevel=.01, vary=.02); p.slab([(-.295,0),(-.21,-.2),(0,-.28),(.21,-.2),(.295,0)][::-1], (x,2.78,4.30), .05, [TEAL,CREAM][i%2])
    frame_door(p, CREAM); [window(p, (s*3.25,1.55,3.1), .95, 1.5, "#ffd98a", CREAM, 1.1) for s in (-1,1)]
    # The sign is a wooden pizza peel: a rounded blade and a long handle with a hole.
    n = 9; blade = [(2.1*x if abs(x) < 1 else x*2.1,y) for x, y in ()]+[(-1.75+.62*math.cos(a),.62*math.sin(a)) for a in np.linspace(math.pi/2,math.pi*1.5,n)]+[(1.55,-.62),(1.95,-.34),(2.15,-.15),(2.15,.15),(1.95,.34),(1.55,.62)]
    p.slab(blade, (-.55,3.98,3.17), .12, "#e0b87c"); p.slab([(x*.965+.02,y*.90) for x, y in blade], (-.55,3.98,3.235), .02, "#edcb95"); [p.box((-.75,3.98+y,3.25), (3.0,.012,.01), "#d3a668", bevel=.001) for y in (-.42,-.28,.30,.44)]
    p.box((2.45,3.98,3.17), (1.9,.27,.12), "#d3a668", bevel=.04); p.slab(ngon(.085,12), (3.18,3.98,3.24), .02, "#5d3f26"); [p.bulb((s*1.55-.4,4.72,3.55), .10, "#ffe2a0", 2.2) for s in (-1,1)]; [p.beam((s*1.55-.4,4.75,3.2), (s*1.55-.4,4.78,3.55), .05, "#4d463f") for s in (-1,1)]
    slice_up(p, (0,4.75,2.5), 2.9, 2.9, .12, False); [p.beam((s*.9,4.6,2.2), (s*.8,6.7,2.35), .1, "#4d463f") for s in (-1,1)]
    # The oven at the back, visible through the open front.
    p.lathe([(0,3.1),(.7,2.95),(1.25,2.45),(1.5,1.7),(1.55,0)], "#d9c2a0", 20) if False else None
    with p.at((0,0,-1.6)): p.blob((0,1.15,0), 1.65, "#c9b08c", "#ead8b6", 2, .02, (1.05,.95,.72)); p.box((0,.45,.25), (3.4,.9,2.1), "#9d4d37"); p.box((0,.95,.35), (3.6,.12,2.3), "#d8c3a0"); p.slab(ngon(.72,18,(1,.8)), (0,1.35,1.12), .1, "#2a1712")
    with p.lit(2.0): p.slab(ngon(.55,16,(1,.6)), (0,1.25,-.41), .06, "#ff8a2e"); p.slab(ngon(.32,12,(1,.7)), (0,1.2,-.36), .06, "#ffd24a")
    p.box((-2.6,5.3,-1.8), (1.0,2.2,1.0), "#9d4d37"); p.box((-2.6,6.45,-1.8), (1.25,.2,1.25), CREAM); [p.cyl((-2.6,6.5,-1.8+z), (-2.6,6.9,-1.8+z), .16, .19, "#6d5a4e", 10) for z in (-.25,.25)]
@part("pizza","tower")
def _(p):
    r = np.random.default_rng(9); y = 0.
    for i in range(15):
        w = 2.55+r.uniform(-.06,.06); a = r.uniform(-9,9); c = V(r.uniform(-.09,.09), 0, r.uniform(-.09,.09)); R = rot("y",a)
        with p.at(c+V(0,y,0), R): p.box((0,.25,0), (w,.48,w), [KRAFT,"#d0a670"][i%2], bevel=.03, vary=.03); p.box((0,.38,0), (w+.05,.05,w+.05), KRAFT2, bevel=.01); p.slab(ngon(.17,14), (0,.2,w/2+.01), .03, [TEAL,SAUCE,"#e8a83a"][i%3]); p.slab(ngon(.17,14), (w/2+.01,.2,0), .03, [TEAL,SAUCE,"#e8a83a"][i%3], rot("y",90))
        y += .5
    with p.at((0,y,0), rot("y",12)):                                                            # the top box stands open
        p.box((0,.12,0), (2.6,.22,2.6), KRAFT); p.box((0,1.25,-1.55), (2.6,2.5,.1), "#d9b27c", rot("x",-14))
        with p.at((0,.27,0), rot("x",-90)): pizza(p, 1.12, 12)
@part("pizza","mark")
def _(p):
    p.cyl((0,0,0), (0,.35,0), 1.5, 1.4, "#9d4d37", 16); p.cyl((0,.35,0), (0,.5,0), 1.55, 1.55, CREAM, 16); p.cyl((0,.5,0), (0,8.1,-.1), .30, .22, "#d9ab6c", 12)
    p.dot((0,8.1,0), .34, "#8a5a33", 1); p.cyl((0,8.1,0), (0,8.1,.5), .16, .16, "#8a5a33", 10); [p.ring(.33,.06,TEAL,12,5,wave=lambda a, y=y: y) for y in (2.4,2.65,5.2,5.45)]; [tomato(p, c, r) for c, r in (((.95,.9,.55),.42),((-.85,.82,.75),.34),((.15,.8,1.1),.30))]
@part("pizza","rotor")
def _(p): pizza(p, 2.75, 5, 8, .22, False)
@part("pizza","fence")
def _(p):
    [pin(p, x, 1.32, .10) for x in (-1.25,0)]
    for i, y in enumerate((.36,.74,1.12)): p.tube([V(x,y+.018*math.sin(x*5+i*2),.1+.012*math.cos(x*7+i)) for x in np.linspace(-1.27,1.27,11)], .075, ["#d9a256","#cf9448","#dcaa62"][i], 7); [p.box((x,y+.066,.12), (.035,.02,.09), "#f3dcae", rot("y",28), bevel=.003) for x in np.linspace(-1.1,1.1,7)]
@part("pizza","post")
def _(p):
    p.lathe([(0,2.2),(.10,2.18),(.13,2.08),(.08,1.98),(.18,1.9),(.24,1.7),(.17,1.45),(.13,1.1),(.20,.55),(.27,.25),(.27,0)], "#7a4a2c", 14); p.ring(.21,.035,"#d9ab6c",12,5,wave=lambda a: 1.88); p.bulb((0,2.36,0), .14, "#ffe2a0", 1.8)
@part("pizza","arch")
def _(p):
    for s in (-1,1):
        for i in range(3): y = 1.32*i; p.cyl((s*2.5,y,0), (s*2.5,y+1.28,0), .40, .40, ["#cfd3d6","#b9bec2"][i%2], 16); p.cyl((s*2.5,y+.16,0), (s*2.5,y+1.12,0), .415, .415, [SAUCE,TEAL,"#e8a83a"][(i+(s>0))%3], 16); [p.slab(ngon(.2,14), (s*2.5,y+.64,q*.41), .04, CREAM) for q in (-1,1)]
        p.cyl((s*2.5,3.94,0), (s*2.5,4.02,0), .42, .42, CREAM, 16)
    # A rolling pin across the cans carries the pizza, which the app adds with its toppings.
    p.cyl((-2.15,4.16,0), (2.15,4.16,0), .17, .17, "#d9ab6c", 14); [(p.cyl((s*2.15,4.16,0), (s*2.9,4.16,0), .085, .085, "#8a5a33", 10), p.dot((s*2.93,4.16,0), .12, "#8a5a33", 1), tomato(p, (s*2.5,4.52,0), .24)) for s in (-1,1)]
@part("pizza","base")
def _(p):
    p.plate(ngon(.95, 36), .10, SAUCE); p.tube(ngon3((0,0,0), .95, 36), .075, CRUST, 8, True)
    for a in (0,180):
        with p.at((0,0,0), rot("y",a)): p.slab(ngon(.87, 36), (0,0,.055), .03, "#f7d877"); [p.slab(ngon(q,8), (math.cos(b)*r,math.sin(b)*r,.069), .006, "#e9b04a") for b, r, q in ((.5,.3,.07),(2.0,.62,.09),(3.3,.42,.06),(4.4,.68,.08),(5.6,.55,.07))]
@part("pizza","stick")
def _(p): p.cyl((0,0,0), (0,1,0), .055, .05, "#a5703f", 8)
@part("pizza","top_pineapple")
def _(p): pineapple(p, (0,0,0), 1)
@part("pizza","top_ham")
def _(p): ham(p, (0,0,0), 1)
@part("pizza","top_pepperoni")
def _(p): p.slab(ngon(1,18), (0,0,.12), .26, "#a82c20"); [p.slab(ngon(.12,6), (x,y,.26), .03, "#d0604a") for x, y in ((.4,.3),(-.35,.45),(-.45,-.3),(.3,-.45),(0,0))]
@part("pizza","top_mushroom")
def _(p): p.slab([(1.0*math.cos(a),.25+.75*math.sin(a)) for a in np.linspace(0,math.pi,11)]+[(-.85,0),(-.28,0),(-.24,-.8),(.24,-.8),(.28,0),(.85,0)], (0,0,.12), .24, "#efe0c8"); p.slab([(.72*math.cos(a),.25+.42*math.sin(a)) for a in np.linspace(0,math.pi,9)], (0,0,.25), .03, "#b08a66")
@part("pizza","top_olive")
def _(p): p.tube(ngon3((0,0,.18), .56, 14), .27, "#2c2830", 7, True)
@part("pizza","top_onion")
def _(p): [p.tube(ngon3((x,y,.12), r, 16), .10, c, 5, True) for x, y, r, c in ((0,0,.95,"#9a3f86"),(.05,-.03,.58,"#d9a0cc"))]
@part("pizza","top_pepper")
def _(p): p.tube([V((.78+.16*math.cos(4*a))*math.cos(a),(.78+.16*math.cos(4*a))*math.sin(a),.15) for a in np.arange(28)*2*math.pi/28], .15, "#4a9a34", 6, True)
@part("pizza","top_bacon")
def _(p):
    for i in range(7): x = -1.05+.35*i; p.box((x,.10*(-1)**i,.16), (.37,.62,.16), ["#a8372c","#b8463a"][i%2], rot("y",16*(-1)**i), bevel=.03); p.box((x,.10*(-1)**i+.12,.25), (.36,.14,.05), "#f2c7b0", rot("y",16*(-1)**i), bevel=.01)
@part("pizza","top_tomato")
def _(p): p.slab(ngon(1,18), (0,0,.12), .24, "#d8392b"); [p.slab([(.22,-.16),(.72,-.10),(.72,.10),(.22,.16)], (0,0,.25), .03, "#f28a6a", rot("z",60*k)) for k in range(6)]
@part("pizza","top_basil")
def _(p): leaf3(p, (0,-.9,.16), np.eye(3), 2.1); p.box((0,0,.24), (.06,1.5,.04), "#7ab85a", bevel=.01)
@part("pizza","ride")
def _(p):
    p.box((0,1.25,-.45), (1.5,1.35,2.2), CREAM, bevel=.10); p.box((0,.95,1.0), (1.42,.8,1.0), TEAL, bevel=.12); p.box((0,1.55,.72), (1.34,.62,.5), TEAL, bevel=.10); p.box((0,1.58,.98), (1.14,.46,.05), "#26323a", rot("x",-14), bevel=.02); [p.box((s*.68,1.58,.72), (.03,.4,.34), "#26323a", bevel=.01) for s in (-1,1)]; p.box((0,.62,-.05), (1.46,.22,3.1), "#3a3a40", bevel=.03)
    [p.box((s*.755,1.0,-.45), (.03,.2,2.1), TEAL, bevel=.01) for s in (-1,1)]
    for s in (-1,1):
        with p.at((s*.77,1.5,-.45), rot("y",90*s), .30): slice_up(p, (0,-.75,0), 1.7, 1.6)
        for z in (-.95,1.0): p.cyl((s*.62,.42,z), (s*.90,.42,z), .42, .42, "#26262a", 16); p.cyl((s*.89,.42,z), (s*.92,.42,z), .22, .22, "#d8d4c8", 12)
        p.bulb((s*.45,.95,1.51), .11, "#fff0c0", 1.8); p.box((s*.55,.95,-1.57), (.16,.22,.04), "#d0402e", bevel=.01)
    slice_up(p, (0,1.92,-.45), 1.25, 1.15, .25)
@part("pizza","figure")
def _(p):
    [p.blob((0,y,0), r, "#efe0bf", "#fff6e0", 2, .02, (1,.9,1)) for y, r in ((.5,.58),(1.28,.42),(1.86,.30))]; p.slab([(-.34,.72),(-.4,.05),(.4,.05),(.34,.72)][::-1], (0,.42,.50), .06, TEAL, rot("x",-8)); p.box((0,1.2,.40), (.34,.32,.06), TEAL, rot("x",-14), bevel=.02)
    p.cyl((0,2.05,0), (0,2.28,0), .25, .26, "#ffffff", 14); [p.blob((math.cos(a)*.17,2.42,math.sin(a)*.17), .19, "#f2f0ea", "#ffffff", 1, .03) for a in np.arange(5)*1.257]; p.blob((0,2.5,0), .2, "#f2f0ea", "#ffffff", 1, .03)
    [p.dot((s*.11,1.92,.265), .04, "#2b2119") for s in (-1,1)]; p.dot((0,1.84,.31), .055, "#e8a07a", 1); [p.tube([V(0,1.77,.30),V(s*.10,1.75,.30),V(s*.19,1.80,.25)], lambda t: .035*(1-t)+.01, "#5d3f26", 5) for s in (-1,1)]
    [p.tube([V(s*.38,1.4,.05),V(s*.68,1.25,.2),V(s*.72,1.5,.42)], .075, "#d9ab6c", 6) for s in (-1,1)]; p.cyl((-.72,.2,.42), (-.72,2.3,.42), .035, .035, "#a5703f", 7); p.box((-.72,2.55,.42), (.62,.7,.04), "#c99a5c", bevel=.02)
    with p.at((-.72,2.55,.46), k=.24): pizza(p, 1.0, 3, 6)
    p.dot((.72,1.6,.46), .1, "#efe0bf", 1)
@part("pizza","tree1")
def _(p):
    p.lathe([(.28,3.0),(.30,2.0),(.38,.9),(.55,0)], "#f0e2c8", 14); p.lathe([(0,4.7),(.9,4.55),(1.7,4.0),(2.05,3.2),(1.95,2.85),(1.2,2.95),(.28,3.05)], lambda i, j: "#e2cfae" if j > 3 else "#b98d62", 18); [p.dot((math.sin(a)*r,y,math.cos(a)*r), q, "#d9bb94", 1) for a, r, y, q in ((.4,1.35,4.22,.24),(2.2,1.2,4.32,.2),(3.6,1.55,3.98,.26),(5.1,.9,4.5,.18))]
@part("pizza","tree2")
def _(p):
    p.tube([V(0,0,0),V(.12,1.5,.05),V(-.05,3.0,0),V(.05,4.4,0)], lambda t: .16-.09*t, "#6a9a4a", 7)
    for i in range(7): y = 1.0+.52*i; [leaf3(p, (0,y,0), rot("y",67*i+a)@rot("x",62-5*i), 2.3-.20*i, [BASIL,"#5fa044"][(i+q)%2]) for q, a in enumerate((0,180))]
    [leaf3(p, (.05,4.4,0), rot("y",90*k)@rot("x",28), .9, "#76b554") for k in range(4)]
@part("pizza","bush")
def _(p): p.blob((0,.42,0), .62, "#3f7a30", "#6aa84c", 2, .14, (1.15,.8,1.1)); [p.dot(c, r, "#e0482e", 1) for c, r in (((.32,.62,.42),.13),((-.36,.5,.45),.12),((.05,.85,.28),.12),((.55,.4,.1),.11),((-.2,.75,-.35),.12))]
@part("pizza","rock")
def _(p): tomato(p, (0,.42,0), .5)
@part("pizza","back")
def _(p):
    n = 26                                                                                      # a cheese volcano between two dough hills
    for x, z, w, h, kind in ((4,-20,40,34,1),(-48,-4,20,12,0),(50,-6,22,14,0)):
        R = [[V(x+math.cos(a)*w*k*(1+.05*math.sin(a*6)),h*(1-k)**1.5*(1.18 if kind else 1),z+math.sin(a)*w*.5*k) for k in (.13,.19,.28,.42,.6,.8,1)] for a in np.arange(n)*2*math.pi/n]
        p.grid(R, lambda i, j, kind=kind: (("#f2c14a" if j <= (i*7%5) else ["#c98a52","#bb7c47"][i%2]) if kind else ["#e6c58e","#dcb87e"][i%2]), loop_u=True, flip=True); top = [R[i][0] for i in range(n)]
        if kind:
            with p.lit(.9): p.hull(np.array(top+[V(x,top[0][1]+1.2,z)]), "#ffb03a")
            [p.blob((x+dx,top[0][1]+dy,z), q, "#e8dccb", "#fff8ec", 2, .10, (1.2,.8,1)) for dx, dy, q in ((1,5,3.2),(4.5,8.5,4.2),(9,11,3.4))]
        else: p.hull(np.array(top+[V(x,top[0][1]*1.05,z)]), "#e6c58e")

# ================================================================ zoo
BAM, BAM2, THATCH, THATCH2, STONE, STONE2, LEAF, INKZ, PAPERZ = "#c9a55c", "#b08d48", "#c8a45a", "#b48e47", "#b3a893", "#9c917d", "#4c8a3c", "#26241f", "#f7f1e2"
def eyes(p, x, y, z, r=.05): [p.dot((s*x,y,z), r, "#1f1a18", 1) for s in (-1,1)]
def ell(c, sq, a, h): return V(*c)+V(math.cos(h)*math.sin(a)*sq[0],math.sin(h)*sq[1],math.cos(h)*math.cos(a)*sq[2])
def paw(p, c, r, col, k=0.):
    with p.lit(k): p.slab(ngon(r,14,(1.1,.85)), c, .05, col); [p.slab(ngon(r*.36,10,(.85,1.1)), V(*c)+V(x*r,y*r,0), .05, col) for x, y in ((-1.1,.75),(-.42,1.25),(.42,1.25),(1.1,.75))]
# Animals look towards +Z and stand on y = 0. Sizes are in metres.
def elephant(p, col="#8f959c", dark="#7a8088"):
    p.blob((0,1.75,0), 1, dark, col, 2, .03, (.92,.88,1.30)); [p.cyl((s*.48,0,z), (s*.46,1.4,z), .27, .30, dark, 10) for s in (-1,1) for z in (-.75,.72)]; [p.slab(ngon(.07,6), (s*.48+x,.07,z+.265), .03, PAPERZ) for s in (-1,1) for z in (-.75,.72) for x in (-.13,0,.13)]
    p.blob((0,2.25,1.42), .66, dark, col, 2, .02, (.95,1,.95)); p.tube([V(0,2.05,1.95),V(0,1.55,2.22),V(0,.95,2.20),V(0,.62,2.38),V(0,.75,2.62)], lambda t: .22-.13*t, col, 9)
    for s in (-1,1):
        p.slab([(.62*math.cos(a)*(1.1 if math.sin(a) > 0 else .85),.80*math.sin(a)) for a in np.arange(14)*2*math.pi/14], (s*1.02,2.25,1.22), .08, col, rot("y",s*28)); p.slab([(.44*math.cos(a),.58*math.sin(a)) for a in np.arange(12)*2*math.pi/12], (s*1.03,2.2,1.28), .04, "#c9a3a0", rot("y",s*28))
        p.tube([V(s*.30,1.85,1.88),V(s*.36,1.55,2.12),V(s*.33,1.45,2.42)], lambda t: .075*(1-t)+.015, "#f6eed8", 6)
    eyes(p, .36, 2.42, 1.93, .06); p.tube([V(0,2.0,-1.22),V(0,1.5,-1.45),V(0,1.1,-1.42)], .04, dark, 5); p.dot((0,1.05,-1.42), .09, "#3f3d3c", 1)
def giraffe(p):
    G, D = "#efc873", "#a8652c"; r = np.random.default_rng(5); [p.cyl((s*.36,0,z), (s*.34,2.9,z*.92), .12, .17, G, 9) for s in (-1,1) for z in (-.72,.72)]; [p.cyl((s*.36,0,z), (s*.36,.2,z), .15, .14, "#4d3a28", 9) for s in (-1,1) for z in (-.72,.72)]
    p.blob((0,3.25,0), 1, G, "#f6d88e", 2, .02, (.58,.68,1.12)); N = [V(0,3.45,.75),V(0,4.6,1.15),V(0,5.9,1.38),V(0,7.05,1.45)]; p.tube(N, lambda t: .36-.17*t, G, 10); p.tube([q+V(0,.05,-.33+.05*i) for i, q in enumerate(N)], .07, "#7a451f", 5)
    p.blob((0,7.3,1.62), .30, G, "#f6d88e", 2, .02, (.82,.85,1.15)); p.blob((0,7.12,1.98), .21, "#e8c79a", "#f3dcb8", 1, .02, (.95,.8,1.25)); eyes(p, .20, 7.42, 1.82, .055); [p.dot((s*.08,7.17,2.22), .03, "#5d3a22") for s in (-1,1)]
    for s in (-1,1): p.cyl((s*.12,7.5,1.5), (s*.14,7.82,1.45), .04, .035, G, 6); p.dot((s*.14,7.85,1.45), .075, "#5d3a22", 1); p.slab([(0,0),(.32*s,.14),(.40*s,.02),(.2*s,-.08)][::s], (s*.2,7.42,1.45), .05, "#e0b565")
    for i in range(26): a, h = r.uniform(0,6.28), r.uniform(-.35,1.1); p.dot(ell((0,3.25,0), (.52,.61,1.03), a, h), r.uniform(.13,.19), D, 1)
    for i in range(20): t = r.uniform(0,1); q = N[min(2,int(t*3))]*(1-(t*3%1))+N[min(2,int(t*3))+1]*(t*3%1); a = r.uniform(0,6.28); w = .29-.15*t; p.dot(q+V(math.sin(a)*w,0,math.cos(a)*w), .13-.05*t, D, 1)
    [p.dot((s*(.36+.07*math.sin(z*9+y)),y,z*.95+.09), .085, D, 1) for s in (-1,1) for z in (-.72,.72) for y in (1.5,1.95,2.4)]; p.tube([V(0,3.4,-1.08),V(0,2.7,-1.25),V(0,2.3,-1.22)], .035, G, 5); p.dot((0,2.22,-1.22), .1, "#5d3a22", 1)
def zebra(p):
    S = lambda i: INKZ if i%2 else PAPERZ; n = 15; Z = np.linspace(-.95,.80,n+1); R = lambda z: .40*math.sqrt(max(.10,1-((z+.05)/1.02)**2))+.06
    for i in range(n): p.cyl((0,1.38+.04*math.cos(Z[i]*3),Z[i]), (0,1.38+.04*math.cos(Z[i+1]*3),Z[i+1]), R(Z[i]), R(Z[i+1]), S(i), 12)
    for s in (-1,1):
        for z in (-.62,.52):
            for i in range(8): p.cyl((s*.22,.15+.14*i,z), (s*.22,.15+.14*(i+1),z), .075+.007*i, .082+.007*i, S(i), 8)
            p.cyl((s*.22,0,z), (s*.22,.15,z), .095, .08, "#2b2824", 8)
    a, b = V(0,1.55,.62), V(0,2.28,1.12); [p.cyl(a+(b-a)*(i/9), a+(b-a)*((i+1)/9), .25-.010*i, .24-.010*i, S(i), 10) for i in range(9)]; [p.box(a+(b-a)*(i/9)+V(0,.12,-.21), (.07,.24,.16), S(i+1), rot("x",-34), bevel=.01) for i in range(10)]
    p.blob((0,2.36,1.26), .21, PAPERZ, "#ffffff", 2, .02, (.85,.9,1.15)); p.blob((0,2.22,1.52), .15, "#3a342f", "#4d453e", 1, .02, (.95,.85,1.15)); [p.box((0,2.50-.03*i,1.16+.10*i), (.34-.03*i,.05,.045), INKZ, bevel=.01) for i in range(3)]; eyes(p, .155, 2.42, 1.36, .04); [p.cone((s*.12,2.48,1.12), .06, .2, PAPERZ, 6) for s in (-1,1)]; p.tube([V(0,1.5,-.95),V(0,1.1,-1.12),V(0,.75,-1.1)], .035, PAPERZ, 5); p.dot((0,.68,-1.1), .08, INKZ, 1)
def lion(p):
    G = "#d9a14e"; p.blob((0,.52,-.15), 1, "#c98f3f", G, 2, .02, (.46,.44,.98)); [p.tube([V(s*.30,.35,.45),V(s*.32,.12,.75),V(s*.30,.10,1.25)], .12, G, 8) for s in (-1,1)]; [p.dot((s*.30,.11,1.30), .14, "#e3b468", 1) for s in (-1,1)]; [p.blob((s*.40,.35,-.75), .32, "#c98f3f", G, 1, .02, (.6,.95,1.1)) for s in (-1,1)]
    for q, rr, z, c in ((13,.52,.55,"#8a4a1f"),(11,.42,.70,"#a85c26")): [p.blob((math.cos(a)*rr,1.10+math.sin(a)*rr,z), .22, c, "#bb6d30", 1, .06) for a in np.arange(q)*2*math.pi/q]
    p.blob((0,1.12,.80), .36, G, "#e6b763", 2, .02, (.95,.95,.9)); p.blob((0,.99,1.08), .17, "#efd3a0", "#f8e6c4", 1, .02, (1.1,.75,.9)); p.dot((0,1.07,1.23), .06, "#5d2f22", 1); eyes(p, .15, 1.22, 1.08, .045); [p.dot((s*.27,1.42,.78), .10, G, 1) for s in (-1,1)]; p.tube([V(0,.55,-1.05),V(.35,.35,-1.35),V(.75,.45,-1.25)], .045, G, 6); p.dot((.80,.50,-1.22), .11, "#8a4a1f", 1)
def flamingo(p, col="#f58aa8", down=False):
    p.cyl((.06,0,0), (.05,1.05,0), .025, .03, "#e8738f", 6); p.tube([V(-.06,1.05,0),V(-.08,.72,.16),V(-.05,.66,-.16)] if not down else [V(-.06,1.05,0),V(-.07,0,.05)], .026, "#e8738f", 6); p.blob((0,1.22,-.05), .34, col, "#ffb3c6", 2, .03, (.72,.72,1.15)); p.cone((0,1.18,-.38), .16, .02, col, 6)
    P = [V(0,1.32,.24),V(0,1.55,.50),V(0,1.85,.42),V(0,2.10,.28),V(0,2.28,.42)] if not down else [V(0,1.30,.26),V(0,1.32,.58),V(0,.95,.74),V(0,.62,.66),V(0,.42,.74)]; p.tube(P, lambda t: .085-.035*t, col, 8); h = P[-1]; p.dot(h, .11, "#ffa3ba", 1); p.tube([h+V(0,0,.07),h+V(0,-.02,.20),h+V(0,-.12,.27)], lambda t: .055-.03*t, "#33302f", 6); eyes(p, .085, h[1]+.03, h[2]+.05, .02)
def penguin(p, k=1., scarf=None):
    p.blob((0,.52,0), .42, "#20242e", "#2f3542", 2, .01, (.82,1.2,.78)); p.blob((0,.48,.10), .35, "#f4f2ea", "#ffffff", 2, .01, (.78,1.15,.72)); p.blob((0,1.08,0), .27, "#20242e", "#2f3542", 2, .01); [p.dot((s*.09,1.07,.17), .11, "#ffffff", 1) for s in (-1,1)]; eyes(p, .10, 1.10, .265, .035)
    p.hull(np.array([V(-.07,1.0,.22),V(.07,1.0,.22),V(0,1.05,.22),V(0,.96,.42)]), "#f2a02e"); [p.blob((s*.13,.03,.14), .11, "#e8922a", "#f2a63a", 1, .02, (1,.4,1.4)) for s in (-1,1)]; [p.hull(np.array([V(s*.32,.82,.05),V(s*.32,.78,-.1),V(s*.52,.34,.02),V(s*.50,.33,-.06),V(s*.36,.5,.05)]), "#20242e") for s in (-1,1)]
    if scarf: p.ring(.23,.055,scarf,14,6,wave=lambda a: .87); p.box((.14,.70,.30), (.12,.32,.04), scarf, rot("z",10), bevel=.01)
def bamboo(p, x, z, h, lean=0.):
    n = max(3,int(h/.5)); [p.cyl((x+lean*(i/n)**2,h*i/n,z), (x+lean*((i+.95)/n)**2,h*(i+.95)/n,z), .06, .055, ["#7fae52","#8fbd60"][i%2], 7) for i in range(n)]
@part("zoo","hall")
def _(p):
    walls(p, [BAM,"#c09a50","#d3b069"], tri(3.3,5.9), 3.3, .4); floor(p, "#c9b48c"); gable(p, [THATCH,THATCH2], 3.3, 5.9, .75, 8, .30); [p.beam((s*.0,6.15,z), (s*4.7,3.1,z), .22, "#7a5a34", .16) for s in (-1,1) for z in (3.55,)]; p.cyl((0,6.12,-3.7), (0,6.12,3.7), .20, .20, "#8a6a3c", 8)
    frame_door(p, "#7a5a34", .24); [window(p, (s*3.2,1.75,3.1), .95, 1.2, "#ffe0a0", "#7a5a34", .8) for s in (-1,1)]; p.box((0,3.72,3.18), (4.9,.78,.12), "#6a4a2a", bevel=.03); p.box((0,3.72,3.24), (4.7,.60,.06), "#8a6338", bevel=.02); paw(p, (0,4.72,3.2), .30, "#6a4a2a")
    with p.lit(.95): p.box((0,1.45,-2.62), (5.6,2.1,.1), "#2f9fd0", bevel=.01, vary=0)                 # an aquarium along the back wall
    p.box((0,.22,-2.45), (6.0,.44,.8), STONE2); p.box((0,2.62,-2.45), (6.0,.22,.8), "#7a5a34"); [p.box((x,1.45,-2.45), (.16,2.2,.7), "#7a5a34") for x in (-2.9,2.9)]
    for x, y, c, k in ((-1.9,1.9,"#ff9a2e",1),(-.8,1.2,"#ffe04a",-1),(.4,1.95,"#ff6a8a",1),(1.3,1.15,"#ff9a2e",-1),(2.1,1.75,"#ffffff",1)):
        with p.at((x,y,-2.48)), p.lit(.5): p.blob((0,0,0), .22, c, c, 1, .02, (1.2,.75,.4)); p.slab([(0,0),(-.24*k,.18),(-.24*k,-.18)][::k], (-.2*k,0,0), .06, c); p.dot((.14*k,.05,.08), .03, "#1f1a18")
    [p.tube([V(x+.08*math.sin(t*5+x),.5+.75*t,-2.5) for t in np.linspace(0,1,6)], lambda t: .05*(1-t)+.012, "#3f9a5a", 5) for x in (-2.5,-1.3,.1,.9,2.5)]
@part("zoo","tower")
def _(p):
    p.cyl((0,0,0), (0,.35,0), 1.75, 1.65, STONE2, 14); p.cyl((0,.35,0), (0,.42,0), 1.6, 1.6, LEAF, 14)
    with p.at((0,.42,-.2), rot("y",24), 1.12): giraffe(p)
    [bamboo(p, x, z, h, l) for x, z, h, l in ((-1.3,-.9,2.4,-.3),(-1.15,-1.1,3.0,-.2),(1.3,-1.0,2.6,.3))]
@part("zoo","mark")
def _(p):
    p.box((0,.2,.55), (4.6,.4,3.6), STONE2, bevel=.06); [p.beam((s*1.9,.3,z0), (0,8.1,z1), .24, "#d9583a", .24) for s in (-1,1) for z0, z1 in ((-.75,.0),(1.85,1.10))]; p.cyl((0,8.1,-.1), (0,8.1,1.25), .20, .20, "#ffd24a", 12); [p.beam((-1.05,3.8,z), (1.05,3.8,z), .14, "#d9583a", .14) for z in (-.42,1.50)]
    p.box((-1.5,1.15,2.0), (1.0,1.5,.9), "#2f8f9a", bevel=.04); p.box((-1.5,1.4,2.46), (.7,.55,.04), "#ffe9a8", bevel=.01); [p.box((-1.95+.22*i,2.05,2.0), (.21,.12,1.25), ["#ffffff","#d9583a"][i%2], bevel=.01) for i in range(5)]
@part("zoo","rotor")
def _(p):
    [p.tube(ngon3((0,0,z), r, 32), .06, c, 6, True) for z in (-.34,.34) for r, c in ((2.55,"#ffffff"),(1.4,"#ffd24a"))]; cols = ["#ff6a4a","#ffc42e","#4fc06a","#3fb0e0","#b07ae0","#ff8ab8"]*2; p.cyl((0,0,-.42), (0,0,.42), .30, .30, "#ffd24a", 14)
    for k in range(12):
        a = 2*math.pi*k/12; d = V(math.cos(a),math.sin(a),0); [p.beam((0,0,z), d*2.55+V(0,0,z), .07, "#f0ece0", .07) for z in (-.34,.34)]; p.beam(d*2.55+V(0,0,-.34), d*2.55+V(0,0,.34), .06, "#f0ece0", .06); c = d*2.62; p.blob(c, .36, cols[k], cols[k], 2, .0, (1,1,1)); p.slab(ngon(.21,14), c+V(0,0,.32), .06, "#fff4d8"); p.slab(ngon(.09,10), c+V(0,0,.36), .04, "#4d3a28")
    paw(p, (0,-.08,.45), .13, "#8a4a1f")
@part("zoo","fence")
def _(p):
    p.box((0,.13,0), (2.52,.26,.26), STONE, bevel=.03); [p.box((x,.67,0), (.16,1.34,.16), "#2f5a40", bevel=.02) for x in (-1.25,0)]; [p.dot((x,1.40,0), .10, "#e8b93f", 1) for x in (-1.25,0)]; [p.box((0,y,0), (2.52,.07,.07), "#2f5a40", bevel=.01) for y in (.36,1.16)]; [p.cyl((x,.26,0), (x,1.16,0), .022, .022, "#3a6a4c", 6) for x in np.arange(-1.07,1.2,.178) if abs(x) > .06]
@part("zoo","post")
def _(p): p.box((0,.5,0), (.5,1.0,.5), STONE)                                                # stands inside the pillars of the gate
@part("zoo","arch")
def _(p):
    for s in (-1,1):
        p.box((s*2.5,.2,0), (1.05,.4,1.05), STONE2, bevel=.05); [p.box((s*2.5,.4+.5*i+.25,0), (.82-.04*(i%2),.48,.82-.04*(i%2)), [STONE,STONE2][i%2], bevel=.04) for i in range(6)]; p.box((s*2.5,3.5,0), (1.05,.2,1.05), STONE2, bevel=.04)
        with p.at((s*2.5,3.6,-.05), rot("y",0), .40): elephant(p, "#e0b04a", "#c08f34")
    n = 17; A = np.linspace(math.pi*.90,math.pi*.10,n+1)
    for i in range(n): a, b = [V(math.cos(q)*2.35,3.75+math.sin(q)*1.55,0) for q in (A[i],A[i+1])]; p.beam(a, a+(b-a)*1.06, .44, INKZ if i%2 else PAPERZ, .30)
    p.box((0,4.35,0), (3.0,.66,.20), "#6a4a2a", bevel=.04); [p.box((0,4.35,q*.10), (2.84,.50,.05), "#8a6338", bevel=.02) for q in (-1,1)]; [p.beam((s*1.2,4.6,0), (s*1.35,5.0,0), .05, "#4d3a28") for s in (-1,1)]
@part("zoo","ride")
def _(p):
    Z = lambda i: INKZ if i%2 else PAPERZ
    for i in range(11): z = -1.42+.265*i; p.box((0,.86,z), (1.42,.56,.268), Z(i), bevel=.01, vary=.01)
    p.box((0,1.18,1.0), (1.36,.10,1.0), "#c9a55c", bevel=.03); p.box((0,.62,0), (1.46,.18,3.0), "#4a4a3a", bevel=.03); p.box((0,1.42,.52), (1.24,.46,.05), "#a8d0dc", rot("x",-14), bevel=.01); [p.box((x,1.05,z), (.52,.18,.52), "#8a5a33", bevel=.04) for x in (-.33,.33) for z in (.05,-.75)]; [p.box((x,1.35,z-.24), (.52,.48,.12), "#8a5a33", bevel=.04) for x in (-.33,.33) for z in (.05,-.75)]
    [p.beam((s*.66,1.1,z), (s*.62,2.15,z), .06, "#4a4a3a", .06) for s in (-1,1) for z in (.45,-1.32)]; p.box((0,2.2,-.44), (1.5,.10,2.05), "#c9a55c", bevel=.03); [p.box((0,2.28,-.44+z), (1.3,.05,.06), "#8a6a3c") for z in (-.8,-.27,.27,.8)]
    for s in (-1,1):
        for z in (-.95,1.0): p.cyl((s*.62,.42,z), (s*.90,.42,z), .42, .42, "#26262a", 16); p.cyl((s*.89,.42,z), (s*.92,.42,z), .20, .20, "#c9a55c", 10)
        p.bulb((s*.48,.92,1.40), .11, "#fff0c0", 1.8)
    p.cyl((0,1.05,-1.44), (0,1.05,-1.64), .40, .40, "#26262a", 16); p.cyl((0,1.05,-1.62), (0,1.05,-1.67), .18, .18, "#c9a55c", 10)
@part("zoo","figure")
def _(p):
    p.blob((0,.10,0), 1, "#cfe4ee", "#ffffff", 2, .08, (1.55,.28,1.05))
    for c, r, k, s in (((-.62,.30,.15),14,.95,"#d9583a"),((.10,.32,.30),-4,1.18,None),((.82,.30,.05),-20,.82,"#2f8f9a"),((.42,.28,.75),8,.5,None)):
        with p.at(c, rot("y",r), k): penguin(p, 1, s)
@part("zoo","tree1")
def _(p):
    p.tube([V(0,0,0),V(.12,1.2,0),V(-.05,2.4,.05)], lambda t: .26-.08*t, "#7a5a3c", 8)
    for a in (.3,2.3,4.3): e = V(math.cos(a)*1.5,3.75,math.sin(a)*1.5); p.tube([V(-.05,2.3,.05),e*V(.55,.82,.55),e], lambda t: .13-.07*t, "#7a5a3c", 6)
    for x, y, z, r in ((0,4.05,0,1.75),(1.5,3.85,.5,1.15),(-1.35,3.8,.7,1.2),(-.3,3.9,-1.4,1.15)): p.blob((x,y,z), r, "#5a8a34", "#93b84e", 2, .08, (1.1,.32,1.1))
@part("zoo","tree2")
def _(p): palm(p, .7, 4.8, 8, True)
@part("zoo","bush")
def _(p):
    for k in range(9): a = k*.698; d = V(math.sin(a),0,math.cos(a)); q = V(d[2],0,-d[0]); G = [[d*(.95*t)+V(0,.95*t-.75*t*t,0)+q*w*(.20*math.sin(math.pi*min(1,.1+t*.9))) for w in (1,0,-1)] for t in np.linspace(0,1,5)]; p.sheet(np.array(G), .02, lambda i, j, k=k: ["#4c8a3c","#5fa04a"][k%2])
    [(p.cyl((x,0,z), (x,h,z), .02, .02, "#5fa04a", 5), p.dot((x,h,z), .11, c, 1)) for x, z, h, c in ((.18,.2,.8,"#ff6a4a"),(-.22,.1,.95,"#ffc42e"),(.0,-.2,.85,"#ff8ab8"))]
@part("zoo","rock")
def _(p):                                                                                      # a play ball, nothing alive: the jeep may push it
    n, m = 12, 7; P = [[V(math.cos(b)*math.sin(a)*.5,.5+math.sin(b)*.5,math.cos(b)*math.cos(a)*.5) for b in np.linspace(-1.55,1.55,m)] for a in np.arange(n)*2*math.pi/n]; p.grid(P, lambda i, j: ["#e8503a","#ffffff","#ffc42e","#ffffff","#3fa0d8","#ffffff"][(i//2)%6], loop_u=True)
@part("zoo","deco")
def _(p):
    at = lambda x, z: (x+9.4,0,z+7.3)                                                           # given in places of the farm
    x, _, z = at(-1.6,-14.6); p.cyl((x,-.1,z), (x,.05,z), 2.3, 2.3, "#58b4cc", 22); [p.blob((x+math.cos(a)*2.35,.05,z+math.sin(a)*2.35), .32, STONE2, STONE, 1, .15, (1.2,.7,1.2)) for a in np.arange(16)*2*math.pi/16]
    for dx, dz, r, dn, c in ((-1.3,.3,35,False,"#f58aa8"),(-.2,.9,-20,True,"#f79ab4"),(.6,-.4,70,False,"#f07a9c"),(1.3,.6,-50,False,"#f58aa8"),(-.6,-.9,150,True,"#f79ab4")):
        with p.at((x+dx,.02,z+dz), rot("y",r), 1.15): flamingo(p, c, dn)
    with p.at(at(2.9,-17.0), rot("y",18), 1.12): elephant(p)
    with p.at(at(5.0,-18.6), rot("y",-22), .62): elephant(p, "#9aa0a8", "#868c94")
    x, _, z = at(8.2,-13.4); [p.blob((x+a,b,z+c), r, STONE2, STONE, 2, .10, (1.2,.7,1.1)) for a, b, c, r in ((0,.25,0,1.15),(-1.0,.1,.3,.7),(1.0,.15,-.2,.8))]
    with p.at((x,.95,z), rot("y",10), 1.05): lion(p)
    for q, w, r, k in ((16.9,-15.0,-38,1.12),(18.9,-17.0,22,1.05),(20.8,-14.8,-70,.80)):
        with p.at(at(q,w), rot("y",r), k): zebra(p)
    with p.at(at(23.5,-24), rot("y",-35), 1.0): giraffe(p)
    [p.beam((s*4.0,2.9,3.4), (s*4.0,3.05,3.75), .06, "#4d3a28") for s in (-1,1)]; [(p.cyl((s*4.0,2.62,3.75), (s*4.0,2.9,3.75), .13, .10, "#e8b93f", 8), p.bulb((s*4.0,2.62,3.75), .11, "#ffe2a0", 1.8)) for s in (-1,1)]
@part("zoo","back")
def _(p):
    r = np.random.default_rng(7)
    for x, z, k in ((-8,-18,1.0),(48,-6,.62),(-52,-4,.55)):                                      # climbing rocks
        for i in range(5):
            w = (19-3.6*i)*k; h = 7.2*k; n = 11; ox, oz = r.uniform(-2,2)*k, r.uniform(-1.5,1.5)*k; R = [(math.cos(a)*r.uniform(.86,1.08),math.sin(a)*r.uniform(.86,1.08)) for a in np.arange(n)*2*math.pi/n]; p.hull(np.array([V(x+ox+a*w,h*i,z+oz+b*w*.6) for a, b in R]+[V(x+ox+a*w*.84,h*(i+1.05),z+oz+b*w*.5) for a, b in R]), ["#b89f7c","#a88f6d","#c2aa88"][i%3]); [p.blob((x+ox+R[q][0]*w*.90,h*(i+1.02),z+oz+R[q][1]*w*.54), 1.5*k*r.uniform(.8,1.3), "#4c8a3c", "#7fae4a", 1, .12, (1.3,.7,1)) for q in range(0,n,3)]
    with p.lit(.15): [p.box((-7+.0*i,33.5-7.2*i,-18+z), (3.6,7.6,.5), ["#a8dcee","#8accE4".lower()][i%2], rot("x",-8), bevel=.05) for i, z in enumerate((4.6,6.8,8.8,10.9,13.0))]; p.blob((-7,.3,-3.6), 3.4, "#e6f6fb", "#ffffff", 2, .1, (1.2,.35,.7))
    for x, z, k, a in ((22,2,2.4,-30),(29,-4,2.9,28),(-29,4,2.3,40)):
        with p.at((x,0,z), rot("y",a), k): giraffe(p)

# ================================================================ retro arcade
AR = ["#ff4d5e","#ffb52e","#ffe94a","#4be36b","#3fc4ff","#9b6bff","#ff7ad9"]
def vox(p, rows, c, s, cols, depth=1, k=0.):
    """Pixel picture made of cubes. rows: strings, '.' is empty."""
    h, w = len(rows), len(rows[0])
    with p.lit(k):
        for j, row in enumerate(rows):
            for i, ch in enumerate(row):
                if ch in cols: p.box((c[0]+(i-(w-1)/2)*s,c[1]+(h-1-j)*s,c[2]), (s*.97,s*.97,s*depth), cols[ch], bevel=s*.06, vary=.02)
def bricks(p, c, w, h, d, s, cols):
    nx, ny = round(w/s), round(h/s); [p.box((c[0]-w/2+(i+.5)*w/nx,c[1]+(j+.5)*h/ny,c[2]), (w/nx*.96,h/ny*.96,d), cols[(i+j)%len(cols)], bevel=.03, vary=.03) for i in range(nx) for j in range(ny)]
@part("arcade","hall")
def _(p):
    A, B2 = ["#3f6fe0","#345fd0"], ["#ff8a3a","#f0792a"]; bricks(p, (0,0,-3), 8, 4, .5, 1, A); [bricks(p, (s*3.2,0,3), 1.6, 3.2, .5, .8, A) for s in (-1,1)]; bricks(p, (0,3.2,3), 8, .8, .5, .8, B2)
    for s in (-1,1):
        for z in np.arange(-2.5,3,1): [p.box((s*4,y+.5,z), (.5,.96,.96), A[int(y+z+3)%2], bevel=.03) for y in range(4)]
    floor(p, "#2a2f55"); p.box((0,4.1,0), (8.6,.3,6.7), "#2a2f55"); [p.box((x,4.6,3), (.8,.8,.8), B2[i%2], bevel=.04) for i, x in enumerate((-3.8,-1.9,0,1.9,3.8))]; vox(p, [".XX.XX.","XXXXXXX","XXXXXXX",".XXXXX.","..XXX..","...X..."], (0,5.2,3), .28, {"X":"#ff4d5e"}, 1.2, 1.2); [p.cyl((s*3.2,1.5,3.27), (s*3.2,1.5,3.36), .34, .34, "#ffe94a", 8) for s in (-1,1)]
@part("arcade","tower")
def _(p): [p.box((0,i*1.0+.5,0), (2.6-(i%2)*.5,.98,2.6-(i%2)*.5), AR[i%7], bevel=.05) for i in range(8)]; vox(p, ["..X..",".XXX.","XXXXX",".XXX.","X...X"], (0,8.3,0), .5, {"X":"#ffe94a"}, 1, 1.4)
@part("arcade","mark")
def _(p):
    p.box((0,3.0,0), (2.8,6.0,1.9), "#7a3fe0", bevel=.06); p.box((0,6.4,.25), (2.9,1.0,2.4), "#5a2ac0", bevel=.06); 
    with p.lit(1.8): p.box((0,6.4,1.47), (2.5,.7,.06), "#ffe94a", vary=0)
    vox(p, ["X.X.XXX.X.X","XXX.X.X.XXX"], (0,6.2,1.55), .2, {"X":"#ff4d5e"}, .4, 1); p.box((0,4.55,.97), (2.4,2.1,.1), "#0d1030"); vox(p, [".XXX.","X.X.X","XXXXX",".X.X.","X...X"], (0,4.1,1.06), .27, {"X":"#4be36b"}, .3, 2); p.box((0,2.85,1.3), (2.6,.3,1.1), "#2a2f55", rot("x",12)); p.cyl((-.6,3.0,1.35), (-.6,3.5,1.4), .05, .05, "#d5dbe8", 6); p.dot((-.6,3.6,1.4), .18, "#ff4d5e", 1); [p.cyl((.25+i*.38,2.95,1.4), (.25+i*.38,3.08,1.42), .13, .13, c, 8) for i, c in enumerate(("#ffe94a","#4be36b","#3fc4ff"))]; p.box((0,1.3,.98), (.9,.7,.08), "#2a2f55"); p.box((0,1.4,1.04), (.08,.26,.04), "#ff4d5e")
    p.box((0,7.6,0), (.6,1.6,.6), "#2a2f55")
@part("arcade","rotor")
def _(p): vox(p, ["...XXX...",".XXXXXXX.",".XXOOOXX.","XXO...OXX","XXO...OXX","XXO...OXX",".XXOOOXX.",".XXXXXXX.","...XXX..."], (0,-1.0,0), .25, {"X":"#ffcf2e","O":"#f0a51e"}, 1.2, .6)
@part("arcade","fence")
def _(p): [p.box((x,.62,0), (.3,1.24,.3), "#3f6fe0", bevel=.03) for x in (-1.25,0)]; [p.box((-1.05+i*.3,1.05,0), (.29,.29,.24), ["#ffffff","#ff4d5e"][i%2], bevel=.02) for i in range(8)]; [p.box((-1.05+i*.3,.45,0), (.29,.29,.2), ["#ff4d5e","#ffffff"][i%2], bevel=.02) for i in range(8)]
@part("arcade","post")
def _(p): [p.box((0,.3+i*.6,0), (.44,.58,.44), AR[(i*2)%7], bevel=.03) for i in range(4)]; p.box((0,2.62,0), (.4,.4,.4), "#ffe94a", bevel=.03)
@part("arcade","arch")
def _(p):
    [p.box((s*2.5,.35+i*.7,0), (.66,.68,.66), ["#4be36b","#3bc95a"][i%2], bevel=.04) for s in (-1,1) for i in range(6)]; [p.box((-3.15+i*.7,4.55,0), (.68,.68,.68), AR[i%7], bevel=.04) for i in range(10)]
@part("arcade","ride")
def _(p):
    p.box((0,.7,0), (1.2,.5,2.4), "#4be36b", bevel=.04); [p.box((s*.8,.45,z), (.42,.8,.5), ["#2a2f55","#3a4070"][i%2], bevel=.03) for s in (-1,1) for i, z in enumerate(np.arange(-1.2,1.3,.52))]; p.box((0,1.2,-.1), (1.0,.55,1.1), "#3bc95a", bevel=.04); p.box((0,1.3,1.0), (.26,.26,1.4), "#2a9a48", bevel=.02); p.box((0,1.55,-.2), (.5,.2,.5), "#ffe94a", bevel=.03)
@part("arcade","figure")
def _(p): vox(p, ["..X....X..","...X..X...","..XXXXXX..",".XXOXXOXX.","XXXXXXXXXX","X.XXXXXX.X","X.X....X.X","...XX.XX.."], (0,.25,0), .24, {"X":"#c06bff","O":"#ffffff"}, 1.5, .25)
@part("arcade","tree1")
def _(p): p.box((0,.8,0), (.6,1.6,.6), "#a5683a", bevel=.03); [p.box(c, (s,s,s), h, bevel=.06) for c, s, h in (((0,2.6,0),2.2,"#3bc95a"),((0,3.9,0),1.5,"#4be36b"),((1.1,2.4,.6),1.0,"#4be36b"),((-1.1,2.2,-.4),1.0,"#2fb04c"),((.4,2.1,1.2),.8,"#2fb04c"))]
@part("arcade","tree2")
def _(p): p.box((0,.5,0), (.5,1.0,.5), "#a5683a", bevel=.03); [p.box((0,1.3+i*.75,0), (2.2-i*.45,.74,2.2-i*.45), ["#2fb04c","#3bc95a"][i%2], bevel=.05) for i in range(5)]
@part("arcade","cloud")
def _(p): [p.box(c, s, "#ffffff", bevel=.06, vary=.01) for c, s in (((0,0,0),(4.4,1.2,1.6)),((.4,.9,0),(2.4,1.0,1.4)),((-1.6,-.1,.2),(1.8,.9,1.4)),((2.2,-.2,0),(1.6,.8,1.2)))]
@part("arcade","bush")
def _(p): [p.box(c, (s,s,s), h, bevel=.04) for c, s, h in (((0,.4,0),.8,"#3bc95a"),((.55,.3,.1),.6,"#4be36b"),((-.55,.3,0),.6,"#2fb04c"))]
@part("arcade","rock")
def _(p): p.box((0,.3,0), (.8,.6,.7), "#9aa3b8", bevel=.05); p.box((.4,.2,.2), (.45,.4,.45), "#b5bdd0", bevel=.04)
@part("arcade","back")
def _(p):
    r = np.random.default_rng(8)
    for x, w, h in ((-52,8,6),(-30,10,9),(-6,12,12),(20,10,8),(44,11,10)):
        for j in range(h): n = w-j; [p.box((x+(i-(n-1)/2)*2,j*2+1,-j*.0), (2,2,4), "#ffffff" if j >= h-2 else ["#7f6fe0","#7263d0"][(i+j)%2], bevel=.05, vary=.03) for i in range(max(1,n)) if i in (0,n-1) or j == h-1 or True]

# ================================================================ holidays: small themed kits on top of the farm
def bulbs_fence(p, cols):
    rail_fence(p, B.WOOD2, B.WOOD); X = np.linspace(-1.25,1.25,21); Y = lambda x: 1.0-.16*(1-((x%1.25)/.625-1)**2); p.tube([V(x,Y(x),.17) for x in X], .012, "#2f3a2f", 4); [p.bulb((x,Y(x)-.05,.18), .05, cols[i%len(cols)], 2.0) for i, x in enumerate(X[1:-1:2])]
def lights_arch(p, cols, icon, frame="#8a6238", h=4.5):
    simple_arch(p, frame, h, .28); p.box((0,h,0), (5.6,.3,.34), frame, bevel=.04); n = 23; P = [V(-2.6+5.2*i/(n-1),h-.25-.35*abs(math.sin(i*math.pi*3/(n-1))),.2) for i in range(n)]; p.tube(P, .014, "#2f3a2f", 4); [p.bulb(q-V(0,.07,0), .075, cols[i%len(cols)], 2.0) for i, q in enumerate(P)]; [p.bulb((s*2.5,y,.2), .07, cols[int(y*2)%len(cols)], 2.0) for s in (-1,1) for y in np.arange(.5,h-.4,.5)]
    with p.at((0,h+.15,0)): icon(p)
def garland_barn(p, cols, icon=None):
    """Sits on the farm's barn: lights along the gable and the door, and an emblem."""
    for s in (-1,1): L = 13; [p.bulb((s*4.3*i/L,5.72-(5.6-3.3)*i/L*1.06,3.42), .085, cols[i%len(cols)], 2.0) for i in range(L+1)]
    [p.bulb((x,3.12,3.36), .065, cols[i%len(cols)], 2.0) for i, x in enumerate(np.linspace(-2.4,2.4,13))]
    if icon:
        with p.at((0,3.55,3.42), k=.95): icon(p)
def candle(p, c, h, r, col, flame=True):
    p.cyl(c, V(*c)+V(0,h,0), r, r*.94, col, 9)
    if flame:
        with p.lit(3): t = V(*c)+V(0,h,0); p.hull(np.array([t+V(0,r*3.6,0)]+[t+V(math.cos(a)*r*.8,r*1.1,math.sin(a)*r*.8) for a in np.arange(6)*1.047]+[t]), "#ffc24a")
def pumpkin(p, c, r, face=False):
    c = V(*c); [p.blob(c+V(math.cos(a)*r*.45,r*.75,math.sin(a)*r*.45), r*.62, "#d9641e", "#f79a3a", 1, .02, (1,1.18,1)) for a in np.arange(8)*math.pi/4]; p.cyl(c+V(0,r*1.35,0), c+V(r*.12,r*1.8,0), r*.13, r*.09, "#5f7f3a", 6)
    if face:
        for s in (-1,1):
            with p.lit(2.6): p.slab([(-.2,-.14),(.2,-.14),(0,.2)], c+V(s*r*.38,r*.98,r*1.0), .06, "#ffd84a", rot("y",s*20), r)
        with p.lit(2.6): p.slab([(-.55,.14),(-.42,-.12),(-.22,-.02),(-.1,-.24),(.1,-.24),(.22,-.02),(.42,-.12),(.55,.14),(.25,.0),(.12,.08),(-.12,.08),(-.25,.0)], c+V(0,r*.52,r*1.08), .06, "#ffd84a", k=r)
def egg(p, c, r, cols):
    P = [(math.sin(t)*r*(1-.14*math.cos(t)),-math.cos(t)*r*1.32) for t in np.linspace(math.pi,0,13)]
    with p.at(c): p.lathe([(max(1e-3,a),b) for a, b in P], lambda i, j: cols[(j+(i%2 if j%3 == 1 else 0))%len(cols)], 18)
def paper_lantern(p, c, r, col="#e0382e", trim="#f4c63f"):
    c = V(*c)
    with p.lit(1.0): p.blob(c, r, col, col, 2, .0, (1,.82,1))
    [p.cyl(c+V(0,s*r*.78-.03,0), c+V(0,s*r*.78+.03,0), r*.42, r*.42, trim, 10) for s in (-1,1)]; p.tube([c-V(0,r*.8,0),c-V(0,r*1.5,0)], r*.07, trim, 5)
def snowman(p): [p.dot((0,y,0), r, "#ffffff", 2) for y, r in ((.55,.6),(1.35,.43),(1.95,.3))]; p.cyl((0,2.2,0), (0,2.24,0), .4, .4, "#26242a", 12); p.cyl((0,2.24,0), (0,2.6,0), .26, .25, "#26242a", 12); p.cyl((0,1.95,.27), (0,1.92,.62), .06, .005, "#f08a2c", 6); [p.dot((s*.1,2.03,.27), .035, "#26242a") for s in (-1,1)]; [p.dot((0,y,z), .04, "#26242a") for y, z in ((1.5,.41),(1.3,.43))]; p.ring(.31,.075,"#c23b35",14,6,wave=lambda a: 1.7); p.sheet(np.array([[V(.16+w,1.68-.5*t,.33+.08*t) for w in (-.07,.07)] for t in (0,.5,1)]), .04, "#c23b35"); [p.tube([V(s*.38,1.45,0),V(s*.85,1.75,.05),V(s*1.0,1.95,.05)], .03, "#6b4a2e", 5) for s in (-1,1)]
def gift(p, c, s, col, rib): c = V(*c); p.box(c+V(0,s/2,0), (s,s,s), col, bevel=.02); p.box(c+V(0,s/2,0), (s*1.02,s*1.02,s*.18), rib, bevel=.01); p.box(c+V(0,s/2,0), (s*.18,s*1.02,s*1.02), rib, bevel=.01); [p.dot(c+V(q*s*.14,s*1.08,0), s*.14, rib, 0) for q in (-1,1)]
def firework(p, c, r, col, n=26):
    for i in range(n): z = 1-2*(i+.5)/n; a = i*2.4; d = V(math.sqrt(1-z*z)*math.cos(a), z, math.sqrt(1-z*z)*math.sin(a)); 
    for i in range(n):
        z = 1-2*(i+.5)/n; a = i*2.4; d = V(math.sqrt(1-z*z)*math.cos(a), z, math.sqrt(1-z*z)*math.sin(a))
        with p.lit(2.2): p.cyl(V(*c)+d*r*.45, V(*c)+d*r, r*.012, r*.022, col, 4); p.dot(V(*c)+d*r*1.04, r*.045, "#ffffff", 0)

I_star = lambda col, k=1.: (lambda p: [None for _ in [0] if [p.__setattr__("glow",1.6), p.slab(star(.62*k), (0,.62*k,0), .16, col), p.__setattr__("glow",0.)]])
def I_heart(p):
    with p.lit(.5): p.slab(heart(.62), (0,.62,0), .2, "#ff4d78")
def I_clover(p):
    p.tube([V(0,0,0),V(.04,.3,0),V(0,.6,0)], .05, "#2f7a3a", 5); [p.slab(heart(.30), (.30*math.cos(a),.72+.30*math.sin(a),0), .12, "#3fae4f", rot("z",math.degrees(a)-90)) for a in (math.pi/2,math.pi*7/6,-math.pi/6)]
def I_egg(p): egg(p, (0,.62,0), .45, ["#ff9ec4","#ffe58a","#9fe0ff","#c8f0a8"])
def I_crescent(p):
    with p.lit(1.4): p.slab([(.5*math.cos(t),.5*math.sin(t)) for t in np.linspace(.75,5.53,18)]+[(.17+.40*math.cos(t),.40*math.sin(t)) for t in np.linspace(5.3,.98,16)], (-.05,.62,0), .12, "#ffd75a") if False else None
    P = lambda t: V(.5*math.cos(t),.62+.5*math.sin(t),0)
    with p.lit(1.4): p.tube([P(t) for t in np.linspace(.8,5.48,22)], lambda t: .03+.12*math.sin(t*math.pi), "#ffd75a", 7); p.slab(star(.17), (.28,.62,0), .08, "#ffd75a")
def I_pumpkin(p): pumpkin(p, (0,0,0), .52, True)
def I_leaf(p): p.slab([(0,1.0),(.14,.72),(.34,.84),(.30,.56),(.62,.58),(.46,.36),(.56,.20),(.14,.18),(.05,-.05),(-.05,-.05),(-.14,.18),(-.56,.20),(-.46,.36),(-.62,.58),(-.30,.56),(-.34,.84),(-.14,.72)], (0,.1,0), .1, "#d9622a")
def I_david(p):
    with p.lit(1.2): [p.tube([V(.55*math.cos(a+o),.62+.55*math.sin(a+o),z) for a in np.arange(3)*2.094], .055, "#7fb4ff", 6, True) for o, z in ((math.pi/2,0),(-math.pi/2,.03))]
def I_diya(p): p.lathe([(.55,.42),(.48,.18),(.2,.02),(0,.0)], "#c9622f", 14) ; p.lathe([(0,.3),(.5,.38)], "#7a3a1c", 14); candle(p, (.0,.3,0), .06, .11, "#f4c63f")
def I_sugar(p): sugar_skull(p, (0,.55,0), 1.5)
def sugar_skull(p, c, k):
    with p.at(c, np.eye(3), k):
        p.dot((0,.06,0), .3, "#fffaf0", 2); p.box((0,-.22,.07), (.3,.2,.26), "#fffaf0", bevel=.06); [p.slab(ngon(.095,9), (s*.115,.03,.265), .03, "#2a2430") for s in (-1,1)]; [p.dot((s*.115+math.cos(a)*.105,.03+math.sin(a)*.105,.262), .026, ["#ff5fa2","#3fc4d8"][s > 0], 0) for s in (-1,1) for a in np.arange(8)*.785]; p.slab(heart(.045), (0,-.09,.30), .02, "#2a2430", rot("z",180)); p.slab(star(.07,.5,5), (0,.2,.27), .03, "#ffb52e"); [p.box((x,-.2,.2), (.025,.09,.02), "#2a2430", bevel=.002) for x in np.linspace(-.09,.09,4)]; [p.dot((x,.32-.5*abs(x)**1.5,.05), .075, h, 0) for x, h in ((-.24,"#ff8a2a"),(-.12,"#ff5fa2"),(0,"#ffb52e"),(.12,"#c65ad0"),(.24,"#ff8a2a"))]
def I_corn(p): 
    for s, h in ((-.24,"#d93a2f"),(0,"#e8b02f"),(.24,"#2f8a45")): 
        with p.at((s,.1,0), rot("z",-s*60)): p.cyl((0,.1,0), (0,.75,0), .11, .06, h, 8); [p.slab([(-.08,0),(.08,0),(.02,.5)], (q*.09,.0,.02), .03, "#8fb45a", rot("z",-q*18)) for q in (-1,1)]
def I_mask(p):
    with p.at((0,.6,0)): p.plate([(-.62,.12),(-.45,.30),(-.15,.20),(0,.10),(.15,.20),(.45,.30),(.62,.12),(.42,-.22),(.14,-.14),(0,-.05),(-.14,-.14),(-.42,-.22)], .12, "#8a3fc0"); [p.slab([(-.15,0),(0,.09),(.15,0),(0,-.09)], (s*.29,.05,.07), .02, "#1f1b22") for s in (-1,1)]; [p.slab([(-.05,0),(.05,0),(.09,.42),(0,.55),(-.09,.42)], (x,.22,-.02), .05, h, rot("z",-x*60)) for x, h in ((-.4,"#f4c63f"),(-.2,"#2fa35a"),(0,"#f4c63f"),(.2,"#2fa35a"),(.4,"#f4c63f"))]
def I_gelt(p):
    with p.lit(1.2): p.slab(ngon(.42,18), (0,.55,0), .12, "#f4c63f")

HOL = {
 "new_year": (["#ffe08a","#ffffff","#7fd8ff"], I_star("#ffe08a")), "lunar_new_year": (["#ff5a3a","#ffd24a"], lambda p: paper_lantern(p, (0,.75,0), .5)), "valentines": (["#ff5f8a","#ffc2d6","#ffffff"], I_heart), "mardi_gras": (["#a04fe0","#37c46a","#ffd24a"], I_mask),
 "st_patricks": (["#4be36b","#ffffff","#ffb52e"], I_clover), "easter": (["#ff9ec4","#ffe58a","#9fe0ff","#c8f0a8"], I_egg), "eid": (["#ffd75a","#7fe0c8"], I_crescent), "fourth_of_july": (["#ff4d4d","#ffffff","#4d8aff"], I_star("#ffffff")), "halloween": (["#ff8a2a","#a04fe0","#7dff5a"], I_pumpkin), "day_of_the_dead": (["#ff8a2a","#ff5fa2","#3fc4d8","#ffd24a"], I_sugar),
 "diwali": (["#ffb52e","#ff6a3a","#ff5fa2"], I_diya), "thanksgiving": (["#ffb04a","#ff7a2a","#ffe0a0"], I_leaf), "hanukkah": (["#7fb4ff","#ffffff"], I_david), "christmas": (["#ff4d4d","#4be36b","#ffd24a","#4d9aff"], I_star("#ffe08a")), "kwanzaa": (["#ff4d4d","#4be36b","#ffd24a"], I_corn) }
for _n, (_c, _i) in HOL.items():
    PARTS += [(_n, "fence", lambda p, c=_c: bulbs_fence(p, c)), (_n, "arch", lambda p, c=_c, i=_i: lights_arch(p, c, i)), (_n, "deco", lambda p, c=_c, i=_i: garland_barn(p, c, i))]

@part("new_year","mark")
def _(p):
    p.box((0,2.6,0), (2.0,5.2,2.0), "#38406b", bevel=.05); p.box((0,5.9,0), (2.7,2.6,2.5), "#465088", bevel=.08); p.cone((0,7.2,0), 1.7, 2.2, "#2b3156", 4)
    with p.lit(1.6): p.slab(ngon(1.05,24), (0,5.95,1.3), .06, "#fff3c4")
    p.tube(ngon3((0,5.95,1.33), 1.08, 24), .07, "#ffd24a", 6, True); [p.box((math.sin(a)*.88,5.95+math.cos(a)*.88,1.36), (.06,.18,.04), "#2b3156", rot("z",-math.degrees(a)), bevel=.005) for a in np.arange(12)*math.pi/6]; p.beam((0,5.95,1.4), (0,6.72,1.4), .08, "#2b3156", .03); p.beam((0,5.95,1.42), (-.18,6.45,1.42), .10, "#2b3156", .03); p.cyl((0,9.2,0), (0,11.4,0), .05, .04, "#c9d2e8", 6)
    with p.lit(2): p.blob((0,10.6,0), .55, "#ff9ae0", "#7fd8ff", 1, .02)
@part("new_year","figure")
def _(p):
    p.lathe([(0,2.0),(.13,2.0),(.13,1.55),(.36,1.2),(.38,0),(0,0)], "#2f6b45", 14); p.lathe([(0,2.2),(.15,2.18),(.16,1.75),(.14,1.6)], "#f4c63f", 12); p.slab([(-.26,-.24),(.26,-.24),(.26,.24),(-.26,.24)], (0,.72,.37), .04, "#fff3dc"); p.slab(star(.16), (0,.72,.41), .03, "#f4c63f")
    for s in (-1,1):
        with p.at((s*.85,0,.1)): p.lathe([(.2,.85),(.22,.55),(.03,.36),(.03,.05),(.2,.0)], "#dff2ff", 10); p.cyl((0,.5,0), (0,.78,0), .18, .19, "#ffe59a", 10)
@part("new_year","back")
def _(p): [firework(p, c, r, h) for c, r, h in (((-34,34,0),8,"#ffd24a"),((-10,42,-8),10,"#ff7ad9"),((16,36,0),7,"#7fd8ff"),((38,42,-6),9,"#b48aff"),((56,30,0),6,"#7dff9a"))]
@part("lunar_new_year","mark")
def _(p):
    for i in range(3): w = 2.6-.5*i; y = i*2.4; p.box((0,y+.95,0), (w,1.9,w), "#c5372c"); [p.box((sx*w/2,y+.95,sz*w/2), (.2,1.9,.2), "#f4c63f") for sx in (-1,1) for sz in (-1,1)]; pagoda_roof(p, w+1.8, w+1.8, y+1.9, .85, "#2f7a5a", "#f4c63f", .5); [paper_lantern(p, (s*(w/2+.75),y+1.45,w/2+.75), .26) for s in (-1,1)]
    p.cone((0,7.7,0), .2, 1.3, "#f4c63f", 8)
@part("lunar_new_year","figure")
def _(p):
    for i in range(3): z = -.2-.75*i; p.blob((0,.95,z), .52-.06*i, "#e0382e", "#ff6a4a", 1, .04); [p.dot((s*.3,.35,z), .16, "#f4c63f") for s in (-1,1)]; p.ring(.5,.06,"#fff3dc",12,5,wave=lambda a: 0) if False else None
    p.box((0,1.45,.45), (1.05,.8,.85), "#e0382e", bevel=.2); p.box((0,1.05,.65), (.85,.22,.8), "#f4c63f", bevel=.08); [p.dot((s*.28,1.7,.85), .19, "#ffffff", 1) for s in (-1,1)]; [p.dot((s*.28,1.7,1.01), .09, "#1f1b22") for s in (-1,1)]; [p.dot((x,1.9,.6), .13, "#fff3dc", 0) for x in (-.45,-.22,0,.22,.45)]; p.cone((0,1.95,.45), .12, .45, "#f4c63f", 6); [p.dot((x,1.18,1.06), .07, "#ffffff", 0) for x in (-.3,-.1,.1,.3)]; p.dot((0,1.42,.95), .12, "#2f9a5a")
@part("valentines","mark")
def _(p):
    p.cyl((0,0,0), (0,.5,0), 1.6, 1.4, "#f7c9d6", 16); p.box((0,1.3,0), (.5,1.8,.5), "#ffffff")
    with p.lit(.35): p.slab(heart(3.0), (0,5.2,0), .9, "#ff3f6e"); p.slab(heart(2.2), (0,5.25,.48), .12, "#ff7a9c")
    p.beam((-3.4,3.9,.3), (3.2,6.6,-.3), .16, "#f4c63f"); p.hull(np.array([V(3.2,6.6,-.3)+rot("z",22)@V(*q) for q in ((0,.4,0),(0,-.4,0),(.9,0,0),(.2,0,.15),(.2,0,-.15))]), "#f4c63f"); [p.box(V(-3.3+i*.25,3.94+i*.1,.3), (.1,.7,.08), "#ffffff", rot("z",50)) for i in range(3)]
@part("valentines","figure")
def _(p):
    b = "#b5764a"; p.blob((0,.75,0), .55, "#9a5f38", "#c98a5a", 2, .02, (1,1.1,.9)); p.dot((0,1.6,.05), .42, b, 2); [p.dot((s*.32,1.95,0), .16, b, 1) for s in (-1,1)]; p.dot((0,1.5,.40), .18, "#ecc9a0", 1); p.dot((0,1.57,.57), .055, "#2a211b"); [p.dot((s*.15,1.72,.42), .05, "#2a211b") for s in (-1,1)]; [p.dot((s*.35,.2,.35), .22, b, 1) for s in (-1,1)]; p.slab(heart(.42), (0,.85,.62), .16, "#ff3f6e"); [p.dot((s*.42,.9,.5), .17, b, 1) for s in (-1,1)]
@part("valentines","tree1")
def _(p): blossom(p, "#f0628a", "#ffd0dc")
@part("mardi_gras","mark")
def _(p):
    p.box((0,2.2,0), (1.6,4.4,1.2), "#5a2a90"); [p.box((0,y,.02), (1.66,.2,1.24), "#f4c63f") for y in (.3,2.2,4.2)]
    with p.at((0,6.0,.2), k=3.4): I_mask(p) if False else None
    with p.at((0,3.9,.3), k=4.2): I_mask(p)
    [p.tube([V(s*1.0,4.4,.7),V(s*.9,2.6,.9),V(0,1.6,1.0)], .06, c, 5) for s in (-1,1) for c in ("#37c46a",)]; [p.bulb((s*(1.0-.1*t*3),4.4-2.6*t,.85), .12, ["#a04fe0","#ffd24a","#37c46a"][i%3], 1.0) for s in (-1,1) for i, t in enumerate(np.linspace(0,1,8))]
@part("mardi_gras","figure")
def _(p):
    p.beam((0,0,0), (0,1.4,0), .1, "#5a2a90"); p.box((0,1.2,0), (.6,.9,.35), "#a04fe0", bevel=.1); p.box((.16,1.2,.01), (.3,.9,.36), "#37c46a", bevel=.06); p.dot((0,1.92,0), .27, "#fff3dc", 1); [p.dot((s*.1,1.98,.23), .04, "#1f1b22") for s in (-1,1)]; p.tube([V(-.1,1.83,.24),V(0,1.79,.27),V(.1,1.83,.24)], .02, "#c23b35", 4); [(p.tube([V(s*.05,2.1,0),V(s*.4,2.45,0),V(s*.7,2.2,0)], lambda t: .2*(1-t)+.04, c, 8), p.dot((s*.72,2.14,0), .09, "#f4c63f")) for s, c in ((-1,"#a04fe0"),(1,"#37c46a"))]; p.tube([V(0,2.1,0),V(0,2.65,-.05),V(.05,2.8,.2)], lambda t: .2*(1-t)+.04, "#ffd24a", 8); [p.beam((s*.3,1.5,0), (s*.85,1.75,.1), .13, "#ffd24a") for s in (-1,1)]
@part("st_patricks","mark")
def _(p):
    p.lathe([(1.35,2.5),(1.55,2.45),(1.55,2.2),(1.75,1.5),(1.5,.6),(.8,.1),(0,.1)], "#2a2d30", 20); p.cyl((0,2.3,0), (0,2.4,0), 1.35, 1.35, "#e0a92f", 18); [p.cyl(V(math.cos(a)*r,2.4+h,math.sin(a)*r), V(math.cos(a)*r+.03,2.48+h,math.sin(a)*r), .26, .26, "#ffd24a", 10) for i in range(46) for a, r, h in [(i*2.4,1.15*math.sqrt((i%23)/23),.62*(1-(i%23)/23)+.04*(i//23))]]
    for i, c in enumerate(("#e8453c","#f59a2e","#ffe14a","#45c25a","#3f8fe0","#7a4fd0")):
        r = 6.6-i*.3
        with p.lit(.5): p.tube([V(-r-0+6.0-6.0+math.cos(t)*0,0,0)+V(5.4-5.4+(-5.4-1.0)+5.4+r-r,0,0)+V(-5.6+math.cos(t)*r+5.6-5.6+.0,2.2+math.sin(t)*r,-.4) for t in np.linspace(0,math.pi,24)], .16, c, 6)
@part("st_patricks","figure")
def _(p): p.lathe([(0,2.0),(.42,2.0),(.38,1.35),(.75,1.3),(.76,1.2),(.36,1.2)], "#2f9a45", 18); p.lathe([(.41,1.55),(.42,1.35),(.38,1.35)], "#26242a", 18); p.box((0,1.45,.40), (.24,.22,.06), "#ffd24a"); p.box((0,.6,0), (1.0,1.2,1.0), "#8a6238"); 
@part("easter","mark")
def _(p): p.lathe([(1.7,.0),(1.9,.75),(1.7,.8),(1.3,.5),(0,.5)][::-1], "#c9954f", 20); egg(p, (0,4.6,0), 2.6, ["#ff9ec4","#ffffff","#9fe0ff","#ffe58a","#ffffff","#c8f0a8"]); [p.blob((math.cos(a)*1.55,.9,math.sin(a)*1.55), .42, "#6fb04a", "#a8dc78", 1, .12) for a in np.arange(9)*.7]
@part("easter","figure")
def _(p):
    f = "#f4efe6"; p.blob((0,.7,0), .52, "#dcd4c6", "#ffffff", 2, .02, (1,1.15,.95)); p.dot((0,1.5,.05), .38, f, 2); [p.hull(np.array([V(s*.15,1.8,0)+rot("z",-s*12)@V(math.cos(a)*.13*math.sin(t),.9*(1-math.cos(t))/2,math.sin(a)*.07*math.sin(t)) for t in np.linspace(.3,2.9,6) for a in np.arange(6)*1.047]), f) for s in (-1,1)]; [p.slab([(-.05,0),(.05,0),(.05,.45),(0,.55),(-.05,.45)], (s*.21,2.0,.075), .02, "#ffb3c5", rot("z",-s*12)) for s in (-1,1)]; [p.dot((s*.14,1.58,.38), .05, "#2a211b") for s in (-1,1)]; p.dot((0,1.45,.43), .05, "#ff8fae"); [p.dot((s*.3,.18,.35), .2, f, 1) for s in (-1,1)]; egg(p, (0,.75,.62), .24, ["#ff9ec4","#ffe58a","#9fe0ff"])
@part("eid","mark")
def _(p):
    c, g = "#f4ecd8", "#2f9a8a"; p.box((0,1.6,0), (3.2,3.2,2.6), c); p.slab([(-.55,-1.1),(.55,-1.1),(.55,.3),(.35,.75),(0,1.1),(-.35,.75),(-.55,.3)], (0,1.4,1.33), .06, "#ffd98a"); p.lathe([(0,5.9),(.35,5.5),(1.1,4.9),(1.35,4.2),(1.2,3.5),(1.15,3.2)], g, 18); p.cyl((0,5.8,0), (0,6.4,0), .05, .04, "#f4c63f", 6)
    with p.at((0,6.2,0), k=.8): I_crescent(p)
    for s in (-1,1): p.cyl((s*1.95,0,.4), (s*1.95,6.4,.4), .3, .24, c, 10); p.cyl((s*1.95,5.2,.4), (s*1.95,5.4,.4), .42, .42, g, 10); p.cone((s*1.95,6.4,.4), .32, 1.0, g, 10); p.bulb((s*1.95,5.8,.68), .12, "#ffd98a", 2)
def fanous(p, c, k):
    with p.at(c, np.eye(3), k):
        with p.lit(1.6): p.lathe([(.18,1.15),(.34,.8),(.34,.45),(.2,.25)], lambda i, j: ["#ffb52e","#37b8a0","#ff6a5a"][i%3], 6)
        p.lathe([(0,1.65),(.08,1.5),(.3,1.25),(.32,1.15),(.18,1.12)], "#d9a63a", 6); p.lathe([(.2,.27),(.32,.18),(.34,0),(0,0)], "#d9a63a", 6); p.tube(ngon3((0,1.75,0), .11, 10), .03, "#d9a63a", 5, True)
@part("eid","figure")
def _(p): fanous(p, (0,0,0), 1.35); fanous(p, (.8,0,.2), .7); fanous(p, (-.75,0,.25), .55)
@part("fourth_of_july","mark")
def _(p):
    p.box((0,.4,0), (2.6,.8,2.6), "#8a6238"); [p.beam((s*1.15,.8,0), (s*1.15,5.6,0), .3, "#7a5330") for s in (-1,1)]; p.beam((-1.6,5.6,0), (1.6,5.6,0), .45, "#6b4527"); p.lathe([(0,5.2),(.55,5.0),(.8,4.4),(.9,3.4),(1.3,2.5),(1.25,2.4),(.9,2.5)], "#a8763a", 20); p.dot((0,2.4,0), .24, "#5d4a2a", 1); p.tube([V(.3,3.9,.84),V(.45,3.3,.86),V(.35,2.9,1.0),V(.5,2.6,1.1)], .025, "#4a3518", 4)
    for s in (-1,1): p.cyl((s*1.15,5.7,0), (s*1.15,8.2,0), .06, .05, "#d9d9d9", 6); [p.sheet(np.array([[V(s*1.15+s*t*2.0,8.1-w*.18-.18*j+.08*math.sin(t*5),.08*math.sin(t*6)) for w in (1,0)][::s] for t in np.linspace(0,1,6)]), .02, ["#d0352f","#ffffff"][j%2]) for j in range(7)]; p.sheet(np.array([[V(s*1.15+s*t*.85,8.12-w*.72+.05*math.sin(t*2),.03+.03*math.sin(t*3)) for w in (1,0)][::s] for t in (0,.5,1)]), .04, "#2f4f9a")
@part("fourth_of_july","figure")
def _(p):
    p.lathe([(.55,1.0),(.52,.8),(.3,.62),(0,.6)], "#2b2b2e", 16); p.cyl((0,.98,0), (0,1.02,0), .52, .52, "#5a5a60", 16); [p.beam((math.cos(a)*.3,.65,math.sin(a)*.3), (math.cos(a)*.5,0,math.sin(a)*.5), .06, "#9a9aa2") for a in (0.3,2.4,4.5)]; [p.cyl((x-.16,1.07,z), (x+.16,1.07,z), .05, .05, "#a5482a", 6) for x, z in ((-.2,-.15),(.2,0),(-.15,.18))]
    for i, (x, h) in enumerate(((.95,1.5),(1.2,1.1),(-.95,1.35))): p.cyl((x,.3,0), (x,h,0), .13, .13, ["#d0352f","#2f5fc0","#ffffff"][i], 8); p.cone((x,h,0), .19, .32, ["#ffffff","#d0352f","#2f5fc0"][i], 8); p.cyl((x+.1,0,0), (x+.1,h,0), .02, .02, "#c9a15a", 4)
@part("fourth_of_july","back")
def _(p): [firework(p, c, r, h) for c, r, h in (((-36,36,0),9,"#ff4d4d"),((-12,43,-8),10,"#ffffff"),((14,37,0),8,"#4d8aff"),((38,43,-6),9,"#ff4d4d"),((56,31,0),6,"#ffffff"))]
@part("halloween","mark")
def _(p): p.hull(np.array([V(x,y,z) for x in (-1.9,1.9) for y in (0,.7) for z in (-1.3,1.3)]), "#c9a14a"); pumpkin(p, (0,.55,0), 2.5, True); p.lathe([(0,8.8),(.25,7.9),(.85,5.9),(2.1,5.55),(2.1,5.45),(.8,5.5)], "#2b2436", 16); p.lathe([(.93,6.05),(.98,5.8),(.88,5.75)], "#8a3fc0", 16)
@part("halloween","figure")
def _(p):
    G = [[V(math.sin(a)*r*(1+.12*math.sin(a*6)*(y < .4)), y+.12*math.sin(a*6)*(y < .3), math.cos(a)*r) for r, y in ((.02,2.0),(.25,1.93),(.36,1.65),(.40,1.2),(.52,.6),(.62,.2))] for a in np.arange(18)*2*math.pi/18]
    with p.lit(.25): p.grid(G, "#f4f1fa", loop_u=True, flip=True)
    [p.dot((s*.13,1.62,.31), .075, "#1f1b26", 1) for s in (-1,1)]; p.dot((0,1.4,.36), .09, "#1f1b26", 1); [p.blob((s*.48,1.15,.25), .13, "#e6e2f0", "#ffffff", 1, .02) for s in (-1,1)]; pumpkin(p, (.85,0,.2), .3, True); pumpkin(p, (-.8,0,.3), .22)
@part("halloween","tree1")
def _(p):
    tips = []; branch(p, (0,0,0), (.05,1,0), 1.5, .28, "#4a3a36", 3, 46, .74, tips); [p.blob(t, U(.4,.62), "#c9561e", "#ffab3a", 1, .15) for t in tips[::2]]
def cempasuchil(p, c, r, col="#ff9a1e"): [p.dot(V(*c)+V(math.cos(a)*r*k,r*.5*(1-k),math.sin(a)*r*k), r*.42, col if k else "#ffc23a", 0) for k in (0,.75) for a in (np.arange(6)*1.047 if k else (0,))]
@part("day_of_the_dead","mark")
def _(p):
    for i, (w, c) in enumerate(((3.4,"#c23a86"),(2.7,"#e8882e"),(2.0,"#7a3fa8"),(1.3,"#2f9ab0"))): p.box((0,.55+i*1.05,-.35*i+.3), (w,1.05,2.0-.3*i), c, bevel=.03); p.box((0,1.04+i*1.05,-.35*i+.3), (w+.1,.1,2.1-.3*i), "#ffffff", bevel=.02); n = int(w/.42); [cempasuchil(p, (-w/2+.2+(w-.4)*j/(n-1),1.1+i*1.05,1.15-.5*i), .15, ["#ff9a1e","#ffb52e"][j%2]) for j in range(n)]; [candle(p, (s*(w/2-.3),1.1+i*1.05,.9-.5*i), .35, .07, "#fff3dc") for s in (-1,1)]
    sugar_skull(p, (0,4.85,-.6), 1.7); P = [V(math.cos(a)*1.9,2.4+math.sin(a)*4.0,-.7) for a in np.linspace(0,math.pi,25)]; p.tube([V(1.9,0,-.7)]+P+[V(-1.9,0,-.7)], .07, "#4f8a3a", 5); [cempasuchil(p, q+V(0,0,.1), .25, ["#ff9a1e","#ffb52e","#ff5fa2"][i%3]) for i, q in enumerate(P)]
@part("day_of_the_dead","figure")
def _(p):
    P = [[V(math.sin(a)*r*(1+.05*math.sin(a*8)),y,math.cos(a)*r) for r, y in ((.12,1.5),(.22,1.35),(.2,1.0),(.45,.5),(.62,.05))] for a in np.arange(16)*2*math.pi/16]; p.grid(P, lambda i, j: ["#c23a86","#e8468f"][i%2], loop_u=True, flip=True); sugar_skull(p, (0,1.85,0), .95); p.lathe([(.0,.18),(.24,.14),(.27,.0),(.62,-.03),(.6,-.07),(.2,-.03)], "#2a2430", 16) if False else None
    with p.at((0,2.12,0)): p.lathe([(0,.2),(.22,.17),(.25,.02),(.62,.0),(.62,-.05),(.2,-.03)], "#2a2430", 16); [cempasuchil(p, (math.cos(a)*.27,.06,math.sin(a)*.27), .1) for a in np.arange(7)*.9]
@part("day_of_the_dead","fence")
def _(p):
    rail_fence(p, B.WOOD2, B.WOOD); cols = ["#ff5fa2","#ffb52e","#3fc4d8","#8fd04a","#a04fe0"]; [p.sheet(np.array([[V(-1.2+i*.48+x*.44,1.04-y,.18) for y in (.42+.05*(j%2),0)] for j, x in enumerate(np.linspace(0,1,7))]), .01, cols[i%5]) for i in range(5)]; [cempasuchil(p, (x,1.24,.05), .10) for x in (-1.25,)]
@part("diwali","mark")
def _(p):
    p.lathe([(2.6,2.6),(2.4,1.7),(1.4,.7),(.9,.5),(1.3,0),(0,0)], "#c9622f", 24); p.lathe([(0,2.2),(2.4,2.45)], "#7a3a1c", 24); [p.dot((math.cos(a)*2.55,2.35,math.sin(a)*2.55), .15, ["#ffd24a","#ff5fa2","#37b8a0"][i%3]) for i, a in enumerate(np.arange(18)*math.pi/9)]; candle(p, (0,2.2,0), .8, .75, "#f4c63f"); 
    with p.lit(2.6): p.hull(np.array([V(0,6.2,0)]+[V(math.cos(a)*.62,3.9,math.sin(a)*.62) for a in np.arange(8)*.785]+[V(0,3.0,0)]), "#fff0a8")
    for j, (r, c) in enumerate(((3.6,"#ff5fa2"),(3.2,"#ffd24a"),(2.8,"#37b8a0"))): 
        with p.lit(.4): p.lathe([(.01,.05+.01*j),(r,.05+.01*j)], c, 12)
@part("diwali","figure")
def _(p): p.lathe([(.34,1.15),(.22,1.0),(.5,.7),(.5,.4),(.25,.1),(.3,0),(0,0)], "#d9a63a", 18); [p.slab([(0,0),(.14,.3),(0,.75),(-.14,.3)], (math.sin(a)*.22,1.1,math.cos(a)*.22), .03, "#4f9a3a", rot("y",math.degrees(a))@rot("x",30)) for a in np.arange(6)*1.047]; p.dot((0,1.42,0), .3, "#8a5a2e", 2); p.cone((0,1.68,0), .1, .22, "#8a5a2e", 6); [cempasuchil(p, (math.sin(a)*.52,.62,math.cos(a)*.52), .11) for a in np.arange(10)*.628]; [(p.lathe([(0,0)],"#fff",3) if False else None, candle(p, (s*.8,.1,.35), .04, .08, "#f4c63f"), p.cyl((s*.8,0,.35), (s*.8,.14,.35), .1, .2, "#c9622f", 10)) for s in (-1,1)]
@part("diwali","post")
def _(p): p.box((0,1.05,0), (.36,2.1,.36), "#8a3f5a"); p.box((0,2.15,0), (.52,.14,.52), "#d9a63a"); p.lathe([(0,2.2)],"#fff",3) if False else None; p.cyl((0,2.22,0), (0,2.42,0), .14, .27, "#c9622f", 10); candle(p, (0,2.36,0), .08, .11, "#f4c63f")
@part("thanksgiving","mark")
def _(p):
    p.blob((0,2.7,.3), 1.75, "#7a4a28", "#a8703f", 2, .04, (1,1,.95)); cols = ["#c0392b","#e07b2a","#e8b02f","#8a4b2a"]
    for ring, (n, L) in enumerate(((11,4.0),(9,3.0))): [p.hull(np.array([V(0,2.7,-.5+.25*ring)+rot("z",a)@V(x,y,z) for x, y in ((-.14,.8),(.14,.8),(.5,L-.7),(.32,L-.1),(-.32,L-.1),(-.5,L-.7)) for z in (-.06,.06)]), cols[(k+ring)%4]) for k, a in enumerate(np.linspace(-88,88,n))]
    p.tube([V(0,3.3,1.5),V(0,4.2,1.9),V(0,5.0,1.75)], lambda t: .42-.12*t, "#7a4a28", 9); p.dot((0,5.2,1.8), .5, "#7a4a28", 2); p.cyl((0,5.15,2.2), (0,5.0,2.8), .2, .02, "#f0a52e", 7); p.tube([V(0,5.05,2.3),V(.06,4.6,2.45),V(.04,4.25,2.35)], .11, "#d0352f", 6); [p.dot((s*.24,5.35,2.18), .11, "#ffffff", 1) for s in (-1,1)]; [p.dot((s*.25,5.36,2.28), .06, "#1f1b22") for s in (-1,1)]; [p.cyl((s*.55,0,.4), (s*.5,1.3,.4), .12, .14, "#f0a52e", 7) for s in (-1,1)]; [p.blob((s*1.55,2.8,.5), .75, "#6b3f22", "#8f5c34", 1, .06, (.5,1,1.1)) for s in (-1,1)]; p.cyl((0,5.6,1.75), (0,5.66,1.75), .62, .62, "#26242a", 14); p.cyl((0,5.66,1.75), (0,6.3,1.75), .4, .34, "#26242a", 14); p.box((0,5.82,2.1), (.24,.2,.06), "#f4c63f")
@part("thanksgiving","figure")
def _(p): [pumpkin(p, c, r) for c, r in (((-.6,0,.2),.38),((.55,0,.3),.3),((.1,0,.6),.22))]; [(p.cyl((x,0,z),(x+U(-.1,.1),2.1,z),.03,.025,"#c9a14a",5), [p.slab([(-.05,0),(.05,0),(.0,.7)], (x,.6+.4*j,z), .02, "#d9b45a", rot("y",U(0,360))@rot("x",U(30,60))) for j in range(4)]) for x, z in ((-.2,-.2),(0,-.3),(.2,-.2),(.1,-.05),(-.1,-.05))]; p.ring(.3,.06,"#a5482a",12,5,wave=lambda a: 1.1)
def autumn(p, lo, hi):
    p.cyl((0,0,0), (.08,2.3,0), .3, .19, "#6d5138", 9); p.cyl((.05,1.7,0), (.9,2.9,.2), .12, .07, "#6d5138", 7); p.cyl((.05,1.6,0), (-.8,2.8,-.2), .12, .07, "#6d5138", 7); [p.blob(c, r, lo, hi, 2, .09) for c, r in (((0,3.9,0),1.5),((1.05,3.2,.3),1.0),((-1.05,3.1,-.2),1.05),((.1,3.0,1.0),.95),((-.1,3.2,-1.0),.95))]
@part("thanksgiving","tree1")
def _(p): autumn(p, "#b5401e", "#f0922e")
@part("thanksgiving","tree2")
def _(p): p.cyl((0,0,0), (0,1.2,0), .24, .2, "#6d5138", 8); p.blob((0,3.4,0), 1, "#c98a1e", "#ffd24a", 2, .08, (1.0,2.7,1.0))
for _n in ("new_year", "hanukkah"):
    PARTS += [(_n, "tree1", lambda p: autumn(p, "#6f9a94", "#f6fbff")), (_n, "tree2", lambda p: (p.cyl((0,0,0), (0,1.2,0), .24, .2, "#6d5138", 8), p.blob((0,3.4,0), 1, "#5f8f8a", "#f6fbff", 2, .08, (1.0,2.7,1.0)))), (_n, "bush", lambda p: [p.blob(c, r, "#7fa8a0", "#ffffff", 1, .1) for c, r in (((0,.45,0),.65),((.55,.35,.15),.45),((-.5,.33,-.1),.48))])]
PARTS += [("christmas", "bush", PARTS[-1][2])]
@part("hanukkah","mark")
def _(p):
    g = "#d9b13a"; p.lathe([(0,.5),(1.3,.45),(1.5,.2),(1.5,0),(0,0)], g, 18); p.cyl((0,.4,0), (0,6.0,0), .2, .17, g, 10)
    for i in range(1,5): r = .85*i; p.tube([V(r*math.cos(t),5.4+r*math.sin(t)*1.0,0) for t in np.linspace(math.pi,2*math.pi,17)], .13, g, 7)
    for i in range(-4,5): x = i*.85; y = 6.1 if i == 0 else 5.4; p.cyl((x,y-.1,0), (x,y+.12,0), .16, .24, g, 10); candle(p, (x,y+.12,0), .75, .12, ["#ffffff","#6aa4ff"][i%2 if i else 0])
    p.dot((0,3.2,0), .32, g, 1); p.dot((0,2.0,0), .28, g, 1)
@part("hanukkah","figure")
def _(p):
    with p.at((0,.1,0), rot("z",12)): p.hull(np.array([V(x,1.55,z) for x in (-.55,.55) for z in (-.55,.55)]+[V(x,.7,z) for x in (-.55,.55) for z in (-.55,.55)]+[V(0,.0,0)]), "#3f7fd8"); p.cyl((0,1.55,0), (0,2.1,0), .1, .1, "#e8eefc", 8); p.slab([(-.22,-.28),(-.12,-.28),(-.12,.16),(.12,.16),(.12,-.28),(.22,-.28),(.22,.28),(-.22,.28)], (0,1.13,.56), .03, "#ffffff")
    [p.cyl((x,0,z), (x,.06,z), .16, .16, "#f4c63f", 10) for x, z in ((.75,.3),(.95,.0),(-.8,.35),(-.65,.55))]
def xmas_tree(p, k, decorate, snow=True):
    p.cyl((0,0,0), (0,.9*k,0), .22*k, .2*k, "#6b4a2e", 8); T = [(.7,1.55,1.5),(1.55,1.25,1.35),(2.35,.95,1.2),(3.05,.62,1.05)]
    for i, (y, r, h) in enumerate(T):
        n = 12; ring = [V(math.cos(a)*r*(1 if j%2 else .82)*k,(y+(0 if j%2 else .10))*k,math.sin(a)*r*(1 if j%2 else .82)*k) for j, a in enumerate(np.arange(n)*2*math.pi/n)]; top = V(0,(y+h)*k,0); [p.tris([np.array([ring[j],top,ring[(j+1)%n]])], ["#2f7a45","#28693b"][j%2]) for j in range(n)]; [p.tris([np.array([ring[(j+1)%n],V(0,(y+.15)*k,0),ring[j]])], "#1f5230") for j in range(n)]
        if snow: [p.dot(ring[j]+V(0,.04*k,0), .13*k, "#ffffff", 0) for j in range(1,n,2)]
        if decorate: [p.bulb(ring[j]*V(.94,1,.94)+V(0,-.06*k,0), .10*k, ["#ff4d4d","#ffd24a","#4d9aff","#ff7ad9"][(j//2+i)%4], 1.6) for j in range(0,n,2)]
@part("christmas","mark")
def _(p):
    xmas_tree(p, 2.2, True)
    with p.lit(2.4): p.slab(star(.75), (0,9.5,0), .2, "#ffe08a")
    [gift(p, c, s, a, b) for c, s, a, b in (((-1.9,0,1.6),.9,"#c23b35","#ffe08a"),((1.7,0,1.8),.75,"#2f7ad0","#ffffff"),((.3,0,2.4),.6,"#ffffff","#c23b35"),((-.8,0,2.5),.5,"#37a35a","#ffe08a"))]
@part("christmas","figure")
def _(p): snowman(p)
@part("christmas","tree1")
def _(p): xmas_tree(p, 1.05, False)
@part("christmas","tree2")
def _(p): xmas_tree(p, 1.3, False)
@part("christmas","post")
def _(p): [p.hull(np.array([V(math.cos(a)*.16,.3*i+dy+.10*math.cos(a-.0)*0+.12*math.sin(a),math.sin(a)*.16) for a in np.arange(10)*.628 for dy in (0,.3)]), ["#e0382e","#ffffff"][i%2]) for i in range(8)]; p.tube([V(0,2.4+.38*math.sin(t),-.3+.3*math.cos(t)) for t in np.linspace(0,3.0,9)], .13, "#e0382e", 8)
@part("kwanzaa","mark")
def _(p):
    p.hull(np.array([V(x,y,z) for x, y in ((-2.6,1.6),(2.6,1.6),(-2.6,1.2),(2.6,1.2),(-1.4,.3),(1.4,.3)) for z in (-.5,.5)]), "#7a4a28"); p.box((0,.2,0), (3.0,.4,1.3), "#5d3820"); [p.slab([(-.16,0),(0,.16),(.16,0),(0,-.16)], (x,1.1,.52), .04, c) for x, c in zip(np.linspace(-1.8,1.8,7),["#d0352f","#f4c63f","#2f8a45"]*3)]
    for i, x in enumerate(np.linspace(-2.2,2.2,7)): c = "#26242a" if i == 3 else ("#d0352f" if i < 3 else "#2f8a45"); y = 1.6+(.5 if i == 3 else .16*(3-abs(i-3))); p.cyl((x,1.5,0), (x,y+.1,0), .3, .3, "#5d3820", 10); candle(p, (x,y,0), 1.9, .2, c)
@part("kwanzaa","figure")
def _(p):
    p.lathe([(.75,.7),(.65,.2),(.5,0),(0,0)], lambda i, j: ["#c9954f","#a87437"][(i+j)%2], 18); p.lathe([(0,.55),(.7,.62)], "#8f6230", 18); [p.dot(c, r, h, 1) for c, r, h in (((-.3,.8,.1),.22,"#d0352f"),((.1,.8,.3),.2,"#f0922e"),((.35,.8,-.05),.24,"#7fae3a"),((0,.85,-.25),.2,"#8a3fa8"),((-.05,1.0,.05),.18,"#f4c63f"))]
    with p.at((.35,.55,.35), rot("z",-22), .9): I_corn(p)
    p.lathe([(.24,1.0),(.26,.75),(.06,.5),(.06,.2),(.2,0),(0,0)], "#8a5a33", 12) if False else None
    with p.at((-1.05,0,.2)): p.lathe([(.22,.85),(.25,.6),(.06,.42),(.06,.12),(.2,.0),(0,0)], "#8a5a33", 12)
@part("kwanzaa","deco")
def _(p):
    garland_barn(p, HOL["kwanzaa"][0]); cols = ["#d0352f","#26242a","#2f8a45"]
    for s in (-1,1): [p.box((s*3.3,3.0-.42*j,3.2), (.85,.40,.05), cols[j%3], bevel=.005) for j in range(6)]; [p.slab([(-.12,0),(0,.12),(.12,0),(0,-.12)], (s*3.3,3.0-.42*j,3.24), .02, "#f4c63f") for j in range(6)]

@part("common","ufo")
def _(p):
    p.lathe([(0,.55),(1.1,.5),(2.6,.12),(2.75,0),(2.6,-.14),(1.5,-.42),(.9,-.5),(0,-.5)], lambda i, j: ["#aab6c4","#98a5b4"][i%2], 28); p.lathe([(1.12,.5),(1.18,.62),(1.02,.68)], "#6d7a8a", 24)
    with p.lit(.5): p.blob((0,.62,0), 1.0, "#7fe6d8", "#c8fff4", 2, .0, (1,.8,1))
    p.dot((0,.85,.1), .33, "#7ed06a", 1); [p.dot((x,.92,.36), .1, "#14201a") for x in (-.13,.13)]
    for i, a in enumerate(np.arange(14)*2*math.pi/14): p.bulb((math.cos(a)*2.3,-.22,math.sin(a)*2.3), .15, ["#ffe26a","#ff7ab8","#7fe9ff"][i%3], 2.6)
    with p.lit(2.2): p.cyl((0,-.56,0), (0,-.49,0), .72, .8, "#c8ffd8", 20)

if __name__ == "__main__":
    B.OUT.mkdir(parents=True, exist_ok=True); want = set(sys.argv[1:]); done = {}
    for world, name, f in PARTS: done[(world, name)] = f                    # a later definition replaces an earlier one
    for (world, name), f in done.items():
        if want and world not in want: continue
        p = W()
        try: f(p); p.save(f"{world}_{name}")
        except Exception as e: print("FAILED", world, name, type(e).__name__, e); (sys.exit(1) if False else None)
