#!/usr/bin/env python3
"""Draws the nameplates as 640x192 PNG files. Needs Pillow and numpy.

Layout: the left and right 224 pixels keep their shape, the 192 in the middle repeat to fit the name.
The bar is 96 pixels tall; ornaments may stick out of it. Replace any PNG with your own art of the same layout.
"""
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageChops

OUT = Path(__file__).resolve().parent.parent/"game/assets/nameplates"
W, H, S = 640, 192, 4
T, B, L, R = 50, 142, 76, 564
def c(h, a=255): return (int(h[1:3],16), int(h[3:5],16), int(h[5:7],16), a)

class Plate:
    def __init__(s, shape="pill", cut=22):
        s.im = Image.new("RGBA", (W*S, H*S)); s.shape, s.cut = shape, cut; s.mask = s.body(0)
    def outline(s, i):
        k = max(0, s.cut-i*.42)
        return [(L+i+k,T+i),(R-i-k,T+i),(R-i,T+i+k),(R-i,B-i-k),(R-i-k,B-i),(L+i+k,B-i),(L+i,B-i-k),(L+i,T+i+k)]
    def body(s, i):
        m = Image.new("L", (W*S, H*S)); d = ImageDraw.Draw(m)
        if s.shape == "pill": d.rounded_rectangle([(L+i)*S,(T+i)*S,(R-i)*S,(B-i)*S], max(1,(B-T)/2-i)*S, fill=255)
        elif s.shape == "round": d.rounded_rectangle([(L+i)*S,(T+i)*S,(R-i)*S,(B-i)*S], max(1,s.cut-i)*S, fill=255)
        else: d.polygon([(x*S,y*S) for x, y in s.outline(i)], fill=255)
        return m
    def shadow(s, col="#000000", a=110, blur=6, dy=4):
        m = ImageChops.offset(s.mask, 0, dy*S).filter(ImageFilter.GaussianBlur(blur*S)); s.over(col, m.point(lambda v: v*a//255))
    def over(s, col, mask): l = Image.new("RGBA", s.im.size, c(col)); l.putalpha(mask); s.im.alpha_composite(l)
    def grad(s, stops, inset=0):
        y = np.linspace(0, H, H*S); ys = [T+(B-T)*t for t, _ in stops]; a = np.stack([np.interp(y, ys, [c(h)[k] for _, h in stops]) for k in range(3)], 1)
        l = Image.fromarray(np.repeat(a[:,None], W*S, 1).astype(np.uint8), "RGB").convert("RGBA"); l.putalpha(s.body(inset)); s.im.alpha_composite(l)
    def layer(s, draw, inset=0, a=255, blur=0, clip=True):
        l = Image.new("RGBA", s.im.size); draw(Pen(ImageDraw.Draw(l)))
        if blur: l = l.filter(ImageFilter.GaussianBlur(blur*S))
        k = l.getchannel("A").point(lambda v: v*a//255); l.putalpha(ImageChops.multiply(k, s.body(inset)) if clip else k); s.im.alpha_composite(l)
    def edge(s, i, w, stops):
        ring = ImageChops.subtract(s.body(i), s.body(i+w))
        if isinstance(stops, str): s.over(stops, ring); return
        old = s.im; s.im = Image.new("RGBA", old.size); s.grad(stops, i); s.im.putalpha(ImageChops.multiply(s.im.getchannel("A"), ring)); old.alpha_composite(s.im); s.im = old
    def glow(s, col, blur, a): m = s.mask.filter(ImageFilter.GaussianBlur(blur*S)); s.over(col, m.point(lambda v: min(255, v*a//255)))
    def art(s, draw, outline="#1b1714", w=3.0):
        """Ornament with a dark contour so it reads at small sizes."""
        l = Image.new("RGBA", s.im.size); draw(Pen(ImageDraw.Draw(l))); m = l.getchannel("A")
        if w: s.over(outline, m.filter(ImageFilter.MaxFilter(int(w*S)*2//2*2+1)).filter(ImageFilter.GaussianBlur(1)))
        s.im.alpha_composite(l)
    def save(s, name): OUT.mkdir(parents=True, exist_ok=True); s.im.resize((W, H), Image.LANCZOS).save(OUT/f"{name}.png", optimize=True); print(name)

class Pen:
    def __init__(s, d): s.d = d
    def poly(s, p, col): s.d.polygon([(x*S, y*S) for x, y in p], fill=c(col) if isinstance(col, str) else col)
    def line(s, p, col, w): s.d.line([(x*S, y*S) for x, y in p], fill=c(col) if isinstance(col, str) else col, width=int(w*S), joint="curve"); [s.dot(x, y, w/2, col) for x, y in (p[0], p[-1])]
    def dot(s, x, y, r, col, ry=None): ry = ry or r; s.d.ellipse([(x-r)*S,(y-ry)*S,(x+r)*S,(y+ry)*S], fill=c(col) if isinstance(col, str) else col)
    def ring(s, x, y, r, w, col): s.d.ellipse([(x-r)*S,(y-r)*S,(x+r)*S,(y+r)*S], outline=c(col), width=int(w*S))
    def arc(s, x, y, r, a, b, w, col): s.line([(x+r*math.cos(t), y+r*math.sin(t)) for t in np.linspace(math.radians(a), math.radians(b), 24)], col, w)
def star(x, y, r, inner=.42, n=5, a=-90): return [(x+(r if k%2 == 0 else r*inner)*math.cos(math.radians(a+180*k/n)), y+(r if k%2 == 0 else r*inner)*math.sin(math.radians(a+180*k/n))) for k in range(2*n)]
def every(step, off=0): return np.arange(224-step*12+off, W+step, step)        # aligned with the repeating middle: step must divide 192
IX, JX, CY = 112, 528, 96

def neon():
    p = Plate(); p.glow("#ff3fb4", 13, 190); p.glow("#28d8ff", 5, 90); p.grad([(0,"#1c1230"),(1,"#0d0a1c")])
    def grid(d):
        for x in every(24): d.line([(x-16,146),(x+4,108)], "#3b2a72", 1.4)
        for y in (112,122,134): d.line([(60,y),(580,y)], "#3b2a72", 1.4)
    p.layer(grid); p.edge(2,5,"#ff4fbb"); p.edge(3.6,1.8,"#ffe3f5"); p.layer(lambda d: d.line([(110,60),(530,60)], "#35e0ff", 2.4), 9, 220)
    bolt = lambda x, k=1: [(x+dx*k, CY+dy*k) for dx, dy in ((8,-52),(-28,8),(-4,8),(-12,52),(30,-12),(4,-12),(20,-52))]
    for x, k in ((IX-4,1),(JX+4,.8)): p.layer(lambda d: d.poly(bolt(x, k*1.12), "#2ce6ff"), blur=7, a=230, clip=False); p.art(lambda d: d.poly(bolt(x,k), "#d8fbff"), "#0aa7d6", 3)
    p.save("neon")

def royal_gold():
    p = Plate("cut", 26); p.shadow(); p.grad([(0,"#7a1f3a"),(.5,"#5a1230"),(1,"#3d0a22")])
    def damask(d):
        for x in every(48):
            for y, o in ((74,0),(96,24),(118,0)): d.poly([(x+o,y-9),(x+o+7,y),(x+o,y+9),(x+o-7,y)], "#8d2c4b"); d.dot(x+o,y,2.4,"#b5506e")
    p.layer(damask, 10, 170); gold = [(0,"#fff3b8"),(.35,"#f0c24a"),(.55,"#b87d1d"),(.8,"#f3cd62"),(1,"#8f5d12")]; p.edge(0,9,gold); p.edge(9,1.6,"#4a2708"); p.edge(12.5,1.6,"#f4d57c")
    for y in (T+4.5,B-4.5): p.layer(lambda d: [d.dot(x,y,2.6,"#fff6cf") for x in every(24)])
    def crown(d):
        x = IX-2; d.poly([(x-40,122),(x-48,66),(x-22,90),(x,48),(x+22,90),(x+48,66),(x+40,122)], "#f2c64f"); d.poly([(x-40,122),(x-42,108),(x+42,108),(x+40,122)], "#c98d24"); d.poly([(x-8,88),(x,68),(x+8,88),(x,104)], "#d8345a"); d.poly([(x-3,86),(x,74),(x+2,86)], "#ff9fb4")
        for a, b in ((-48,64),(0,45),(48,64)): d.dot(x+a,b,7,"#ffe88f")
        for a in (-24,24): d.dot(x+a,115,4.5,"#49a7e8")
    def gem(d): x = JX+4; d.poly([(x-24,82),(x-13,68),(x+13,68),(x+24,82),(x,122)], "#d8345a"); d.poly([(x-24,82),(x-8,82),(x,122)], "#a81f42"); d.poly([(x-8,82),(x+8,82),(x,122)], "#ee6484"); d.poly([(x-13,68),(x+13,68),(x+8,82),(x-8,82)], "#ffb3c5")
    p.art(crown, "#3f2206"); p.art(gem, "#f3cd62", 4); p.save("royal_gold")

def vip():
    p = Plate(); p.shadow(); p.grad([(0,"#ff7fc4"),(.5,"#e0379b"),(1,"#a81c74")])
    p.layer(lambda d: [d.poly([(x,40),(x+14,40),(x-22,150),(x-36,150)], "#ffffff") for x in every(48)], 6, 26); p.edge(0,5,"#ffffff"); p.edge(5,2,"#8b1660")
    p.layer(lambda d: [d.poly(star(x+o,y,r,.22,4), "#ffffff") for x in every(96) for o, y, r in ((20,70,7),(64,124,5),(84,82,4))], 7, 210)
    def gem(x, k):
        q = lambda *v: [(x+a*k, CY+b*k) for a, b in v]
        def f(d): d.poly(q((-46,-14),(-24,-42),(24,-42),(46,-14),(0,46)), "#ffd0ec"); d.poly(q((-46,-14),(-17,-14),(0,46)), "#ff9fd6"); d.poly(q((-17,-14),(17,-14),(0,46)), "#ffe7f6"); d.poly(q((17,-14),(46,-14),(0,46)), "#f477bf"); d.poly(q((-24,-42),(-17,-14),(-46,-14)), "#ffe7f6"); d.poly(q((-24,-42),(0,-42),(-17,-14)), "#ffb9e2"); d.poly(q((24,-42),(0,-42),(17,-14)), "#ffffff")
        return f
    p.art(gem(IX,1), "#6d0f4b"); p.art(gem(JX+4,.62), "#6d0f4b"); p.save("vip")

def moderator():
    p = Plate("round", 18); p.shadow(); p.grad([(0,"#3fbf6b"),(.5,"#1f8a49"),(1,"#125c31")])
    p.layer(lambda d: [d.line([(x,40),(x+24,96),(x,152)], "#58d884", 5) for x in every(24)], 7, 60); p.edge(0,6,[(0,"#e9fff0"),(.5,"#9fe3b7"),(1,"#5fb981")]); p.edge(6,2,"#0c3d20")
    def shield(d):                                                          # a sword on a green badge
        x, y, r = IX, 95, 47; k = 12; corner = lambda s: [(x+sx*(s-k)+k*math.cos(math.radians(t)), y+sy*(s-k)+k*math.sin(math.radians(t))) for sx, sy, t0 in ((1,1,0),(-1,1,90),(-1,-1,180),(1,-1,270)) for t in range(t0, t0+91, 15)]
        d.poly(corner(r), "#eafff1"); d.poly(corner(r-5), "#0fae3f")
        q = lambda u, v: (x+(u+v)*.7071, y+(-u+v)*.7071)                    # u runs along the blade, up and to the right
        d.poly([q(*c) for c in ((-13,-8.5),(32,-8.5),(46,0),(32,8.5),(-13,8.5))], "#ffffff"); d.poly([q(*c) for c in ((-13,1),(33,1),(46,0),(32,8.5),(-13,8.5))], "#d3f5de")
        d.poly([q(*c) for c in ((-22,-22),(-13,-22),(-13,22),(-22,22))], "#ffffff"); d.poly([q(*c) for c in ((-42,-5.5),(-22,-5.5),(-22,5.5),(-42,5.5))], "#ffffff"); d.poly([q(*c) for c in ((-47,-9),(-38,-9),(-38,9),(-47,9))], "#ffffff")
    def key(d): d.poly(star(JX+6,CY,24,.5,5), "#eafff1")
    p.art(shield, "#0b3a1e"); p.art(key, "#0b3a1e"); p.save("moderator")

def broadcaster():
    p = Plate("round", 18); p.shadow(); p.grad([(0,"#ff5c5c"),(.5,"#e0252b"),(1,"#9c1119")])
    p.layer(lambda d: [d.line([(x,40),(x+24,96),(x,152)], "#ff8a86", 5) for x in every(24)], 7, 55); p.edge(0,6,[(0,"#fff1f0"),(.5,"#ffc4c1"),(1,"#e58682")]); p.edge(6,2,"#5c0d12")
    def badge(d):                                                           # a video camera on a red badge
        x, y, r = IX, 95, 47; k = 12; corner = lambda s: [(x+sx*(s-k)+k*math.cos(math.radians(t)), y+sy*(s-k)+k*math.sin(math.radians(t))) for sx, sy, t0 in ((1,1,0),(-1,1,90),(-1,-1,180),(1,-1,270)) for t in range(t0, t0+91, 15)]
        d.poly(corner(r), "#fff1f0"); d.poly(corner(r-5), "#e0252b"); q = lambda *v: [(x+a, y+b) for a, b in v]
        s = lambda x0, y0, x1, y1, c: [(cx+c*math.cos(math.radians(t)), cy+c*math.sin(math.radians(t))) for cx, cy, t0 in ((x1-c,y1-c,0),(x0+c,y1-c,90),(x0+c,y0+c,180),(x1-c,y0+c,270)) for t in range(t0, t0+91, 15)]
        d.poly(q(*s(-30,-20,10,20,6)), "#ffffff"); d.poly(q((13,-4),(31,-18),(31,18),(13,4)), "#ffffff"); d.poly(q(*s(-30,6,10,20,6)), "#ffdedc")
    def live(d): d.dot(JX+6, CY, 19, "#fff1f0"); d.dot(JX+6, CY, 11, "#e0252b")
    p.art(badge, "#4a090d"); p.art(live, "#4a090d"); p.save("broadcaster")

def first_timer():
    p = Plate(); p.shadow(); p.grad([(0,"#fffaf0"),(.6,"#fdeccb"),(1,"#f3d49c")])
    conf = (("#ef6f6c",10,66,20),("#4fb6c9",40,122,-30),("#f4b942",70,72,40),("#7bbf6a",96,126,10),("#b07cc6",124,64,-20),("#ef8f4f",152,120,35),("#4f8fd0",176,78,-10))
    def f(d):
        for b in every(192):
            for h, x, y, a in conf: a = math.radians(a); u, v = (7*math.cos(a), 7*math.sin(a)), (-3.2*math.sin(a), 3.2*math.cos(a)); d.poly([(b+x+u[0]+v[0],y+u[1]+v[1]),(b+x-u[0]+v[0],y-u[1]+v[1]),(b+x-u[0]-v[0],y-u[1]-v[1]),(b+x+u[0]-v[0],y+u[1]-v[1])], h)
    p.layer(f, 8, 235); p.edge(0,6,[(0,"#ffb257"),(1,"#e9743a")]); p.edge(6,2,"#ffffff")
    def hatch(d):
        x = IX; d.dot(x,82,29,"#8d6b52",30); d.dot(x,88,23,"#f0cdb0",22); [d.line([(x+a,56),(x+a*1.9,40)], "#8d6b52", 5) for a in (-7,0,7)]
        for s in (-1,1): d.dot(x+s*11,82,6.4,"#1d1816"); d.dot(x+s*11+2,79.5,2.2,"#ffffff")
        d.poly([(x-10,92),(x+10,92),(x,103)], "#ee9a3a")
        z = [(x-41,100),(x-28,112),(x-16,99),(x-3,113),(x+10,99),(x+24,112),(x+41,100)]; d.poly(z+[(x+42*math.cos(t), 104+42*math.sin(t)) for t in np.linspace(0, math.pi, 24)], "#fff6e2"); [d.dot(x+a,b,3.5,"#e8cfa2") for a, b in ((-20,125),(8,130),(24,122))]
    def spark(d): d.poly(star(JX+4,CY,28,.36,4), "#ffb23f"); d.poly(star(JX+26,74,11,.36,4), "#ffd27a")
    p.art(hatch, "#5b3a22"); p.art(spark, "#a34d17"); p.save("first_timer")

# ---- raids
def raid_pirate():
    p = Plate("round", 14); p.shadow(); p.grad([(0,"#2b3f63"),(1,"#141f36")])
    p.layer(lambda d: [d.arc(x+12,y,12,200,340,2.2,"#5d7eb5") for x in every(24) for y in (84,106,128)], 9, 90)
    p.edge(0,10,"#d8b26a"); p.layer(lambda d: [d.line([(x,y-6),(x+8,y+6)], "#8c6630", 2.4) for x in every(12) for y in (T+5,B-5)]); p.edge(10,2,"#0c1322")
    def wheel(d):
        for k in range(8): a = k*math.pi/4; d.line([(IX,CY),(IX+50*math.cos(a),CY+50*math.sin(a))], "#b57b3c", 7)
        d.ring(IX,CY,36,9,"#d39a54"); d.dot(IX,CY,12,"#f0c876"); d.dot(IX,CY,5,"#7a4b1f")
    def skull(d): x = JX+2; d.line([(x-24,116),(x+24,76)], "#efe7d6", 6); d.line([(x+24,116),(x-24,76)], "#efe7d6", 6); d.dot(x,88,21,"#fffaf0",20); d.poly([(x-11,100),(x+11,100),(x+9,114),(x-9,114)], "#fffaf0"); [d.dot(x+s*8,89,5.5,"#1b2036") for s in (-1,1)]
    p.art(wheel); p.art(skull, "#0c1322"); p.save("raid_pirate")

def raid_viking():
    p = Plate("cut", 14); p.shadow(); p.grad([(0,"#a2713f"),(1,"#6b4423")])
    p.layer(lambda d: [d.line([(60,y),(580,y)], "#4d2f16", 2.4) for y in (72,96,120)]+[d.line([(x+o,y),(x+o+34,y)], "#8a5c31", 2) for x in every(96) for o, y in ((8,62),(56,84),(24,108),(66,131))], 7, 210)
    p.edge(0,8,[(0,"#e4ebef"),(.5,"#98a5ae"),(1,"#59656e")]); p.edge(8,2,"#2f1d0e"); p.layer(lambda d: [d.dot(x,y,2.6,"#f4f8fa") for x in every(32) for y in (T+4,B-4)])
    def shield(d):
        d.dot(IX,CY,50,"#8c98a1"); d.dot(IX,CY,43,"#c8453a")
        for k in (0,2): d.poly([(IX,CY)]+[(IX+43*math.cos(t),CY+43*math.sin(t)) for t in np.linspace(k*math.pi/2,(k+1)*math.pi/2,14)], "#f3e6cb")
        d.dot(IX,CY,14,"#dfe6ea"); d.dot(IX-3,CY-3,6,"#ffffff"); [d.dot(IX+46.5*math.cos(a),CY+46.5*math.sin(a),2.8,"#e9eff2") for a in np.arange(8)*math.pi/4]
    def axe(d): x = JX+2; d.line([(x-15,126),(x+14,66)], "#d9a566", 7); d.poly([(x+7,64),(x+20,72),(x+10,92),(x-24,92),(x-30,62),(x-10,72)], "#e3eaee"); d.poly([(x-24,92),(x-30,62),(x-22,68),(x-18,88)], "#ffffff")
    p.art(shield, "#2f1d0e"); p.art(axe, "#2f1d0e"); p.save("raid_viking")

def raid_ufo():
    p = Plate(); p.glow("#7dff7a", 10, 110); p.grad([(0,"#1b1540"),(.6,"#3a2370"),(1,"#5b2d86")])
    p.layer(lambda d: [d.dot(x+a,y,r,"#ffffff") for x in every(192) for a, y, r in ((12,66,1.8),(34,118,2.4),(58,82,1.6),(81,130,1.8),(103,70,2.4),(124,108,1.6),(146,64,1.8),(163,124,2.4),(182,92,1.6))], 6, 230); p.edge(0,5,"#93ff7e"); p.edge(5,2,"#1b1540")
    p.layer(lambda d: d.poly([(IX-14,104),(IX+14,104),(IX+40,150),(IX-40,150)], "#d3ff9c"), a=130, clip=False)
    def ufo(d): x = IX; d.dot(x,80,23,"#8fe9ff",24); d.dot(x-7,72,6,"#e8fcff"); d.dot(x,83,9,"#5ccf57",12); d.dot(x-3.5,81,2.2,"#10240f"); d.dot(x+3.5,81,2.2,"#10240f"); d.dot(x,98,50,"#c9ced8",15); d.dot(x,94,40,"#e8ecf2",9); [d.dot(x+a,102,4.4,h) for a, h in ((-34,"#ff6b6b"),(-12,"#ffd45c"),(12,"#6bdcff"),(34,"#ff6b6b"))]
    def planet(d): x = JX+2; d.dot(x,CY,21,"#ff9d5c"); d.dot(x-6,90,7,"#ffc18f"); d.poly([(x-38,108),(x-34,112),(x+38,86),(x+36,80)], "#ffe1a8")
    p.art(ufo, "#140f30"); p.art(planet, "#140f30"); p.save("raid_ufo")

def raid_dragon():
    p = Plate("cut", 30); p.shadow(); p.grad([(0,"#d9482f"),(.5,"#a02320"),(1,"#5e1018")])
    def scales(d):
        for r, y in enumerate((140,122,104,86,68,50)):
            for x in every(24): d.dot(x+(12 if r%2 else 0), y, 13, "#6d141b"); d.dot(x+(12 if r%2 else 0), y-2, 11.4, "#bf3429")
    p.layer(scales, 7, 170); p.edge(0,7,[(0,"#ffe08a"),(.5,"#f08a2c"),(1,"#a3401a")]); p.edge(7,2,"#38090d")
    def flame(x, k):
        q = lambda s: [(x+a*k*s, 104+(b-8)*k*s) for a, b in ((0,-62),(16,-34),(28,-46),(38,-4),(32,30),(0,48),(-32,30),(-38,-6),(-24,-26),(-14,-14))]
        return lambda d: (d.poly(q(1),"#ff7a22"), d.poly([(a, b+7*k) for a, b in q(.68)],"#ffc13a"), d.poly([(a, b+14*k) for a, b in q(.36)],"#fff3b8"))
    p.art(flame(IX,.98), "#38090d"); p.art(flame(JX+2,.6), "#38090d"); p.save("raid_dragon")

def raid_storm():
    p = Plate("cut", 18); p.shadow(); p.grad([(0,"#566b86"),(.6,"#33445c"),(1,"#1f2b3d")])
    p.layer(lambda d: [d.line([(x+o,y),(x+o-7,y+17)], "#a9c6e4", 2.2) for x in every(48) for o, y in ((4,58),(22,84),(40,64),(12,112),(32,118))], 6, 170); p.edge(0,5,[(0,"#ffffff"),(1,"#8fb0cf")]); p.edge(5,2,"#141c29")
    def cloud(d): x = IX; [d.dot(x+a,b,r,"#e6eef6") for a, b, r in ((-26,82,22),(2,68,28),(28,82,21))]; d.poly([(x-28,84),(x+30,84),(x+30,103),(x-28,103)], "#e6eef6"); d.poly([(x+6,92),(x-20,126),(x-3,126),(x-12,154),(x+24,116),(x+6,116),(x+18,92)], "#ffd83d")
    def bolt(d): x = JX+2; d.poly([(x+8,60),(x-18,100),(x-2,100),(x-8,132),(x+20,90),(x+4,90),(x+16,60)], "#ffd83d")
    p.art(cloud, "#141c29"); p.art(bolt, "#141c29"); p.save("raid_storm")

def raid_stampede():
    p = Plate("round", 26); p.shadow(); p.grad([(0,"#e9c186"),(.6,"#d19a56"),(1,"#a86d33")])
    def tracks(d):
        for x in every(64):
            for o, y in ((8,78),(40,114)): d.dot(x+o,y,7,"#7a4c22",3.6); d.dot(x+o+11,y-2,6.5,"#7a4c22",2.8); d.dot(x+o+7,y+6,4,"#7a4c22",2.2)
    p.layer(tracks, 7, 120); p.edge(0,7,"#6f4220"); p.edge(7,2,"#f8e2ba"); p.layer(lambda d: [d.line([(x,y),(x+9,y)], "#f0cf98", 2) for x in every(16) for y in (T+3.6,B-3.6)])
    def bird(d):
        x = IX; [d.dot(x+a,b,r,"#f3dcb4") for a, b, r in ((-44,128,12),(-26,134,10),(46,130,9))]
        d.line([(x-2,104),(x-22,120),(x-36,112)], "#e8a08e", 6); d.line([(x+4,104),(x+24,118),(x+18,138)], "#e8a08e", 6); d.line([(x+18,88),(x+30,70),(x+28,52)], "#e8a08e", 9); d.dot(x-2,90,29,"#2b2623",20); [d.poly([(x-24,82+a),(x-52,74+a*1.6),(x-26,94+a)], "#fff6e6") for a in (-6,2,10)]
        d.dot(x+30,50,9,"#e8a08e"); d.poly([(x+36,46),(x+54,52),(x+36,56)], "#f0b04a"); d.dot(x+32,48,2.8,"#1b1714")
    def dust(d): [d.dot(JX+a,b,r,h) for a, b, r, h in ((-10,104,15,"#f3dcb4"),(10,96,18,"#fbeccd"),(24,110,12,"#f3dcb4"))]
    p.art(bird, "#4f2e14", 2.4); p.art(dust, "#8a5a2c"); p.save("raid_stampede")

def raid_ninja():
    p = Plate("cut", 40); p.shadow(); p.grad([(0,"#2f3038"),(1,"#121216")])
    p.layer(lambda d: [d.poly([(x,40),(x+7,40),(x-37,150),(x-44,150)], "#c22a35") for x in every(64)], 7, 120); p.edge(0,5,"#d93441"); p.edge(5,2.4,"#0a0a0c")
    def shur(x, r):
        def f(d):
            for k in range(4): a = k*math.pi/2-.5; u = lambda t, q: (x+q*math.cos(t), CY+q*math.sin(t)); d.poly([u(a,r),u(a+.95,r*.34),(x,CY),u(a-.35,r*.40)], "#e6eaef"); d.poly([u(a,r),(x,CY),u(a-.35,r*.40)], "#a9b2bd")
            d.dot(x,CY,r*.30,"#cfd6dd"); d.dot(x,CY,r*.14,"#17171b")
        return f
    p.art(shur(IX,52), "#0a0a0c"); p.art(shur(JX,32), "#0a0a0c"); p.save("raid_ninja")

def raid_knight():
    p = Plate("round", 6); p.shadow(); p.grad([(0,"#4668b8"),(1,"#263f7d")])
    p.layer(lambda d: [d.poly([(x,96),(x+24,72),(x+48,96),(x+24,120)], "#5b7fd0") for x in every(48)]+[d.poly(star(x+24,96,8,.35,4), "#f2d27a") for x in every(48)], 8, 120); p.edge(0,9,[(0,"#eef1f4"),(.5,"#aab3bd"),(1,"#6d7781")]); p.edge(9,2,"#1a2747")
    p.layer(lambda d: [d.poly([(x,y),(x+10,y),(x+10,y+4),(x,y+4)], "#707b87") for x in every(24) for y in (T+2.5,B-6.5)])
    def castle(d):
        x = IX; d.poly([(x-40,130),(x-40,72),(x+40,72),(x+40,130)], "#d5dbe1"); [d.poly([(x+a,72),(x+a,58),(x+a+14,58),(x+a+14,72)], "#d5dbe1") for a in (-42,-7,28)]; d.poly([(x-16,130),(x-16,100)]+[(x+16*math.cos(t),100+16*math.sin(t)) for t in np.linspace(math.pi,2*math.pi,12)]+[(x+16,130)], "#5a3c23")
        [d.line([(a,b),(a+13,b)], "#a3adb8", 2.4) for a, b in ((x-34,84),(x+14,82),(x-36,112),(x+22,108))]; d.line([(x,58),(x,34)], "#8b5e34", 4); d.poly([(x+2,34),(x+30,42),(x+2,51)], "#e0413f")
    def sword(d): x = JX+2; d.poly([(x-4,58),(x,50),(x+4,58),(x+5,108),(x-5,108)], "#f1f5f8"); d.line([(x-17,110),(x+17,110)], "#f0c24a", 7); d.line([(x,114),(x,130)], "#8b5e34", 7); d.dot(x,135,5.5,"#f0c24a")
    p.art(castle, "#1a2747"); p.art(sword, "#1a2747"); p.save("raid_knight")

def raid_ocean():
    p = Plate(); p.shadow(); p.grad([(0,"#5fd6dc"),(.5,"#1f9fb6"),(1,"#0f5f86")])
    def waves(d):
        for y, h, a in ((84,"#43c1cc",7),(103,"#2ba9bf",7),(122,"#1784a4",6)): d.poly([(x, y+a*math.sin(2*math.pi*(x-224)/48+(y%5))) for x in np.arange(60,582,3)]+[(582,150),(60,150)], h)
    p.layer(waves, 6, 200); p.layer(lambda d: [d.ring(x+o,y,r,1.6,"#e9fdff") for x in every(96) for o, y, r in ((14,70,5),(26,62,3),(70,116,4.5),(58,126,3))], 7, 220); p.edge(0,6,[(0,"#ffffff"),(1,"#f3d9a4")]); p.edge(6,2,"#0b4666")
    def octo(d):
        x = IX
        for a in (-34,-18,0,18,34): d.line([(x+a*.5,100),(x+a,118),(x+a*1.25+4,132),(x+a*1.35-3,140)], "#e2603f", 10)
        d.dot(x,82,34,"#f27a52",33); d.dot(x-12,66,9,"#ffb08f",6); [d.dot(x+s*12,88,8.5,"#ffffff") for s in (-1,1)]; [d.dot(x+s*12+1.5,89.5,4.6,"#1c1512") for s in (-1,1)]; d.arc(x,99,7,20,160,2.6,"#7a2817")
    def shell(d): x = JX+2; d.poly([(x,122)]+[(x+27*math.cos(t),92+25*math.sin(t)) for t in np.linspace(math.pi*1.02,math.pi*1.98,18)], "#ffe0c2"); [d.line([(x,118),(x+a,74+abs(a)*.35)], "#eea67c", 2.6) for a in (-19,-7,7,19)]
    p.art(octo, "#0b4666"); p.art(shell, "#0b4666"); p.save("raid_ocean")

def raid_slime():
    p = Plate("round", 34); p.shadow(); p.grad([(0,"#6a4d8f"),(1,"#3a2658")])
    p.layer(lambda d: [d.dot(x+o,y,r,"#8c6cb5") for x in every(96) for o, y, r in ((16,120,6),(48,108,4),(76,124,7),(88,100,3))], 7, 130)
    def drip(d):
        n = lambda x: 66+[0,6,20,30,14,2,10,24,36,18,4,0][int(((x-224)%96)//8)]
        P = [(x, n(x)) for x in np.arange(56,588,4)]; Q = [(P[i][0], (P[max(i-1,0)][1]+P[i][1]*2+P[min(i+1,len(P)-1)][1])/4) for i in range(len(P))]; d.poly([(56,40)]+Q+[(584,40)], "#8fe03f")
        [d.dot(x+o,y,r,"#dcff9b",r*.6) for x in every(96) for o, y, r in ((27,62,6),(66,64,8))]
    p.layer(drip, 0, 245); p.edge(0,6,"#4f9a1e"); p.edge(6,1.8,"#c8ff7a")
    def blob(d):
        x = IX; d.poly([(x+50*math.cos(t)*(1 if math.sin(t) > 0 else .92), 104+(28 if math.sin(t) > 0 else 54)*math.sin(t)) for t in np.linspace(0,2*math.pi,40)], "#8fe03f"); d.dot(x-20,72,9,"#e2ffae",6); [d.dot(x+s*15,96,11,"#ffffff") for s in (-1,1)]; [d.dot(x+s*15+2,97,5.5,"#20340d") for s in (-1,1)]; d.arc(x,108,13,15,165,4,"#2c5310")
    def drops(d): x = JX; [d.poly([(x+a,b-r*1.9)]+[(x+a+r*math.cos(t),b+r*math.sin(t)) for t in np.linspace(-.35,math.pi+.35,20)], "#8fe03f") for a, b, r in ((-8,108,15),(18,92,9))]; d.dot(x-13,106,4,"#e2ffae")
    p.art(blob, "#1f3a0a"); p.art(drops, "#1f3a0a"); p.save("raid_slime")

if __name__ == "__main__":
    for f in (neon, royal_gold, vip, broadcaster, moderator, first_timer, raid_pirate, raid_viking, raid_ufo, raid_dragon, raid_storm, raid_stampede, raid_ninja, raid_knight, raid_ocean, raid_slime): f()
