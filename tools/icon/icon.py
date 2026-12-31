"""Draws the program icon: an ostrich looking over a farm at sunrise. Writes the SVGs, the PNG for windows and the .ico.
Small sizes get a simpler drawing, because fine lines turn to mud there. Needs rsvg-convert and Pillow."""
import io, subprocess, sys
from pathlib import Path
from PIL import Image
HERE = Path(__file__).parent; GAME = HERE.parent.parent / "game"

def svg(small):
    rays = "".join(f'<path d="M128 150 L{128+260*__import__("math").cos(a):.1f} {150+260*__import__("math").sin(a):.1f} L{128+260*__import__("math").cos(a+.13):.1f} {150+260*__import__("math").sin(a+.13):.1f}Z" fill="#ffe08a" opacity=".55"/>' for a in [3.14159+i*.2618 for i in range(13)])
    barn = "" if small else '''<g><path d="M22 150 L58 122 L94 150Z" fill="#6d2320"/><rect x="28" y="148" width="60" height="48" fill="#d8392f"/><path d="M22 151 L58 123 L94 151" fill="none" stroke="#fff3dc" stroke-width="6" stroke-linejoin="round" stroke-linecap="round"/><rect x="45" y="163" width="26" height="33" fill="#8d211b"/><path d="M45 163 L71 196 M71 163 L45 196" stroke="#fff3dc" stroke-width="3.5"/></g>'''
    lash = "" if small else '<path d="M141 73 l-7 -9 M149 69 l-3 -11 M158 69 l2 -11" stroke="#23181c" stroke-width="4.5" stroke-linecap="round"/>'
    fence = "" if small else '<g fill="#fff3dc"><rect x="0" y="214" width="256" height="9"/><rect x="0" y="232" width="256" height="9"/>' + "".join(f'<path d="M{x} 206 l8 -8 l8 8 V256 h-16Z"/>' for x in (14, 58, 182, 226)) + "</g>"
    k = "translate(120 132) scale(1.42) translate(-140 -100)" if small else "translate(0 0)"
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs><linearGradient id="s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#2fb5c9"/><stop offset=".45" stop-color="#ffb347"/><stop offset=".75" stop-color="#ff7a59"/></linearGradient><linearGradient id="n" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#ff9fa0"/><stop offset="1" stop-color="#e86f7c"/></linearGradient><clipPath id="r"><rect width="256" height="256" rx="56"/></clipPath></defs>
<g clip-path="url(#r)"><rect width="256" height="256" fill="url(#s)"/>{rays}<circle cx="128" cy="150" r="58" fill="#ffd84d"/><path d="M0 190 Q70 150 140 182 T256 168 V256 H0Z" fill="#7cc04b"/>{barn}<path d="M0 214 Q90 184 256 206 V256 H0Z" fill="#3f9a4a"/>{fence}
<g transform="{k}"><path d="M70 262 C66 214 96 186 140 188 C186 190 206 220 202 262Z" fill="#22202e"/><path d="M70 262 C58 244 62 222 80 208 C82 226 92 240 108 248Z M202 262 C214 244 212 222 194 208 C190 226 182 240 166 248Z" fill="#ffffff"/>
<path d="M112 206 C124 170 122 140 118 104 L156 104 C156 142 158 172 170 206 C152 220 130 220 112 206Z" fill="url(#n)"/><path d="M104 204 C122 192 160 192 178 204 C172 222 160 218 152 226 C146 218 136 218 130 226 C122 218 110 222 104 204Z" fill="#ffffff"/>
<path d="M112 62 C100 44 100 34 94 24 M122 54 C116 38 118 26 114 14 M134 50 C134 36 138 24 140 12" stroke="#22202e" stroke-width="{11 if small else 8}" stroke-linecap="round" fill="none"/>
<ellipse cx="134" cy="86" rx="38" ry="35" fill="url(#n)"/><path d="M152 76 C186 72 220 86 230 98 C222 106 190 112 154 106Z" fill="#ffa62b"/><path d="M158 94 C184 98 206 100 230 98 C220 108 190 114 154 107Z" fill="#e5771e"/>
<circle cx="144" cy="80" r="{17 if small else 15}" fill="#ffffff"/><circle cx="149" cy="81" r="{10 if small else 8.5}" fill="#23181c"/><circle cx="152" cy="77" r="3.2" fill="#ffffff"/>{lash}</g></g></svg>'''

def draw(small, size):
    out = subprocess.run(["rsvg-convert", "-w", str(size), "-h", str(size)], input=svg(small).encode(), stdout=subprocess.PIPE, check=True).stdout
    return Image.open(io.BytesIO(out)).convert("RGBA")

if __name__ == "__main__":
    (HERE / "icon.svg").write_text(svg(False)); (HERE / "icon-small.svg").write_text(svg(True))
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]; made = {n: draw(n <= 40, n * 4 if n <= 48 else n).resize((n, n), Image.LANCZOS) for n in sizes}
    made[256].save(GAME / "icon.ico", sizes=[(n, n) for n in sizes], append_images=[made[n] for n in sizes[:-1]]); made[256].save(GAME / "icon.png")
    sheet = Image.new("RGBA", (620, 280), "#dddddd"); x = 10
    for n in (256, 128, 64, 48, 32, 16): sheet.alpha_composite(made[n], (x, 12)); x += n + 10
    if len(sys.argv) > 1: sheet.save(sys.argv[1])
