#!/usr/bin/env python3
"""Builds the wearable items as GLB files skinned to the ostrich skeleton, so they follow every animation.

Usage: python tools/build_cosmetics.py
Items are modelled in place on the standing bird. The catalogue is game/config/cosmetics.json.
"""
import math
from contextlib import contextmanager
import numpy as np
import build_assets as B
from build_assets import V, rot, srgb, Prop, BONES, BI, icosphere

B.OUT = B.OUT/"cosmetics"
DENSE, RADII = B.neck_path(); DENSE = np.array(DENSE)
GOLD, INK, CREAM, RED, NAVY, TEAL, PINK, GREEN, BROWN, STEEL = "#e8b93f", "#26242a", "#f3ead8", "#c23b35", "#2d4674", "#2f9a94", "#ee86ac", "#4f9148", "#7d5330", "#a9b1b8"

class Item(Prop):
    """Prop with a movable frame and bone weights. Set .bone to a bone name or a function(point) -> weights."""
    def __init__(s, bone): super().__init__(); s.bone = bone; s.R, s.t, s.j, s.w = np.eye(3), V(0,0,0), [], []
    @contextmanager
    def at(s, t, r=np.eye(3), k=1.):
        old = s.R, s.t; s.t = s.R@np.array(t, float)+s.t; s.R = s.R@r*k
        try: yield s
        finally: s.R, s.t = old
    def tris(s, tri, col):
        col = srgb(col) if isinstance(col, str) else col; n0 = len(s.p); super().tris([np.asarray(q) @ s.R.T + s.t for q in tri], col)
        for q in s.p[n0:]:
            w = {s.bone: 1.} if isinstance(s.bone, str) else s.bone(q); it = sorted(w.items(), key=lambda kv: -kv[1])[:4]; tot = sum(v for _, v in it); it += [(it[0][0], 0.)]*(4-len(it))
            s.j.append([BI[b] for b, _ in it]); s.w.append([v/tot for _, v in it])
    def save(s, name): B.write_glb(name, s.p, s.n, np.arange(len(s.p)).reshape(-1,3), color=np.clip(s.c, 0, 1), joints=s.j, weights=s.w, bones=BONES)

    # ---- surfaces that are not convex
    def grid(s, P, col, loop_u=False, loop_v=False, flip=False):
        """P[i][j] -> point. col: colour or function(i, j)."""
        P = np.asarray(P, float); a, b = P.shape[:2]
        for i in range(a if loop_u else a-1):
            for j in range(b if loop_v else b-1):
                q = [P[i,j], P[(i+1)%a,j], P[(i+1)%a,(j+1)%b], P[i,(j+1)%b]]
                if flip: q = q[::-1]
                c = col(i, j) if callable(col) else col
                s.tris([np.array([q[0],q[1],q[2]]), np.array([q[0],q[2],q[3]])], srgb(c) if isinstance(c, str) else c)
    def lathe(s, prof, col, n=18, sq=(1,1), wave=None):
        """Revolves (radius, height) around Y. Outline runs from the top or outside down, solid on its right."""
        P = [[V(math.sin(a)*r*sq[0], h+(wave(a, r) if wave else 0), math.cos(a)*r*sq[1]) for r, h in prof] for a in np.arange(n)*2*math.pi/n]
        s.grid(P, col, loop_u=True, flip=True)
    def ring(s, R, r, col, n=20, m=7, sq=(1,1), h=1., wave=None):
        """Torus around Y."""
        P = [[V(math.sin(a)*(R+r*math.cos(b))*sq[0], r*h*math.sin(b)+(wave(a) if wave else 0), math.cos(a)*(R+r*math.cos(b))*sq[1]) for b in np.arange(m)*2*math.pi/m] for a in np.arange(n)*2*math.pi/n]
        s.grid(P, col, loop_u=True, loop_v=True)
    def tube(s, pts, r, col, m=6, closed=False):
        pts = [np.array(p, float) for p in pts]; n = len(pts); P = []
        for i, p in enumerate(pts):
            t = pts[(i+1)%n if closed else min(i+1,n-1)]-pts[(i-1)%n if closed else max(i-1,0)]; t /= np.linalg.norm(t)
            x = np.cross(V(0,1,0) if abs(t[1]) < .9 else V(1,0,0), t); x /= np.linalg.norm(x); y = np.cross(t, x); k = r(i/(n-1)) if callable(r) else r
            P.append([p+(x*math.cos(b)+y*math.sin(b))*k for b in np.arange(m)*2*math.pi/m])
        s.grid(P, col, loop_u=closed, loop_v=True, flip=True)
        if not closed:
            for e, c, sgn in ((0, pts[0], 1), (-1, pts[-1], -1)):
                for k in range(m):
                    t = np.array([c, P[e][(k+1)%m], P[e][k]][::1]); s.tris([t if sgn > 0 else t[::-1]], srgb(col(0,0) if callable(col) else col))
    def plate(s, poly, thick, col, side=None):
        """Flat star-shaped outline in XY (counter-clockwise), facing +Z."""
        q = [V(x, y, 0) for x, y in poly]; n = len(q); c = sum(q)/n; z = V(0,0,thick/2); col = srgb(col); side = srgb(side) if side else col*.8
        for i in range(n):
            a, b = q[i], q[(i+1)%n]; s.tris([np.array([c+z,a+z,b+z]), np.array([c-z,b-z,a-z])], col); s.tris([np.array([a-z,b-z,b+z]), np.array([a-z,b+z,a+z])], side)
    def sheet(s, P, thick, col, under=None):
        """Curved cloth with a back side."""
        P = np.asarray(P, float); du = np.gradient(P, axis=0); dv = np.gradient(P, axis=1); n = np.cross(du, dv); n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-9); Q = P-n*thick
        s.grid(P, col); s.grid(Q, under or col, flip=True)
        a, b = P.shape[:2]
        for i, f in ((0, True), (a-1, False)): s.grid(np.stack([P[i], Q[i]]), under or (col if isinstance(col, str) else col(0,0)), flip=f)
        for j, f in ((0, False), (b-1, True)): s.grid(np.stack([P[:,j], Q[:,j]]), under or (col if isinstance(col, str) else col(0,0)), flip=f)
    def dot(s, c, r, col, sub=1): p, f = icosphere(sub); s.tris([p[list(t)]*r+np.array(c, float) for t in f], srgb(col))

def ngon(r, n=20, sq=(1,1), a0=0.): return [(r*sq[0]*math.cos(a0+2*math.pi*k/n), r*sq[1]*math.sin(a0+2*math.pi*k/n)) for k in range(n)]
def star(r, inner=.45, n=5): return [((r if k%2 == 0 else r*inner)*math.sin(-math.pi*k/n), (r if k%2 == 0 else r*inner)*math.cos(-math.pi*k/n)) for k in range(2*n)]
def heart(r): return [(x*r/16, (y+2.5)*r/16) for x, y in ((-16*math.sin(t)**3, 13*math.cos(t)-5*math.cos(2*t)-2*math.cos(3*t)-math.cos(4*t)) for t in np.arange(24)*2*math.pi/24)]

