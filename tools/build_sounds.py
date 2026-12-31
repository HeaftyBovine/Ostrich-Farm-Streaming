"""Makes the included alert sounds from scratch. Needs numpy and ffmpeg. Run: python3 tools/build_sounds.py"""
import os, subprocess, tempfile, wave
import numpy as np
R = 44100; OUT = os.path.join(os.path.dirname(__file__), "..", "game", "assets", "sounds"); rng = np.random.default_rng(7)
t_ = lambda s: np.arange(int(R*s))/R
def note(f, s, harm=(1,.5,.25,.12), decay=4., attack=.005, vib=0.):
    t = t_(s); ph = 2*np.pi*f*t+vib*np.sin(2*np.pi*5.5*t); x = sum(a*np.sin(ph*(i+1)) for i, a in enumerate(harm)); return x*np.exp(-decay*t)*np.minimum(1, t/attack)*np.minimum(1, (s-t)/.02)
def bell(f, s, d=3.): t = t_(s); return sum(a*np.sin(2*np.pi*f*m*t)*np.exp(-d*t*(.6+m*.35)) for m, a in ((1,1),(2.76,.45),(5.4,.22),(8.9,.1)))*np.minimum(1, t/.002)
def low(x, fc): # simple one-pole filter, twice
    a = np.exp(-2*np.pi*fc/R)
    for _ in range(2):
        y = np.empty_like(x); p = 0.
        for i, v in enumerate(x): p = (1-a)*v+a*p; y[i] = p
        x = y
    return x
def mix(length, *parts):
    o = np.zeros(int(R*length))
    for at, x, g in parts: i = int(at*R); n = min(len(x), len(o)-i); o[i:i+n] += x[:n]*g
    return o
def room(x, g=.28):
    o = np.concatenate([x, np.zeros(int(R*.5))]); d = o.copy()
    for ms, k in ((31,.7),(47,.55),(73,.42),(109,.3),(167,.2),(241,.13)): n = int(R*ms/1000); d[n:] += o[:-n]*k*g*2
    return d
N = lambda k: 440*2**((k-69)/12)
def brass(k, s): return note(N(k), s, (1,.8,.62,.45,.3,.2,.12), 1.1, .03, .06)
def thump(f, s): t = t_(s); return np.sin(2*np.pi*(f*t+30/18*(1-np.exp(-18*t))))*np.exp(-9*t)
def boom(k):  # the deep call of an ostrich: a long hum that swells
    t = t_(.55); return np.sin(2*np.pi*k*t*(1+.03*np.sin(6*t)))*np.sin(np.pi*np.clip(t/.55, 0, 1))**.7+.35*np.sin(4*np.pi*k*t)*np.sin(np.pi*t/.55)
S = {
 "chime": room(mix(1.6, (0, bell(N(79), 1.5), .6), (.13, bell(N(84), 1.4), .6))),
 "pling": room(mix(1.1, (0, note(N(83), .12, (1,.3), 3), .5), (.08, note(N(88), .9, (1,.35,.1), 5), .6))),
 "fanfare": room(mix(2.4, *[(at, brass(k, d), .2) for at, k, d in ((0,67,.16),(.16,67,.16),(.32,67,.16),(.48,72,.42),(.48,64,.42),(.92,71,.2),(1.1,74,.2),(1.3,76,1.1),(1.3,72,1.1),(1.3,67,1.1),(1.3,48,1.1))])),
 "sparkle": room(mix(2.0, *[(i*.07, bell(N(72+k), 1.0, 4), .33) for i, k in enumerate((0,4,7,12,16,19,24,28,31,36))]), .4),
 "drum roll": room(mix(2.7, *[(i*.045, low(rng.normal(size=int(R*.09)), 3500)*np.exp(-38*t_(.09)[:int(R*.09)]), .5+i*.035) for i in range(42)], (1.95, thump(62,.6), 1.6), (1.95, rng.normal(size=int(R*.7))*np.exp(-7*t_(.7)), .32))),
 "stampede": room(mix(3.2, *[(at, thump(f, .22), g) for at, f, g in [(max(0, i*.052+rng.uniform(-.02,.02)), rng.uniform(48,80), .30+.75*np.sin(np.pi*i/56)**1.3) for i in range(56)]], (.7, boom(118), .55), (1.35, boom(98), .6), (2.0, boom(112), .5))),
 "ostrich call": room(mix(2.0, (0, boom(105), .8), (.5, boom(112), .8), (.98, np.concatenate([boom(96)]), 1.))),
 "ufo": room((lambda t: np.sin(2*np.pi*(520*t)+16*np.sin(2*np.pi*3.2*t)*np.minimum(1, t))*np.sin(np.pi*np.clip(t/2.4,0,1))**.6*.5+.2*np.sin(2*np.pi*(780*t)+20*np.sin(2*np.pi*4.7*t))*np.sin(np.pi*t/2.4))(t_(2.4)), .4),
 "sad trombone": room(mix(2.9, *[(at, note(N(k), d, (1,.8,.6,.42,.28,.18), .7, .04, v), .26) for at, k, d, v in ((0,58,.42,0),(.46,57,.42,0),(.92,56,.42,0),(1.38,55,1.3,.5))])),
}
os.makedirs(OUT, exist_ok=True)
for name, x in S.items():
    x = x/np.max(np.abs(x))*.82; 
    # Equal loudness matters more than equal peaks.
    e = np.sort(np.abs(x))[int(len(x)*.9):].mean(); x = np.tanh(x*min(1.6, .42/e)); x = x/max(1, np.max(np.abs(x))/.89)
    with tempfile.NamedTemporaryFile(suffix=".wav") as f:
        with wave.open(f.name, "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((x*32767).astype("<i2").tobytes())
        out = os.path.join(OUT, name.replace(" ", "_")+".ogg"); subprocess.run(["ffmpeg","-y","-loglevel","error","-i",f.name,"-c:a","libvorbis","-q:a","4",out], check=True); print(name, round(len(x)/R,1), "s", os.path.getsize(out)//1024, "KB")
