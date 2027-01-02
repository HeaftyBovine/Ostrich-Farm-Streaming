"""Turns the layers from --pictures-only=welcome into the pictures of the Welcome page.
Every layer was taken twice, in front of black and in front of white. The difference says how solid each point is.
Use: python3 tools/welcome.py FOLDER"""
import sys
import numpy as np
from PIL import Image
src, out = sys.argv[1], "game/assets/ui/welcome"
def load(n): return np.asarray(Image.open(f"{src}/layer-{n}.png").convert("RGB")).astype(np.float32) / 255
def cut(n):
    b, w = load(n + "-b"), load(n + "-w"); span = float(w.max()) - float(b[0].min()); a = np.clip(1 - (w - b).mean(2) / max(span, .01), 0, 1); a = np.clip((a - .09) / .82, 0, 1)
    rgb = np.where(a[..., None] > 0, b / np.maximum(a[..., None], .02), 0); rgb = np.clip(rgb, 0, 1)
    # The colour goes on a little under the transparent part, so that scaling leaves no dark rim.
    solid = a > .5
    for _ in range(6):
        n_ = np.zeros_like(rgb); c = np.zeros(a.shape, np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)): s = np.roll(solid, (dy, dx), (0, 1)); n_ += np.roll(rgb, (dy, dx), (0, 1)) * s[..., None]; c += s
        new = ~solid & (c > 0); rgb[new] = n_[new] / c[new][:, None]; solid |= new
    return Image.fromarray((np.dstack([rgb, a]) * 255 + .5).astype(np.uint8), "RGBA")
Image.open(f"{src}/layer-sky.png").convert("RGB").resize((960, 795), Image.LANCZOS).save(f"{out}-sky.webp", quality=92)
cut("land").save(f"{out}-land.webp", quality=88, alpha_quality=95)
front = cut("front"); front.save(f"{out}-front.webp", quality=88, alpha_quality=95)
cloud = cut("cloud"); box = cloud.getbbox(); cloud = cloud.crop(box); cloud.thumbnail((720, 720), Image.LANCZOS); cloud.save(f"{out}-cloud.webp", quality=90)
print("front", front.getbbox(), "cloud", cloud.size)