# ================================================================ hats
ITEMS = []
def item(slot):
    def deco(f): ITEMS.append((slot, f.__name__, f)); return f
    return deco

@contextmanager
def hat(tilt=-9, k=1.12, up=0.):
    """Frame with the origin on top of the head: Y up, Z towards the beak."""
    p = Item("head")
    with p.at((0,2.757+up,.700), rot("x", tilt), k): yield p

@item("hat")
def straw_hat():
    with hat() as p:
        p.lathe([(0,.125),(.07,.120),(.105,.090),(.125,.005),(.30,-.020),(.305,-.032),(.12,-.014)], lambda i, j: "#e3c273" if (i+j)%2 else "#d8b25f", 24, wave=lambda a, r: .02*math.sin(a*3)*max(0,r-.13)*5); p.ring(.121, .017, RED, 24, 5, h=1.3, wave=lambda a: .026)
    return p
@item("hat")
def cowboy_hat():
    with hat() as p:
        w = lambda a, r: max(0,r-.12)*(1.0*abs(math.sin(a))**3-.12)
        p.lathe([(.12,.0),(.20,.0),(.29,.0),(.295,-.016),(.20,-.018),(.115,-.02)], BROWN, 28, (1,1.15), w)
        P = [[V(math.sin(a)*r*.95, h-(.05*max(0,math.cos(a*2))*(1 if r < .1 else 0)*(1 if h > .1 else 0)), math.cos(a)*r*1.12) for r, h in ((.001,.125),(.05,.150),(.092,.165),(.112,.12),(.124,-.01))] for a in np.arange(20)*2*math.pi/20]
        p.grid(P, "#8d6038", loop_u=True, flip=True); p.ring(.121, .012, INK, 24, 5, (.97,1.13), 1.4, lambda a: .016)
        with p.at((0,.022,.150)): p.plate(star(.032), .012, GOLD)
    return p
@item("hat")
def top_hat():
    with hat(-14) as p:
        p.lathe([(0,.29),(.125,.29),(.118,.15),(.112,.012),(.205,.004),(.215,-.012),(.11,-.014)], INK, 24, wave=lambda a, r: .10*max(0,r-.12)*4*math.sin(a)**2); p.ring(.114, .010, RED, 24, 5, h=3.2, wave=lambda a: .04)
    return p
