#!/usr/bin/env python3
"""Generate app.ico: a roster of three ticked rows on a dark rounded square
("every account ready"). Drawn on a 64-unit grid, 8x oversampled, then
reduced to each icon size.   python3 makeicon.py   (needs Pillow)"""
from PIL import Image, ImageDraw

TILE = (28, 28, 28, 255)      # #1c1c1c
TICK = (128, 204, 128, 255)   # #80cc80
BAR = (230, 230, 230, 255)    # #e6e6e6
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def render(size):
    k = 8
    n = size * k
    u = n / 64.0
    im = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([0, 0, n - 1, n - 1], radius=14 * u, fill=TILE)

    # Small sizes get heavier strokes so the ticks survive the reduction.
    w = (3.5 if size >= 40 else 4.4 if size >= 24 else 5.2) * u
    for row_y in (19, 32, 45):
        pts = [(12 * u, row_y * u), (16 * u, (row_y + 4) * u), (23 * u, (row_y - 4) * u)]
        d.line(pts, fill=TICK, width=int(round(w)), joint="curve")
        r = w / 2.0
        for (x, y) in pts:                      # round caps and joins
            d.ellipse([x - r, y - r, x + r, y + r], fill=TICK)
        h = (5.0 if size >= 40 else 6.0) * u
        d.rounded_rectangle([31 * u, row_y * u - h / 2, 52 * u, row_y * u + h / 2], radius=h / 2, fill=BAR)
    return im.resize((size, size), Image.LANCZOS)


if __name__ == "__main__":
    frames = [render(s) for s in SIZES]
    frames[-1].save("app.ico", format="ICO", sizes=[(s, s) for s in SIZES], append_images=frames[:-1])
    print("wrote app.ico", SIZES)
