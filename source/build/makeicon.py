#!/usr/bin/env python3
"""Generate app.ico - an arcane swirling portal in a gold-riveted ring
(WoW/fantasy vibe). Original art. Downscaled into a multi-size .ico."""
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
import math

S = 1024

def tile(top, bot, rad=0.22):
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    g = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    gd = ImageDraw.Draw(g)
    for y in range(S):
        t = y/(S-1)
        gd.line([(0, y), (S, y)], fill=(int(top[0]+(bot[0]-top[0])*t),
                int(top[1]+(bot[1]-top[1])*t), int(top[2]+(bot[2]-top[2])*t), 255))
    m = Image.new("L", (S, S), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, S, S], radius=int(S*rad), fill=255)
    img.paste(g, (0, 0), m)
    return img

def ramp(t, stops):
    r = np.zeros_like(t); g = np.zeros_like(t); b = np.zeros_like(t)
    for i in range(len(stops)-1):
        p0, c0 = stops[i]; p1, c1 = stops[i+1]
        m = (t >= p0) & (t <= p1)
        f = np.clip((t-p0)/max(1e-6, p1-p0), 0, 1)
        r = np.where(m, c0[0]+(c1[0]-c0[0])*f, r)
        g = np.where(m, c0[1]+(c1[1]-c0[1])*f, g)
        b = np.where(m, c0[2]+(c1[2]-c0[2])*f, b)
    return np.dstack([r, g, b]).astype(np.uint8)

def ring(img, cx, cy, R, width, c_out, c_in, notches=0):
    d = ImageDraw.Draw(img)
    for i in range(width):
        t = i/max(1, width-1)
        col = (int(c_out[0]+(c_in[0]-c_out[0])*t), int(c_out[1]+(c_in[1]-c_out[1])*t),
               int(c_out[2]+(c_in[2]-c_out[2])*t), 255)
        rr = R - i
        d.ellipse([cx-rr, cy-rr, cx+rr, cy+rr], outline=col, width=2)
    if notches:
        for k in range(notches):
            a = 2*math.pi*k/notches
            nx, ny = cx+(R-width//2)*math.cos(a), cy+(R-width//2)*math.sin(a)
            nr = int(S*0.02)
            d.ellipse([nx-nr, ny-nr, nx+nr, ny+nr], fill=(60, 40, 20, 255))

def build():
    img = tile((26, 30, 52), (10, 12, 28))
    cx = cy = S//2
    R = int(S*0.34)
    yy, xx = np.mgrid[0:S, 0:S]
    dx = xx-cx; dy = yy-cy
    r = np.sqrt(dx*dx+dy*dy) + 1
    theta = np.arctan2(dy, dx)
    swirl = 0.5 + 0.5*np.sin(3*theta + 7.0*np.log(r))
    radial = np.clip(1 - r/R, 0, 1)
    inten = np.clip(swirl*0.55 + radial*0.95, 0, 1)
    rgb = ramp(inten, [(0.0, (18, 32, 78)), (0.45, (38, 120, 220)),
                       (0.75, (90, 205, 255)), (1.0, (238, 255, 255))])
    disk = Image.fromarray(rgb, "RGB").convert("RGBA")
    mask = Image.fromarray((np.clip((R - r)/8, 0, 1)*255).astype(np.uint8), "L")
    portal = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    portal.paste(disk, (0, 0), mask)
    img.alpha_composite(portal.filter(ImageFilter.GaussianBlur(28)))  # glow
    img.alpha_composite(portal)
    d = ImageDraw.Draw(img)
    cr = int(S*0.05)
    for i in range(cr, 0, -1):
        a = int(200*(i/cr))
        d.ellipse([cx-i, cy-i, cx+i, cy+i], fill=(255, 255, 255, 255-a))
    ring(img, cx, cy, R+int(S*0.02), int(S*0.05), (150, 110, 60), (235, 195, 110), notches=8)
    return img

base = build()
sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
base.save("app.ico", format="ICO", sizes=sizes)
print("wrote app.ico", sizes)