@item("hat")
def party_hat():
    with hat(-6) as p:
        P = [[V(math.sin(a)*r, h, math.cos(a)*r) for r, h in ((.004,.33),(.032,.25),(.062,.17),(.092,.09),(.122,-.01))] for a in np.arange(20)*2*math.pi/20]
        p.grid(P, lambda i, j: ("#ef5d74","#f7d154","#4bb6c9","#f7f2e4")[(i//2+j)%4], loop_u=True, flip=True)
        for k in range(12): a = k*math.pi/6; p.dot((math.sin(a)*.121,-.005,math.cos(a)*.121), .020, "#f7f2e4")
        p.dot((0,.34,0), .042, "#f7d154", 2)
    return p
@item("hat")
def beanie():
    with hat(-12) as p:
        p.lathe([(0,.165),(.05,.158),(.09,.13),(.118,.08),(.126,.02)], lambda i, j: TEAL if i%2 else "#27857f", 24); p.lathe([(.128,.055),(.143,.045),(.146,.0),(.138,-.025),(.115,-.025)], lambda i, j: CREAM if i%2 else "#dccfb4", 24); p.dot((0,.185,0), .046, CREAM, 2)
    return p
@item("hat")
def propeller_cap():
    with hat() as p:
        cols = (RED, GOLD, "#3f78c2", GREEN); p.lathe([(0,.125),(.05,.118),(.09,.09),(.118,.04),(.124,-.01)], lambda i, j: cols[i//4%4], 24)
        P = [[V(math.sin(a)*r, -.004-(r-.1)*.22, math.cos(a)*r) for r in (.105,.15,.215)] for a in np.linspace(-.85,.85,9)]; p.sheet(np.array(P), .012, "#3f78c2")
        p.cyl((0,.12,0),(0,.175,0),.008,.008,STEEL,8); p.dot((0,.182,0),.016,GOLD)
        for s in (-1,1): p.box((s*.075,.178,0),(.13,.010,.040),RED if s>0 else GOLD,rot("x",s*24),bevel=.004)
    return p
@item("hat")
def wizard_hat():
    with hat(-8) as p:
        P = []; c = [(0,0,0,.128),(0,.09,-.004,.100),(0,.18,-.015,.072),(.008,.26,-.040,.047),(.02,.325,-.080,.026),(.03,.365,-.13,.006)]
        for a in np.arange(18)*2*math.pi/18: P.append([V(x+math.sin(a)*r, y, z+math.cos(a)*r) for x, y, z, r in c[::-1]])
        p.grid(P, "#4b3b8f", loop_u=True, flip=True); p.lathe([(.12,.006),(.27,-.012),(.275,-.024),(.115,-.012)], "#43357f", 24, wave=lambda a, r: .03*math.sin(a*2+.6)*max(0,r-.13)*6); p.ring(.121, .012, GOLD, 22, 5, h=1.5, wave=lambda a: .014)
        for a, y, s in ((.1,.085,.030),(1.6,.12,.024),(-1.5,.075,.028),(3.1,.10,.028),(-.6,.17,.020),(2.3,.055,.022)):
            r = .134-.30*y; 
            with p.at((math.sin(a)*r,y,-.006+math.cos(a)*r), rot("y",math.degrees(a))@rot("x",-17)): p.plate(star(s), .010, "#f6dc7a")
    return p
@item("hat")
def pirate_hat():
    with hat(-5) as p:
        p.lathe([(0,.115),(.07,.110),(.112,.07),(.125,-.01)], INK, 20)
        for s in (1,-1):                                                    # brim folded up at front and back
            P = [[V(x*(1+.05*v), -.015+v*(.20*(1-(abs(x)/.27)**2.2)+.025)*(1 if s>0 else .7), s*(.135*(1-(abs(x)/.29)**2)**.5+.02*v)) for v in np.linspace(0,1,4)] for x in np.linspace(-.265,.265,15)*s]
            p.sheet(np.array(P), .012, "#312d33", INK); p.tube([V(0,.004,s*.004)+q[-1] for q in P], .009, GOLD, 5)
        with p.at((0,.095,.158), rot("x",-4)):
            for s in (-1,1): p.box((0,-.030,.002),(.11,.014,.012),CREAM,rot("z",s*28),bevel=.004)
            p.dot((0,.016,.004),.031,CREAM,2); p.box((0,-.013,.008),(.032,.022,.024),CREAM,bevel=.006)
            for s in (-1,1): p.dot((s*.012,.018,.030),.009,INK)
    return p
@item("hat")
def chef_hat():
    with hat(-10) as p:
        p.lathe([(.112,.11),(.120,.10),(.122,-.012),(.108,-.012)], lambda i, j: "#ffffff" if i%2 else "#e9e6e0", 24)
        for k in range(7): a = k*2*math.pi/7; p.dot((math.sin(a)*.088,.165+.012*(k%2),math.cos(a)*.088), .078, "#f7f5f0", 1)
        p.dot((0,.205,0), .098, "#ffffff", 2)
    return p
@item("hat")
def crown():
    with hat(-10) as p:
        n = 32; P = [[V(math.sin(a)*(.118+.022*v), v*(.075+.065*(1 if k%4 == 0 else .5 if k%2 else 0)), math.cos(a)*(.118+.022*v)) for v in (0,.5,1)] for k, a in enumerate(np.arange(n+1)*2*math.pi/n)]
        p.sheet(np.array(P), .012, GOLD, "#c5972c"); p.ring(.121,.012,"#f2ca5b",32,6)
        for k in range(8):
            a = k*math.pi/4; p.dot((math.sin(a)*.141,.148,math.cos(a)*.141),.014,"#f7dc85"); p.dot((math.sin(a)*.131,.045,math.cos(a)*.131),.015,(RED,"#3f78c2",GREEN,"#8a4fb0")[k%4])
        p.lathe([(0,.075),(.06,.068),(.105,.03),(.108,.0)], "#8e2f3a", 16)
    return p
@item("hat")
def viking_helmet():
    with hat(-8) as p:
        p.lathe([(0,.135),(.05,.128),(.092,.10),(.12,.05),(.128,-.012)], STEEL, 22); p.ring(.128,.013,"#9a7434",24,5,h=1.6,wave=lambda a:.0)
        for r in (0,90):
            with p.at((0,0,0), rot("y",r)): p.tube([V(math.sin(t)*.132,math.cos(t)*.138,0) for t in np.linspace(-1.5,1.5,11)], .009, "#9a7434", 5)
        for s in (-1,1): p.tube([V(s*.115,.045,0),V(s*.17,.055,.0),V(s*.215,.095,.0),V(s*.232,.15,.0),V(s*.222,.205,.0)], lambda t: .034*(1-t)+.004, CREAM, 8)
    return p
@item("hat")
def hard_hat():
    with hat(-9) as p:
        p.lathe([(0,.135),(.05,.129),(.092,.104),(.122,.055),(.130,.0),(.145,-.006),(.146,-.016),(.12,-.016)], "#f2b632", 24)
        for x in (-.034,0,.034): p.tube([V(x,.012+.128*math.cos(t),.126*math.sin(t)) for t in np.linspace(-1.25,1.25,9)], .010, "#f7c955", 5)
        p.sheet(np.array([[V(math.sin(a)*r,-.010-(r-.13)*.2,math.cos(a)*r) for r in (.125,.16,.19)] for a in np.linspace(-.8,.8,9)]), .012, "#e7a823")
    return p
@item("hat")
def flower_crown():
    with hat(-8) as p:
        p.ring(.122,.013,"#5c7f3c",22,5)
        for k in range(9):
            a = k*2*math.pi/9; c = V(math.sin(a)*.130,.012,math.cos(a)*.130); col = ("#f08aa9","#fbf1e0","#f3b63f")[k%3]
            for q in range(5): b = q*1.257; d = V(math.cos(a)*math.cos(b),math.sin(b)*.95,-math.sin(a)*math.cos(b))*.026; p.dot(c+d+V(math.sin(a),0,math.cos(a))*.008, .021, col, 0)
            p.dot(c+V(math.sin(a),0,math.cos(a))*.024, .014, "#e09a2c" if k%3 != 2 else "#8a5a2a")
            a += .35; p.box((math.sin(a)*.134,.006,math.cos(a)*.134),(.05,.028,.010),"#74994b",rot("y",math.degrees(a))@rot("z",30),bevel=.004)
    return p
@item("hat")
def sombrero():
    with hat(-10) as p:
        p.lathe([(0,.21),(.035,.20),(.062,.15),(.095,.07),(.125,.0),(.20,-.020),(.29,-.010),(.345,.045),(.350,.035),(.29,-.026),(.12,-.018)], lambda i, j: ("#dfae5b","#dfae5b","#d39d47","#dfae5b","#dfae5b","#dfae5b",RED,"#dfae5b","#c08a3a","#c08a3a")[j], 28); p.ring(.121,.012,TEAL,24,5,h=1.8,wave=lambda a:.016)
        for k in range(14): a = k*2*math.pi/14; p.dot((math.sin(a)*.345,.048,math.cos(a)*.345),.016,CREAM)
    return p
@item("hat")
def santa_hat():
    with hat(-10) as p:
        c = [(0,.0,0,.122),(0,.08,-.01,.108),(.01,.15,-.03,.082),(.035,.19,-.07,.056),(.07,.185,-.12,.036),(.10,.14,-.155,.020)]
        p.grid([[V(x+math.sin(a)*r, y+(math.cos(a)*r*.75 if i > 2 else 0), z+math.cos(a)*r*(.5 if i > 2 else 1)) for i, (x, y, z, r) in reversed(list(enumerate(c)))] for a in np.arange(18)*2*math.pi/18], RED, loop_u=True, flip=True)
        p.ring(.122,.026,"#f8f6f1",20,7,wave=lambda a:.006+.003*math.sin(a*7)); p.dot((.106,.118,-.165),.036,"#f8f6f1",2)
    return p
@item("hat")
def traffic_cone():
    with hat(-7) as p:
        p.lathe([(0,.34),(.026,.34),(.052,.245),(.075,.165),(.098,.085),(.122,.0)], lambda i, j: ("#f1702c","#f1702c",CREAM,"#f1702c",CREAM)[j] if j < 5 else "#f1702c", 20); p.box((0,-.004,0),(.31,.022,.31),"#e0601f",bevel=.008)
    return p
@item("hat")
def mushroom_cap():
    with hat(-9) as p:
        p.lathe([(0,.185),(.08,.172),(.15,.125),(.19,.055),(.185,.012),(.15,-.012),(.09,-.006)], lambda i, j: RED if j < 4 else CREAM, 22)
        for a, e, r in ((0,.55,.030),(1.1,.95,.036),(2.3,.5,.028),(3.3,.95,.034),(4.3,.55,.030),(5.3,1.0,.032),(.6,.05,.034)): p.hull(np.array([V(math.sin(a)*math.sin(e)*.180,.0+.187*math.cos(e*.98),math.cos(a)*math.sin(e)*.180)+q*V(r,r*.6,r) for q in icosphere(1)[0]]), CREAM)
    return p

# ================================================================ glasses
EYE = V(.105,2.700,.775)
@contextmanager
def lens(p, s, turn=54, out=.052, k=1.):
    """Frame of one lens: X across the lens (towards the tail on the bird's left), Z outwards."""
    n = V(s*math.sin(math.radians(turn)), 0, math.cos(math.radians(turn)))
    with p.at(EYE*V(s,1,1)+n*out, rot("y", s*turn), k): yield p
def frame(p, rim=INK, turn=54, half=.074, out=.052, y=.0, w=.009):
    """Bridge over the beak and temples back to the head."""
    a = math.radians(turn); n = V(math.sin(a),0,math.cos(a)); f = V(-math.cos(a),0,math.sin(a)); c = EYE+n*out; front = c+f*half*.92+V(0,y+.004,0); back = c-f*half*.92+V(0,y+.004,0)
    m = lambda q: q*V(-1,1,1)
    p.tube([front, V(front[0]*.5,front[1]+.018,front[2]+.012), V(0,front[1]+.023,front[2]+.016), V(-front[0]*.5,front[1]+.018,front[2]+.012), m(front)], w, rim, 6)
    for q in (lambda v: v, m): p.tube([q(back), q(V(.142,2.703,.68)), q(V(.112,2.690,.605))], w, rim, 6)
def specs(poly, rim, glass=None, r=.010, glint=True, **kw):
    p = Item("head")
    for s in (-1,1):
        with lens(p, s, kw.get("turn",54)):
            q = [(x*-s, y) for x, y in poly]; q = q if s < 0 else q[::-1]                       # mirrored outline, same winding
            if glass: p.plate(q, .012, glass if isinstance(glass, str) else glass[(s+1)//2])
            p.tube([V(x,y,0) for x, y in q], r, rim, 6, closed=True)
            if glass and glint: p.box((-s*.016,.020,.008),(.010,.036,.004),"#ffffff",rot("z",-32),bevel=.001,vary=0)
    frame(p, rim, half=max(abs(x) for x, _ in poly), **{k: v for k, v in kw.items() if k != "turn"}); return p
@item("glasses")
def round_glasses(): return specs(ngon(.072), GOLD, r=.009)
@item("glasses")
def nerd_glasses():
    p = specs([(.08,.056),(-.08,.056),(-.076,-.05),(.076,-.05)], INK, r=.015); p.box((0,2.722,.925),(.030,.024,.012),"#f4f1ea",bevel=.003); return p
@item("glasses")
def aviators(): return specs([(.078,.045),(0,.056),(-.076,.050),(-.070,-.012),(-.030,-.062),(.022,-.064),(.066,-.022)], GOLD, "#3d4a45", r=.007)
@item("glasses")
def heart_glasses(): return specs(heart(.082), "#d63a5e", "#ff8fab", r=.010)
@item("glasses")
def star_glasses(): return specs(star(.100,.52), "#e0a526", "#fbe08a", r=.009)
@item("glasses")
def cinema_glasses(): return specs([(.082,.050),(-.082,.050),(-.078,-.048),(.078,-.048)], "#f6f4ee", ("#d8433f","#3a86cf"), r=.013, glint=False)
@item("glasses")
def pixel_shades():
    p = Item("head")
    for s in (-1,1):
        with lens(p, s):
            for row, (x0, x1) in enumerate(((-4,4),(-4,4),(-3,3),(-2,2))): p.box(((x0+x1)*.0105,.040-row*.026,0),((x1-x0)*.021,.0262,.020),"#17161a",bevel=.0005,vary=0)
            for x, y in ((-2,1),(-1,0),(-1,2),(0,1)): p.box((-s*x*.021,.040-y*.026,.0115),(.021,.026,.004),"#ffffff",bevel=.0005,vary=0)
    frame(p, "#17161a", half=.082, y=.036, w=.012); return p
@item("glasses")
def ski_goggles():
    p = Item("head"); pts = []; hh = .064
    A = np.linspace(-2.05,2.05,19); R = lambda a: (.170 if abs(a) > .5 else .158)
    cur = [V(math.sin(a)*R(a), 0, math.cos(a)*(.205 if abs(a) < 1.2 else .19)) for a in A]
    with p.at((0,2.706,.715)):
        nose = lambda a: -.040*max(0,1-abs(a)/.42)
        P = [[c*V(1+.03*math.sin(v*math.pi),1,1+.03*math.sin(v*math.pi))+V(0,hh-2*hh*v+(-nose(a)*v if abs(a) < .42 else 0),0) for v in np.linspace(0,1,5)] for a, c in zip(A, cur)][::-1]
        cols = ("#f58f3c","#f2653f","#d2487a","#8a4fb0"); p.sheet(np.array(P), .014, lambda i, j: cols[j%4], INK)
        for v in (0,-1): p.tube([q[v] for q in P], .015, "#f3f1ec", 6)
        for v in (0,-1): p.tube([P[v][0],P[v][2],P[v][-1]], .015, "#f3f1ec", 6)
        for s in (-1,1): p.sheet(np.array([[V(s*(math.sin(a)*(.165 if a < 2.4 else .150)), y, math.cos(a)*.19 if a > 2 else 0) for y in ((.030,-.030) if s > 0 else (-.030,.030))] for a in np.linspace(2.02,3.14,7)]), .012, NAVY)
    return p
@item("glasses")
def monocle():
    p = Item("head")
    with lens(p, 1): p.tube([V(x,y,0) for x, y in ngon(.074)], .012, GOLD, 7, closed=True); p.box((-.02,.022,.0),(.008,.034,.003),"#ffffff",rot("z",-32),bevel=.001,vary=0); q = V(.045,-.062,.004)@p.R.T+p.t
    p.tube([q+(V(.128,2.42,.70)-q)*t+V(.035,-.05,0)*math.sin(t*math.pi) for t in np.linspace(0,1,9)], .0055, GOLD, 5); return p
@item("glasses")
def eye_patch():
    p = Item("head")
    with lens(p, 1, out=.056): p.plate([(.066,.040),(0,.058),(-.066,.040),(-.055,-.030),(0,-.066),(.055,-.030)], .018, "#1f1d21", "#34313a")
    p.tube([V(.128,2.738,.845),V(.045,2.768,.880),V(-.06,2.780,.82),V(-.133,2.735,.72),V(-.105,2.690,.610),V(0,2.655,.578),V(.105,2.680,.615),V(.150,2.720,.72)], .009, "#1f1d21", 5); return p

# ================================================================ neck
def neck_at(y):
    i = int(np.clip(np.searchsorted(DENSE[:,1], y), 1, len(DENSE)-1)); t = (y-DENSE[i-1][1])/(DENSE[i][1]-DENSE[i-1][1]); d = DENSE[min(i+1,len(DENSE)-1)]-DENSE[max(i-2,0)]
    return DENSE[i-1]+(DENSE[i]-DENSE[i-1])*t, RADII[i-1]+(RADII[i]-RADII[i-1])*t, math.degrees(math.atan2(d[2], d[1]))
@contextmanager
def neck(p, y, flat=.6):
    """Frame around the neck: Y along it, Z forwards. Yields the neck radius there."""
    c, r, a = neck_at(y)
    with p.at(c, rot("x", a*flat)): yield r
def collar(): return Item(B.neck_w)

@item("neck")
def striped_scarf():
    p = collar(); st = lambda i, j: RED if (i//2)%2 else CREAM
    for y, extra in ((1.80,.030),(1.875,.022)):
        with neck(p, y) as r: p.ring(r+extra, .046, st, 24, 8, h=.95)
    for x, L, a in ((.035,.36,-6),(-.05,.27,7)):
        n = 9; P = [[V(x+sx*.042+math.sin(math.radians(a))*L*t, 1.80-L*t, .845+.055*math.sin(t*2.4)-.02*t) for sx in (-1,1)] for t in np.linspace(0,1,n)]; p.sheet(np.array(P), .022, lambda i, j: RED if i%2 else CREAM)
        for k in range(4): e = P[-1][0]+(P[-1][1]-P[-1][0])*(k+.5)/4; p.box(e+V(0,-.022,-.01),(.012,.05,.012),CREAM,bevel=.003)
    return p
@item("neck")
def bow_tie():
    p = collar()
    with neck(p, 1.93) as r:
        p.ring(r+.008, .012, INK, 20, 6, h=1.5); z = r+.032
        for s in (-1,1): p.hull(np.array([V(s*x,y,z+dz) for x, y, dz in ((.012,.018,.014),(.012,-.018,.014),(.012,.018,-.012),(.012,-.018,-.012),(.125,.066,.012),(.125,-.066,.012),(.125,.066,-.010),(.125,-.066,-.010))]), RED)
        for s in (-1,1):
            for x, y in ((.055,.0),(.095,.032),(.095,-.032)): p.dot((s*x,y,z+.012),.010,CREAM)
        p.box((0,0,z+.004),(.040,.046,.042),"#9c2c2a",bevel=.010)
    return p
@item("neck")
def necktie():
    p = collar()
    with neck(p, 1.96) as r:
        p.ring(r+.006,.014,CREAM,20,6,h=1.8); z = r+.028; p.hull(np.array([V(x,y,z+d) for x, y in ((-.034,.03),(.034,.03),(.020,-.032),(-.020,-.032)) for d in (-.014,.016)]), NAVY)
    n = 9; P = [[V(sx*(.020+.036*min(1,t*1.15))*(1 if t < .93 else .1), 1.93-.44*t, neck_at(1.96)[0][2]+neck_at(1.96)[1]+.030+.075*math.sin(min(1,t*1.2)*math.pi/2)+.02*t) for sx in (-1,1)] for t in np.linspace(0,1,n)]
    p.sheet(np.array(P), .014, lambda i, j: NAVY if i%2 else "#4f79b8"); return p
@item("neck")
def bandana():
    p = collar(); c = lambda i, j: "#c63f37" if (i+j)%2 else "#d9594f"
    with neck(p, 1.88) as r:
        p.ring(r+.016,.026,"#c63f37",22,7); P = [[V(math.sin(a)*(r+.045+.045*v), .012-v*.235*max(0,1-abs(a)/1.25), math.cos(a)*(r+.045+.055*v)) for v in np.linspace(0,1,6)] for a in np.linspace(-1.2,1.2,11)]; p.sheet(np.array(P), .010, c)
        for a in (-.45,0,.45):
            for v in (.25,.55):
                if v < 1-abs(a)*.9: p.dot((math.sin(a)*(r+.05+.045*v),.012-v*.235*(1-abs(a)/1.25),math.cos(a)*(r+.05+.055*v)),.011,CREAM)
        for s in (-1,1): p.hull(np.array([V(0,0,-r-.03),V(s*.02,.02,-r-.05),V(s*.075,-.055,-r-.075),V(s*.035,-.085,-r-.07),V(s*.05,-.06,-r-.045)]), "#b53831")
        p.dot((0,0,-r-.045),.026,"#b53831")
    return p
@item("neck")
def flower_lei():
    p = collar()
    with neck(p, 1.80, .3) as r:
        for k in range(16):
            a = k*2*math.pi/16; f = .5+.5*math.cos(a); c = V(math.sin(a)*(r+.055),-.085*f,math.cos(a)*(r+.055)+.02*f); col = ("#f27fa5","#fbe9a7","#f59a4a","#fdf6ee")[k%4]
            for q in range(5): b = q*1.257; p.dot(c+V(math.cos(a)*math.cos(b),math.sin(b),-math.sin(a)*math.cos(b))*.030, .024, col, 0)
            p.dot(c+V(math.sin(a),0,math.cos(a))*.022,.013,"#e8a52f")
    return p
def necklace(p, y, n, size, drop, make, flat=.3, wide=.030):
    with neck(p, y, flat) as r:
        for k in range(n): a = (k+.5)*2*math.pi/n; f = (.5+.5*math.cos(a))**1.5; make(k, V(math.sin(a)*(r+wide),-drop*f,math.cos(a)*(r+wide)+.05*f), a)
        return p.R@V(0,-drop,r+wide+.05)+p.t
@item("neck")
def gold_chain():
    p = collar()
    def link(k, c, a):
        with p.at(c, rot("y",math.degrees(a))@rot("z",0)@rot("x",90 if k%2 else 25)): p.ring(.024,.0085,GOLD,10,5,(1.25,1))
    e = necklace(p, 1.86, 22, .02, .17, link)
    with p.at(e+V(0,-.066,.012)): p.plate(ngon(.062,18),.020,GOLD,"#b98a25"); p.tube([V(x,y,.010) for x, y in ngon(.056,18)],.007,"#f7d97c",5,True); 
    with p.at(e+V(0,-.066,.026)): p.plate(star(.036),.012,"#f9e39a")
    return p
@item("neck")
def pearl_necklace():
    p = collar(); necklace(p, 1.90, 22, .02, .05, lambda k, c, a: p.dot(c, .022, "#f4eee4", 1)); necklace(p, 1.84, 26, .02, .12, lambda k, c, a: p.dot(c, .021, "#efe6d8", 1), wide=.036); return p
@item("neck")
def cow_bell():
    p = collar()
    with neck(p, 1.86) as r:
        p.ring(r+.014,.016,BROWN,22,6,h=2.2)
        for a in (.5,1.2,2,2.8,-.5,-1.2,-2,-2.8): p.dot((math.sin(a)*(r+.030),0,math.cos(a)*(r+.030)),.012,GOLD)
        with p.at((0,-.045,r+.075)): 
            p.tube([V(-.022,.030,0),V(-.018,.056,0),V(.018,.056,0),V(.022,.030,0)],.009,GOLD,5); p.hull(np.array([V(x*w,y,z*d) for y, w, d in ((.030,.038,.024),(-.095,.066,.048)) for x in (-1,1) for z in (-1,1)]+[V(x*.058,-.03,z*.040) for x in (-1,1) for z in (-1,1)]), "#dba53a"); p.box((0,-.090,0),(.142,.016,.104),"#c08c2b",bevel=.005); p.dot((0,-.108,0),.022,"#6b5a3a")
    return p
@item("neck")
def ruffled_collar():
    p = collar()
    with neck(p, 1.86, .8) as r:
        n = 48
        for lay, (R, y) in enumerate(((.165,.018),(.150,-.022))): p.sheet(np.array([[V(math.sin(a)*q, y+(.024*(1 if k%2 else -1))*((q-r)/(R-r+.001)), math.cos(a)*q) for q in np.linspace(r-.005,r+R-.02,3)] for k, a in enumerate(np.arange(n+1)*2*math.pi/n)]), .006, "#faf7f0", "#e2dccf")
        p.ring(r+.006,.016,NAVY,20,6,h=1.4)
    return p
@item("neck")
def champion_medal():
    p = collar()
    with neck(p, 1.88, .3) as r: p.ring(r+.008,.012,"#3a6fc4",20,5,h=1.6); a0 = p.R@V(.045,-.01,r+.012)+p.t
    e = V(0,1.60,.850)
    for s in (-1,1): q = a0*V(s,1,1); d = V(.017,0,0); p.hull(np.array([v+z for v in (q-d,q+d,e+V(s*.012,0,0)-d,e+V(s*.012,0,0)+d) for z in (V(0,0,.006),V(0,0,-.006))]), "#3a6fc4" if s > 0 else RED)
    with p.at(e+V(0,-.062,.004)): p.plate(ngon(.068,20),.022,GOLD,"#b98a25"); p.tube([V(x,y,.011) for x, y in ngon(.061,20)],.008,"#f7d97c",5,True)
    with p.at(e+V(0,-.062,.018)): p.plate([(.012,.036),(-.006,.036),(-.024,.018),(-.016,.012),(-.006,.020),(-.006,-.034),(.012,-.034)],.012,"#fbeab0")
    return p
@item("neck")
def headphones():
    p = collar()
    with neck(p, 1.83, .9) as r:
        p.tube([V(math.sin(a)*(r+.045),.0,math.cos(a)*(r+.040)) for a in np.linspace(.85,2*math.pi-.85,17)],.017,INK,7)
        for s in (-1,1):
            with p.at((s*.112,-.010,r+.030), rot("y",s*22)@rot("x",90), 1.35):
                p.lathe([(0,.034),(.060,.034),(.068,.024),(.068,-.004),(0,-.004)],"#31343c",18); p.lathe([(0,-.004),(.060,-.004),(.064,-.018),(.052,-.030),(0,-.030)],"#6d717c",18); p.lathe([(0,.040),(.036,.040),(.040,.034)],TEAL,18)
    return p
@item("neck")
def spiked_collar():
    p = collar()
    with neck(p, 1.88) as r:
        p.ring(r+.012,.016,INK,22,6,h=2.4)
        for k in range(11): a = k*2*math.pi/11; d = V(math.sin(a),0,math.cos(a)); p.cyl(d*(r+.020), d*(r+.095), .022, .001, STEEL, 8)
    return p

# ================================================================ back
TOP = V(0,1.850,-.06)
def drape(z, a, off):
    """Point on the outside of body, coat and folded wings. a: 0 on top, positive to the bird's left."""
    zs = [-.70,-.46,-.24,0,.22,.40,.53]; t = lambda v: np.interp(z, zs, v); w, h, y = t([.20,.44,.55,.58,.52,.40,.24]), t([.28,.37,.43,.455,.42,.33,.22]), t([1.50,1.46,1.42,1.40,1.41,1.45,1.50])
    return V(math.sin(a)*(w+off), y+math.cos(a)*(h+off), z)
def strap(p, z, col=BROWN, w=.05): p.sheet(np.array([[drape(z+dz, a, .012) for dz in (-w/2,w/2)] for a in np.linspace(-1.0,1.0,13)]), .014, col)
def back(): return Item("body")

@item("back")
def hero_cape():
    # Lies over the back and streams out above the tail, clear of the wings.
    p = back(); Z = [.50,.40,.26,.10,-.06,-.22,-.36,-.50,-.64,-.78,-.92,-1.06]
    def P(z, u):
        a = u*(1.0+.06*min(1,(.5-z)/.6)); q = drape(max(z,-.30), a, .055)
        k = max(0, min(1, (-.18-z)/.45)); k = k*k*(3-2*k); far = max(0, -.60-z)
        return V(q[0]*(1-.05*k), q[1]*(1-k)+k*(2.02-.20*u*u-.25*far+.022*math.sin(u*8+z*5)), z)
    p.sheet(np.array([[P(z, u) for u in np.linspace(1,-1,17)] for z in Z]), .016, lambda i, j: "#c8323c" if j%2 else "#b92c36", "#e0b13e")
    p.bone = B.neck_w; c, r, a = neck_at(1.66)
    with p.at(c+V(0,-.01,.01), rot("x",a)): p.ring(r+.035,.022,GOLD,22,6); p.dot((0,-.01,r+.060),.034,GOLD,2)
    return p
@item("back")
def school_backpack():
    p = back(); strap(p, .22, NAVY); strap(p, -.20, NAVY)
    with p.at(TOP+V(0,.055,.02), rot("x",-90)@rot("z",0)):                     # lies on its back: Y towards the tail
        p.box((0,0,.10),(.42,.52,.26),"#e2574c",bevel=.07); p.box((0,.12,.235),(.38,.24,.05),"#c9463d",bevel=.03); p.box((0,-.12,.235),(.30,.20,.09),"#f0b63d",bevel=.035); p.box((0,-.05,.285),(.24,.018,.012),CREAM,bevel=.004); p.box((0,.02,.262),(.06,.05,.02),CREAM,bevel=.006); p.tube([V(-.06,.25,.12),V(-.05,.31,.14),V(.05,.31,.14),V(.06,.25,.12)],.014,NAVY,6)
        for s in (-1,1): p.box((s*.225,-.06,.09),(.07,.22,.16),"#c9463d",bevel=.03)
    return p
@item("back")
def riding_saddle():
    p = back(); p.sheet(np.array([[drape(z, a, .030) for a in np.linspace(.95,-.95,15)] for z in np.linspace(-.36,.26,7)]), .018, lambda i, j: ("#2f7f86","#e8dcc0","#c4473d","#e8dcc0","#2f7f86","#2f7f86")[i%6]); p.bone = "body"; strap(p, .10)
    Q = [[drape(z, a, .055+.13*max(0,(abs(z+.04)-.10)/.18)**1.6*max(0,1-abs(a)/.75)) for a in np.linspace(.78,-.78,11)] for z in np.linspace(-.24,.17,9)]; p.sheet(np.array(Q), .045, "#8a5a33", "#6d4526")
    p.cyl(TOP+V(0,.14,.225), TOP+V(0,.24,.245), .022, .026, "#6d4526", 10); p.cyl(TOP+V(0,.24,.245), TOP+V(0,.258,.248), .045, .040, "#a8743f", 12)
    for s in (-1,1): p.tube([drape(-.03,s*.70,.06),drape(-.03,s*1.05,.08),drape(-.03,s*1.35,.09)],.013,"#6d4526",5); c = drape(-.03,s*1.35,.09); p.tube([c+V(0,-.07+.07*math.cos(t),.065*math.sin(t)) for t in np.arange(12)*math.pi/6],.011,STEEL,5,True)
    return p
@item("back")
def jet_pack():
    p = back(); strap(p, .20, INK); strap(p, -.22, INK); p.box(TOP+V(0,.075,0),(.20,.12,.46),"#4a4f57",bevel=.03)
    for s in (-1,1):
        with p.at(TOP+V(s*.165,.16,-.02), rot("x",80)):
            p.lathe([(0,.40),(.05,.37),(.10,.29),(.118,.20),(.118,-.20),(.09,-.25),(0,-.25)], lambda i, j: RED if j < 2 else "#e9e7e2" if j < 4 else "#c9cdd1", 18); p.ring(.119,.010,GOLD,18,5,wave=lambda a:.06); p.ring(.119,.010,GOLD,18,5,wave=lambda a:-.12)
            p.lathe([(.055,-.24),(.095,-.36),(.085,-.36),(.0,-.27)],"#50555c",16); p.lathe([(.070,-.35),(.052,-.46),(0,-.58)],"#ffa02e",12); p.lathe([(.045,-.36),(.030,-.44),(0,-.50)],"#ffe37a",10)
    return p
@item("back")
def turtle_shell():
    p = back(); strap(p, .24, "#d9c48b"); strap(p, -.28, "#d9c48b")
    with p.at(TOP+V(0,.0,-.02)):
        P, F = icosphere(3); q = P*V(.40,.34,.50); keep = [f for f in F if min(q[i][1] for i in f) > -.02]
        cen = [V(0,1,0)]+[V(math.sin(a)*.72,.62,math.cos(a)*.72) for a in np.arange(6)*math.pi/3]+[V(math.sin(a),.12,math.cos(a)) for a in (np.arange(10)+.5)*math.pi/5]; cen = np.array([c/np.linalg.norm(c) for c in cen])
        def col(f): m = P[list(f)].mean(0); d = np.sort(-cen@(m/np.linalg.norm(m))); return srgb("#6a4a26" if d[1]-d[0] < .055 else "#4f8a45")
        for f in keep: p.tris([q[list(f)]], col(f))
        p.ring(.405,.032,"#d8c27e",28,7,(1,1.25),wave=lambda a:-.02)
    return p
@item("back")
def butterfly_wings():
    p = back(); strap(p, .10, INK, .035)
    for s in (-1,1):
        X = V(s*.80,.52,-.30); X /= np.linalg.norm(X); U = V(-s*.30,.62,.42); U -= X*np.dot(U,X); U /= np.linalg.norm(U); N = np.cross(X,U); R = np.stack([X,U,N],1)
        with p.at(TOP+V(s*.05,.02,.02), R):
            up = [(0,-.02),(.10,-.06),(.34,-.03),(.50,.10),(.58,.30),(.50,.42),(.32,.38),(.12,.20)]; lo = [(0,.02),(.06,-.14),(.16,-.34),(.30,-.42),(.40,-.32),(.40,-.16),(.28,-.04)]
            f = (lambda v: v) if s > 0 else (lambda v: v[::-1])
            for o, c in ((up,"#3f7fd0"),(lo,"#35b0c0")):
                p.plate(f(o), .014, INK); m = np.mean(o, 0); i = [tuple(m+(np.array(v)-m)*.80) for v in o]; p.plate(f(i), .022, c); i = [tuple(m+(np.array(v)-m)*.36) for v in o]; p.plate(f(i), .030, "#f7d154")
            for x, y in ((.50,.33),(.52,.24),(.45,.38)): p.dot((x,y,0),.018,CREAM)
    p.tube([TOP+V(0,.02,.24),TOP+V(0,.05,.05),TOP+V(0,.03,-.16)],.034,INK,7); return p
@item("back")
def dragon_wings():
    p = back(); strap(p, .10, "#5a2430", .035)
    for s in (-1,1):
        o = TOP+V(s*.06,.0,.04); el = o+V(s*.24,.34,-.06); tips = [o+V(s*.80,.46,-.22),o+V(s*.74,.10,-.38),o+V(s*.52,-.08,-.46),o+V(s*.20,-.02,-.42)]
        p.tube([o,o+V(s*.14,.16,.0),el],lambda t:.036-.010*t,"#7c2f3d",7); p.cyl(el,el+V(s*.02,.10,.03),.020,.001,CREAM,7)
        for t in tips[:3]: p.tube([el,(el+t)/2+V(0,.045,0),t],lambda t:.020-.014*t,"#7c2f3d",6)
        fan = tips+[o+V(0,.02,-.12)]
        for a, b in zip(fan, fan[1:]):
            m = (a+b)/2*.80+el*.20; h = V(0,.004,0)
            for tri in ((el,a,m),(el,m,b)): t = np.array(tri); p.tris([t+h, t[::-1]-h], srgb("#c9505a"))
    return p
@item("back")
def party_balloons():
    p = back(); strap(p, .02, CREAM, .04); k = TOP+V(0,.045,0); p.dot(k,.035,CREAM)
    for (x, y, z), c in zip(((-.22,.78,.02),(.20,.84,.04),(0,1.00,-.10),(.05,.70,-.24),(-.16,.98,-.26),(.24,.62,-.18)),(RED,"#3f8fd0",GOLD,GREEN,"#a45fc0",PINK)):
        b = TOP+V(x,y,z)*V(1,.80,1); p.tube([k,(k+b)/2+V(x*.15,-.02,0),b-V(0,.13,0)],.0045,CREAM,4)
        with p.at(b): p.lathe([(0,.135),(.06,.122),(.104,.075),(.115,.015),(.095,-.055),(.05,-.105),(.012,-.130),(.022,-.150),(0,-.150)],c,14); p.dot((.045,.06,.075),.020,"#ffffff")
    return p
@item("back")
def surfboard():
    p = back(); strap(p, .22, INK); strap(p, -.24, INK); n = 15; T = np.linspace(-1,1,n)
    with p.at(TOP+V(0,.075,-.10), rot("x",3)):
        w = lambda t: .19*(1-abs(t)**2.6)**.62+.002; y = lambda t: .10*max(0,t)**3+.02*t*t
        top = np.array([[V(u*w(t), y(t)+.022*(1-u*u*.6), t*.98) for u in np.linspace(1,-1,7)] for t in T]); bot = np.array([[V(u*w(t), y(t)-.022*(1-u*u*.6), t*.98) for u in np.linspace(1,-1,7)] for t in T])
        stripe = lambda i, j: "#f4efe2" if j in (0,5) else ("#f3a13b" if j in (1,4) else "#2fa3a8"); p.grid(top, stripe, flip=True); p.grid(bot, "#e8e0cd"); p.grid(np.stack([top[:,0],bot[:,0]]), CREAM, flip=True); p.grid(np.stack([top[:,-1],bot[:,-1]]), CREAM)
        p.hull(np.array([V(x,y0,z) for x in (-.007,.007) for y0, z in ((-.01,-.70),(-.01,-.88),(.0,-.72),(.17,-.94),(.17,-.89))]), INK)
    return p
@item("back")
def acoustic_guitar():
    p = back(); p.tube([drape(z, a, .02) for z, a in ((.40,-.9),(.30,-.4),(.14,.1),(-.05,.6),(-.20,1.0))],.016,BROWN,6)
    with p.at(TOP+V(.02,.095,-.14), rot("y",-24)@rot("x",-90)@rot("z",0)):    # face up, neck of the guitar towards the tail
        o = [(.15*math.cos(t)*(1.32-.30*math.sin(t))*(1-.22*math.exp(-((math.sin(t)-.12)/.25)**2)), .27*math.sin(t)-.02) for t in np.arange(32)*2*math.pi/32]; p.plate(o, .105, "#d08a3e", "#7a4522")
        with p.at((0,.045,.056)): p.plate(ngon(.052,16),.006,"#3a2415"); p.tube([V(x,y,.002) for x, y in ngon(.058,16)],.005,CREAM,4,True)
        p.box((0,-.145,.060),(.13,.030,.016),"#3a2415",bevel=.004); p.box((0,.47,.050),(.050,.52,.032),"#4c2e1a",bevel=.006); p.box((0,.765,.046),(.078,.12,.026),"#7a4522",rot("x",-6),bevel=.008)
        for y in np.linspace(.27,.70,9): p.box((0,y,.068),(.048,.005,.004),STEEL,bevel=.001)
        for s in (-1,1):
            for y in (.735,.768,.80): p.dot((s*.048,y,.045),.012,CREAM)
        for x in (-.015,-.005,.005,.015): p.box((x,.31,.0735),(.0022,.90,.0022),"#efe6d0",bevel=.0004)
    return p
@item("back")
def picnic_basket():
    p = back(); strap(p, .16); strap(p, -.20)
    with p.at(TOP+V(0,.035,-.02)):
        P = [[V(x*k, y, z*k) for y, k in ((.25,1.08),(.17,1.05),(.085,1.02),(0,.98))] for x, z in ((.23,.17),(0,.18),(-.23,.17),(-.24,0),(-.23,-.17),(0,-.18),(.23,-.17),(.24,0))]; Pd = []
        for i in range(8): a, b = np.array(P[i]), np.array(P[(i+1)%8]); Pd += [a, (a*2+b)/3, (a+b*2)/3]
        p.grid(Pd, lambda i, j: "#c9954f" if (i+j)%2 else "#a87437", loop_u=True, flip=False); p.box((0,.02,0),(.44,.04,.33),"#8f6230"); p.tube([V(x,y,z) for x, y, z in [(q[0][0],.255,q[0][2]) for q in P]],.018,"#8f6230",6,True)
        cloth = lambda i, j: "#d6453f" if (i+j)%2 else "#f7efe2"; p.sheet(np.array([[V(x, .275+.05*math.cos(x*5)*math.cos(z*6)-(.17*max(0,(abs(z)-.17)/.09)), max(-.205,min(.205,z))) for x in np.linspace(.25,-.25,11)] for z in np.linspace(-.27,.27,11)]), .010, cloth)
        p.tube([V(.23*math.cos(t),.25+.22*math.sin(t),0) for t in np.linspace(0,math.pi,13)],.018,"#8f6230",6); p.cyl((-.10,.28,.06),(-.17,.47,.10),.042,.036,"#d9a05a",9); p.dot((.10,.34,.05),.055,RED,2); p.cyl((.03,.30,-.07),(.05,.45,-.08),.036,.036,"#2f5c3a",10); p.cyl((.05,.45,-.08),(.057,.52,-.084),.014,.014,"#2f5c3a",8)
    return p
@item("back")
def snail_shell():
    p = back(); strap(p, .20, "#d9b98c"); strap(p, -.24, "#d9b98c"); c = TOP+V(0,.27,-.05)
    T = np.linspace(0,1,40); pts = [c+V(.10*(1-t)*0+.13*t-.02, math.sin(t*13.4-1.5)*(.235*(1-t)**1.15), math.cos(t*13.4-1.5)*(.235*(1-t)**1.15)) for t in T]
    for side in (1,-1): p.tube([q*V(side,1,1) for q in pts], lambda t: .115*(1-t)**.85+.022, lambda i, j: "#8f4f27" if j in (0,11) else ("#e9b06d" if j%2 else "#dc9d58"), 12)
    p.tube([c+V(0,-.10,.30),c+V(0,-.20,.26),c+V(0,-.245,.06),c+V(0,-.24,-.16)],lambda t:.10-.055*t,"#c9793f",10); return p
@item("back")
def toy_rocket():
    p = back(); strap(p, .22, INK); strap(p, -.24, INK); p.box(TOP+V(0,.045,.0),(.16,.07,.50),"#4a4f57",bevel=.02)
    with p.at(TOP+V(0,.225,-.02), rot("x",90)):
        p.lathe([(0,.62),(.045,.54),(.095,.42),(.135,.27),(.145,.05),(.130,-.18),(.095,-.32),(0,-.32)], lambda i, j: RED if j < 2 else "#f3f0e8", 20); p.ring(.144,.011,RED,20,5,wave=lambda a:.02)
        for a in (0,120,240):
            with p.at((0,0,0), rot("y",a+180)): p.hull(np.array([V(x,y,z) for x in (-.013,.013) for y, z in ((-.05,.12),(-.28,.09),(-.44,.27),(-.30,.27))]), "#3f78c2")
        with p.at((0,.20,-.138), rot("x",-8)@rot("y",180)): p.tube([V(x,y,0) for x, y in ngon(.050,16)],.013,GOLD,6,True); p.plate(ngon(.048,16),.012,"#7cc4e6")
        p.lathe([(.05,-.31),(.085,-.40),(0,-.36)],"#50555c",14); p.lathe([(.062,-.39),(.045,-.50),(0,-.64)],"#ffa02e",12); p.lathe([(.040,-.40),(.026,-.48),(0,-.54)],"#ffe37a",10)
    return p

if __name__ == "__main__":
    B.OUT.mkdir(parents=True, exist_ok=True)
    for slot, name, make in ITEMS: make().save(name)
    print({s: sum(1 for x in ITEMS if x[0] == s) for s in ("hat","glasses","neck","back")})
