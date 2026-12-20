"""Key the green-screen symbol atlas and slice it into transparent PNGs.

usage: python key_atlas.py <atlas.jpeg> <out_dir>

The atlas is a 4x3 grid on a bright green background. Plain chroma keying eats green
symbols (the flask liquid, the emerald), so most cells use colour unmixing against the
key colour, and the two green cells only remove green that is connected to the cell border.
"""
import sys
import numpy as np
from PIL import Image

NAMES = ["00_microscope", "01_flask", "02_potion", "03_tome",
         "04_ruby", "05_sapphire", "06_emerald", "07_amber",
         "08_wild", "09_scatter", "10_coin", "11_coin_cyan"]
GREEN_CELLS = {1, 6}   # flask, emerald


def unmix(c, k):
    """Alpha from how green a pixel is relative to the key, then recover the foreground colour."""
    kgr = k[1] - max(k[0], k[2])
    greenness = c[..., 1] - np.maximum(c[..., 0], c[..., 2])
    a = np.clip((kgr - greenness) / (kgr - 25), 0, 1)
    safe = np.maximum(a, 1e-3)[..., None]
    f = (c - (1 - a)[..., None] * k) / safe
    f = np.clip(f, 0, 255)
    semi = a < 0.999
    cap = np.maximum(f[..., 0], f[..., 2]) + 10
    f[..., 1] = np.where(semi, np.minimum(f[..., 1], cap), f[..., 1])
    return f, a


def border_fill(mask):
    """Pixels of mask connected to the image border (4-neighbour flood fill, numpy only)."""
    reach = np.zeros_like(mask)
    reach[0, :] = mask[0, :]; reach[-1, :] = mask[-1, :]
    reach[:, 0] = mask[:, 0]; reach[:, -1] = mask[:, -1]
    while True:
        grown = reach.copy()
        grown[1:, :] |= reach[:-1, :]; grown[:-1, :] |= reach[1:, :]
        grown[:, 1:] |= reach[:, :-1]; grown[:, :-1] |= reach[:, 1:]
        grown &= mask
        if (grown == reach).all():
            return reach
        reach = grown


def dilate(m, r):
    out = m.copy()
    for _ in range(r):
        g = out.copy()
        g[1:, :] |= out[:-1, :]; g[:-1, :] |= out[1:, :]
        g[:, 1:] |= out[:, :-1]; g[:, :-1] |= out[:, 1:]
        out = g
    return out


def green_cell(c):
    greenness = c[..., 1] - np.maximum(c[..., 0], c[..., 2])
    bg = border_fill(greenness > 90)
    a = np.where(bg, 0.0, 1.0)
    band = dilate(bg, 4) & ~bg   # soft 4 px edge just inside the removed background
    a = np.where(band, np.clip((170 - greenness) / 130, 0, 1), a)
    f = c.copy()
    edge = band & (a < 0.999)
    cap = np.maximum(f[..., 0], f[..., 2]) + 10
    f[..., 1] = np.where(edge, np.minimum(f[..., 1], cap), f[..., 1])
    return f, a


def main(src, out_dir):
    img = np.asarray(Image.open(src).convert("RGB")).astype(np.float64)
    h, w, _ = img.shape
    k = np.median(img[:20, :20].reshape(-1, 3), axis=0)
    cw, ch = w // 4, h // 3
    for i, name in enumerate(NAMES):
        r, col = divmod(i, 4)
        c = img[r * ch:(r + 1) * ch, col * cw:(col + 1) * cw]
        f, a = green_cell(c) if i in GREEN_CELLS else unmix(c, k)
        rgba = np.dstack([f, a * 255]).round().astype(np.uint8)
        im = Image.fromarray(rgba, "RGBA")
        box = im.getchannel("A").point(lambda v: 255 if v > 160 else 0).getbbox()
        if box:   # square around the solid part, with room for the soft glow (outside the cell is transparent)
            cx, cy = (box[0] + box[2]) / 2, (box[1] + box[3]) / 2
            half = max(box[2] - box[0], box[3] - box[1]) * 0.58
            im = im.crop((round(cx - half), round(cy - half), round(cx + half), round(cy + half)))
            im = im.resize((512, 512), Image.LANCZOS)
        im.save(f"{out_dir}/{name}.png")
        print(name, "key", k.astype(int), "box", box)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
