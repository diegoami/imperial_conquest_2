#!/usr/bin/env python3
"""Generate the browser-interface design mockups (SVG) for v0.13.0.

Everything here is authored: stylised coastlines drawn from public geography, invented
placement of units and events. The mockups are illustrative; they carry no original-game
art, data or screenshots.  Run:  python docs/design/web/make_mockups.py
"""
import heapq
import math
import os

OUT = os.path.dirname(os.path.abspath(__file__))
SERIF = "Georgia, 'Palatino Linotype', 'Book Antiqua', serif"
SANS = "'Segoe UI', Inter, Roboto, Helvetica, Arial, sans-serif"
TILES_PER_DEG = 7.27  # 400 tiles across 55 degrees of longitude

_uid = [0]


def uid(p="u"):
    _uid[0] += 1
    return f"{p}{_uid[0]}"


def esc(s):
    return str(s).replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def T(x, y, s, size=12, fill="#fff", anchor="start", weight="normal", font=SANS, halo=None,
      italic=False, ls=None, rot=None, op=None):
    a = f'x="{x:.1f}" y="{y:.1f}" font-size="{size}" fill="{fill}" text-anchor="{anchor}" font-family="{font}"'
    if weight != "normal":
        a += f' font-weight="{weight}"'
    if italic:
        a += ' font-style="italic"'
    if ls:
        a += f' letter-spacing="{ls}"'
    if op is not None:
        a += f' opacity="{op}"'
    if halo:
        a += f' stroke="{halo}" stroke-width="{max(2.5, size / 3):.1f}" stroke-linejoin="round" paint-order="stroke"'
    if rot is not None:
        a += f' transform="rotate({rot} {x:.1f} {y:.1f})"'
    return f"<text {a}>{esc(s)}</text>"


def R(x, y, w, h, fill="none", stroke=None, sw=1, rx=0, op=None, extra=""):
    a = f'x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" fill="{fill}"'
    if stroke:
        a += f' stroke="{stroke}" stroke-width="{sw}"'
    if rx:
        a += f' rx="{rx}"'
    if op is not None:
        a += f' opacity="{op}"'
    return f"<rect {a} {extra}/>"


def C(x, y, r, fill="none", stroke=None, sw=1, op=None, extra=""):
    a = f'cx="{x:.1f}" cy="{y:.1f}" r="{r}" fill="{fill}"'
    if stroke:
        a += f' stroke="{stroke}" stroke-width="{sw}"'
    if op is not None:
        a += f' opacity="{op}"'
    return f"<circle {a} {extra}/>"


def L(x1, y1, x2, y2, stroke, sw=1, dash=None, op=None):
    a = f'x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{stroke}" stroke-width="{sw}" stroke-linecap="round"'
    if dash:
        a += f' stroke-dasharray="{dash}"'
    if op is not None:
        a += f' opacity="{op}"'
    return f"<line {a}/>"


def poly_d(pts, close=True):
    d = "M" + " L".join(f"{x:.1f} {y:.1f}" for x, y in pts)
    return d + (" Z" if close else "")


def svg_doc(w, h, body, title, desc):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}" role="img" '
            f'aria-labelledby="t d"><title id="t">{esc(title)}</title><desc id="d">{esc(desc)}</desc>{body}</svg>\n')


# ---------------------------------------------------------------- geography (lon, lat)
LAND = [(-10, 47), (-1.5, 47), (-1.8, 43.4), (-9, 43.2), (-9.3, 39), (-9, 37), (-6.3, 36.8), (-5.6, 36), (-2, 36.7),
        (0, 38.7), (0.5, 40.5), (3, 42), (3.2, 43.2), (6, 43.1), (7.5, 43.8), (8.8, 44.3), (10, 44), (10.5, 43),
        (12, 42), (13, 41.2), (14.3, 40.8), (15.6, 40), (15.7, 39.5), (16.3, 38.7), (16.0, 38.0), (15.7, 37.9),
        (16.3, 38.0), (16.6, 38.5), (17.2, 39), (16.6, 39.7), (17, 40.45), (17.7, 40.2), (18.4, 39.85), (18.5, 40.3), (18, 40.65),
        (16.8, 41.1), (15.9, 41.9), (16.2, 41.9), (14, 42.5), (13.5, 43.6), (12.3, 44.3), (12.3, 45.2), (13.7, 45.6),
        (14.3, 45), (15.5, 44), (17, 43), (18.5, 42.3), (19.5, 41.8), (19.4, 40.5), (20, 39.7), (20.7, 38.8),
        (21.2, 37.9), (21.7, 36.8), (22.5, 36.4), (23.2, 36.5), (23, 37.5), (23.5, 38), (24, 37.7), (23.5, 38.4),
        (22.8, 39), (23, 40), (24, 40.5), (26, 40.8), (26.2, 40.2), (26.5, 40.4), (26.2, 39.4), (26.8, 38.4),
        (27.3, 37.2), (28.5, 36.7), (30.5, 36.3), (32, 36.2), (34, 36.5), (36, 36.6), (36, 35.5), (35.8, 34.5),
        (35.5, 33.5), (34.5, 31.5), (32.5, 31.1), (30, 31.3), (29, 30.9), (25.3, 31.6), (23, 32.5), (20, 32),
        (19, 30.3), (15.2, 32.2), (13.2, 32.9), (11, 33.5), (10, 34), (11, 37), (10, 37.3), (8.5, 36.9), (6, 36.9),
        (3, 36.8), (0, 35.8), (-2, 35.1), (-5.3, 35.8), (-6, 35), (-9.5, 32), (-10, 31), (-10, 10), (46, 10),
        (46, 47)]
ISLANDS = [
    [(8.2, 39.1), (9.6, 39.1), (9.8, 40.0), (9.7, 41.1), (9.0, 41.2), (8.2, 40.6)],              # Sardinia
    [(8.6, 41.4), (9.4, 41.4), (9.5, 42.6), (9.3, 43.0), (8.7, 42.5)],                          # Corsica
    [(12.4, 37.6), (12.5, 38.0), (13.4, 38.2), (14.5, 38.05), (15.45, 38.3), (15.65, 38.1), (15.2, 37.3),
     (15.1, 36.7), (14.4, 36.8), (13.3, 37.1), (12.7, 37.5)],                                   # Sicily
    [(23.5, 35.3), (24.8, 35.4), (26.3, 35.2), (25.0, 35.0), (23.6, 35.0)],                       # Crete
    [(32.3, 35.0), (33.6, 35.4), (34.5, 35.6), (34.0, 34.9), (32.9, 34.6)],                       # Cyprus
    [(2.3, 39.4), (3.4, 39.9), (4.3, 39.9), (3.2, 39.3)],                                       # Balearics
]
BLACK_SEA = [(27.7, 42), (28, 43), (29, 44.5), (30, 45.3), (33, 45.3), (34, 44.7), (38, 44.5), (41.5, 43),
             (41.5, 41.5), (38, 41), (35, 42), (31, 41.1), (27.5, 41.2)]
MOUNTAINS = [
    [(6.8, 44.1), (7.5, 45.5), (9.5, 46.3), (12, 46.5), (14, 46.2), (15.5, 45.8)],              # Alps
    [(8.9, 44.5), (10.5, 44.2), (11.8, 43.5), (12.8, 42.4), (13.7, 41.9), (14.8, 41.2), (15.9, 40.2),
     (16.3, 39.2), (16.1, 38.4)],                                                               # Apennines
    [(-1.6, 43.1), (0, 42.7), (3, 42.4)], [(-5, 34.5), (-1, 34.3), (3, 35.8), (7, 36), (10, 35.5)],
    [(27.5, 37.2), (31, 37.1), (34, 37.2), (36.5, 37.8)], [(20.5, 41), (21, 40), (21.5, 39), (22.3, 38.4)],
    [(13.9, 37.95), (14.8, 37.9)], [(15, 45), (17, 43.8), (19, 42.4)],
]

NATION = {
    "rome": ("Rome", "#c0392b"), "carthage": ("Carthage", "#9b6cc6"), "syracuse": ("Syracuse", "#1fa39a"),
    "mamertines": ("Mamertines", "#e67e22"), "epirus": ("Epirus", "#6aa84f"), "macedon": ("Macedon", "#3b78d8"),
    "aetolia": ("Aetolia", "#a8bf3a"), "athens": ("Athens", "#62b6de"), "sparta": ("Sparta", "#d9638f"),
    "pergamon": ("Pergamon", "#7e8f55"), "ptolemy": ("Ptolemaic Egypt", "#e2b230"),
    "seleucid": ("Seleucid kingdom", "#5663c4"), "illyria": ("Illyria", "#a0703f"), "rhodes": ("Rhodes", "#38c4c4"),
    "massalia": ("Massalia", "#ee7a96"), None: ("Independent", "#8a8a8a"),
}
OWN = {
    "rome": [(10, 44.4), (12.6, 44.4), (14, 42.8), (18.9, 40.5), (17.4, 38.9), (16.2, 37.9), (15.9, 38.5), (14, 40),
             (12, 41.2), (10.3, 43)],
    "carthage": [(6, 37.3), (11.5, 37.4), (14.5, 32.6), (11.5, 32.2), (6.5, 34.5)],
    "carthage2": [(12.2, 38.4), (13.9, 38.3), (13.6, 37.3), (12.2, 37.3)],
    "carthage3": [(8, 39), (9.9, 39), (9.9, 41.4), (8, 41.4)],
    "syracuse": [(13.8, 36.5), (13.9, 38.4), (15.25, 38.35), (15.4, 37.5), (16, 36.5)],
    "macedon": [(20.8, 41.3), (26.5, 41.9), (26.5, 40.2), (22.2, 39.6), (21.4, 40.3)],
    "epirus": [(19.5, 38.9), (21.2, 38.9), (21.3, 40.2), (20.2, 40.2)],
    "aetolia": [(21.2, 38.2), (22.9, 38.2), (22.9, 39.2), (21.2, 39.3)],
    "athens": [(23, 37.5), (24.1, 37.5), (24.1, 38.5), (23, 38.5)],
    "sparta": [(21.8, 36.4), (23.1, 36.4), (23.1, 37.5), (21.8, 37.5)],
    "illyria": [(17.5, 42.5), (19.9, 41.6), (19.6, 42.8), (18.5, 43.3)],
    "pergamon": [(26.3, 38.7), (28, 38.7), (28, 40.2), (26.3, 40.2)],
    "ptolemy": [(20.8, 33.4), (25, 32.6), (29, 31.6), (34.8, 31.4), (35.4, 33.2), (34.6, 28), (32.5, 24.5), (30, 25.5), (25, 28), (21, 30.5)],
    "seleucid": [(36, 37.2), (42, 38.5), (45, 35), (45, 28), (37.5, 30), (36.1, 33)],
    "massalia": [(4.6, 43.2), (6.2, 43.2), (6.2, 43.7), (4.6, 43.7)],
}
# name, lon, lat, tier (1 capital, 2 major, 3 minor), owner
CITIES = [
    ("Roma", 12.5, 41.9, 1, "rome"), ("Tarentum", 17.23, 40.47, 2, "rome"), ("Capua", 14.25, 41.1, 3, "rome"),
    ("Tarracina", 13.25, 41.28, 3, "rome"), ("Ariminum", 12.57, 44.06, 3, "rome"), ("Pisae", 10.4, 43.7, 3, "rome"),
    ("Brundisium", 17.94, 40.64, 3, "rome"), ("Rhegium", 15.65, 38.11, 2, "rome"),
    ("Genua", 8.93, 44.4, 3, None), ("Messana", 15.55, 38.19, 2, "mamertines"),
    ("Syracusae", 15.29, 37.07, 1, "syracuse"), ("Agrigentum", 13.58, 37.31, 2, "carthage"),
    ("Panormus", 13.36, 38.12, 2, "carthage"), ("Lilybaeum", 12.43, 37.8, 2, "carthage"),
    ("Carthago", 10.32, 36.85, 1, "carthage"), ("Caralis", 9.1, 39.2, 3, "carthage"),
    ("Massalia", 5.37, 43.3, 1, "massalia"), ("Athenae", 23.73, 37.98, 1, "athens"), ("Sparta", 22.43, 37.07, 1, "sparta"),
    ("Pella", 22.52, 40.76, 1, "macedon"), ("Passaron", 20.75, 39.55, 1, "epirus"), ("Thermon", 21.55, 38.57, 1, "aetolia"),
    ("Scodra", 19.5, 42.05, 1, "illyria"), ("Pergamon", 27.18, 39.12, 1, "pergamon"), ("Rhodos", 28.23, 36.44, 1, "rhodes"),
    ("Alexandria", 29.92, 31.2, 1, "ptolemy"), ("Memphis", 31.25, 29.85, 2, "ptolemy"), ("Cyrene", 21.86, 32.82, 3, "ptolemy"),
    ("Antiochia", 36.16, 36.2, 1, "seleucid"), ("Tyrus", 35.2, 33.27, 3, "ptolemy"),
]
SEAS = [("MARE TYRRHENUM", 12.0, 39.9, -12), ("MARE IONIUM", 18.6, 36.2, -8), ("MARE ADRIATICUM", 15.3, 43.2, 33),
        ("MARE AEGAEUM", 25.0, 38.3, 0), ("MARE LIBYCUM", 24.0, 33.9, 0), ("MARE HISPANUM", 1.5, 38.2, 0),
        ("MARE SARDUM", 6.2, 40.3, 0), ("FRETUM SICULUM", 17.0, 38.65, 0)]

THEMES = {
    "B": dict(sea="#14222b", shallow="#1b303b", land="#46493c", edge="#2c2f27", mount="#6a675b", text="#ece6d6",
              halo="#101a20", sea_text="#5d7d8d", panel="#1c242b", panel2="#232d35", line="#34424d", ptext="#e8e4d8",
              muted="#93a3ad", accent="#e0b45c", bar="#10181d", own_a=0.34, grid="#ffffff", grid_a=0.06,
              outside="#0c1317", ok="#7fd18a", bad="#e5675a"),
    "A": dict(sea="#bcd0cf", shallow="#cfe0da", land="#efe2bd", edge="#8a6d45", mount="#a98b5f", text="#2f2316",
              halo="#f5ecd0", sea_text="#5c7b80", panel="#f4ebd0", panel2="#ebdfba", line="#b79c6b", ptext="#2f2316",
              muted="#7b6747", accent="#9a2b1f", bar="#3a2a1e", own_a=0.36, grid="#6d5430", grid_a=0.10,
              outside="#a9b9b4", ok="#3f7d3a", bad="#a6271d"),
}


LABEL_SIDE = {"Messana": "left", "Rhegium": "right"}
NATION_LABELS = [("CARTHAGE", 8.6, 33.8, "carthage"), ("PTOLEMAIC EGYPT", 27.5, 26.8, "ptolemy"),
                 ("SELEUCID", 40.5, 32.5, "seleucid"), ("GREEK STATES", 21.5, 35.6, None)]


def mapgroup(th, x, y, w, h, lon0, lat0, s, *, owners=True, grid=False, tier=3, units=(), overlay=None,
             seas=True, mount_w=None, label_size=None, outline_world=False, label_names=None, nation_labels=False):
    """Draw the stylised Mediterranean in a clipped w*h box. Returns svg text."""
    t = THEMES[th]
    P = lambda lon, lat: ((lon - lon0) * s, (lat0 - lat) * s)
    pts = lambda pl: [P(*p) for p in pl]
    cid, land_id = uid("c"), uid("l")
    tile = s / TILES_PER_DEG
    out = [f'<g transform="translate({x},{y})"><clipPath id="{cid}"><rect width="{w}" height="{h}"/></clipPath>'
           f'<g clip-path="url(#{cid})">', R(0, 0, w, h, t["outside"])]
    # world frame: 400 x 220 tiles
    wx0, wy0 = P(-10, 47)
    wx1, wy1 = P(-10 + 400 / TILES_PER_DEG, 47 - 220 / TILES_PER_DEG)
    out.append(R(wx0, wy0, wx1 - wx0, wy1 - wy0, t["sea"]))
    black = poly_d(pts(BLACK_SEA))
    land_d = " ".join(poly_d(pts(p)) for p in [LAND] + ISLANDS)
    out.append(f'<clipPath id="{land_id}"><path d="{land_d}"/></clipPath>')
    shallow_w = max(6, min(26, s * 0.55))
    out.append(f'<path d="{land_d}" fill="none" stroke="{t["shallow"]}" stroke-width="{shallow_w:.1f}" stroke-linejoin="round"/>')
    out.append(f'<g clip-path="url(#{cid})"><path d="{land_d}" fill="{t["land"]}" stroke="{t["edge"]}" stroke-width="1"/>')
    out.append(f'<path d="{black}" fill="{t["sea"]}" stroke="{t["edge"]}" stroke-width="0.8"/></g>')
    mw = mount_w or max(2.2, s * 0.2)
    for m in MOUNTAINS:
        out.append(f'<path d="{poly_d(pts(m), False)}" fill="none" stroke="{t["mount"]}" stroke-width="{mw:.1f}" '
                   f'stroke-linecap="round" stroke-linejoin="round" opacity="0.55" clip-path="url(#{land_id})"/>')
    if owners:
        out.append(f'<g clip-path="url(#{land_id})">')
        for key, poly in OWN.items():
            nat = key.rstrip("0123456789")
            col = NATION[nat][1]
            out.append(f'<path d="{poly_d(pts(poly))}" fill="{col}" fill-opacity="{t["own_a"]}" stroke="{col}" '
                       f'stroke-width="{2 if s > 40 else 1.2}" stroke-opacity="0.9"/>')
        out.append("</g>")
    if grid and tile >= 9:
        gid = uid("g")
        gx = (P(-10, 47)[0]) % tile
        gy = (P(-10, 47)[1]) % tile
        out.append(f'<pattern id="{gid}" x="{gx:.2f}" y="{gy:.2f}" width="{tile:.2f}" height="{tile:.2f}" patternUnits="userSpaceOnUse">'
                   f'<path d="M{tile:.2f} 0 L0 0 L0 {tile:.2f}" fill="none" stroke="{t["grid"]}" stroke-opacity="{t["grid_a"] * 2}" stroke-width="1"/></pattern>')
        out.append(f'<rect width="{w}" height="{h}" fill="url(#{gid})" clip-path="url(#{land_id})"/>')
    if seas:
        for name, lon, lat, rot in SEAS:
            if name.startswith("FRETUM") and s < 150:
                continue
            if s < 14 and not name.startswith(("MARE TYRR", "MARE ION", "MARE AEG", "MARE LIB")):
                continue
            px, py = P(lon, lat)
            if 0 < px < w and 0 < py < h:
                out.append(T(px, py, name, max(9, min(15, s * 0.22)) if s < 150 else 14, t["sea_text"], "middle", font=SERIF,
                             italic=True, ls=3, rot=rot))
    if nation_labels:
        for txt, lon, lat, nat in NATION_LABELS:
            px, py = P(lon, lat)
            out.append(T(px, py, txt, 12, "#ffffff", "middle", "bold", SERIF, ls=3, halo=t["halo"], op=0.9))
    if overlay:
        out.append(overlay(P, land_id, tile))
    ls_ = label_size or (11 if s < 30 else 12 if s < 120 else 14)
    for name, lon, lat, tr, own in CITIES:
        if tr > tier:
            continue
        lab = label_names is None or name in label_names
        px, py = P(lon, lat)
        if not (-20 < px < w + 20 and -20 < py < h + 20):
            continue
        col = NATION[own][1]
        sz = {1: 9, 2: 7, 3: 5}[tr] + (1 if s > 100 else 0)
        if tr == 1:
            out.append(R(px - sz, py - sz, sz * 2, sz * 2, col, t["halo"], 2, 2))
            out.append(R(px - sz + 3, py - sz + 3, sz * 2 - 6, sz * 2 - 6, "none", "#fff", 1.2, 1, op=0.9))
        elif tr == 2:
            out.append(R(px - sz, py - sz, sz * 2, sz * 2, col, t["halo"], 2))
        else:
            out.append(C(px, py, sz, col, t["halo"], 2))
        if lab:
            side = LABEL_SIDE.get(name)
            fs, wt = ls_ + (1 if tr == 1 else 0), ("bold" if tr == 1 else "normal")
            if side == "left":
                out.append(T(px - sz - 4, py + 4, name, fs, t["text"], "end", wt, SERIF, halo=t["halo"]))
            elif side == "right":
                out.append(T(px + sz + 4, py + 4, name, fs, t["text"], "start", wt, SERIF, halo=t["halo"]))
            else:
                out.append(T(px, py + sz + ls_ + 1, name, fs, t["text"], "middle", wt, SERIF, halo=t["halo"]))
    for u in units:
        out.append(unit_svg(th, P, u))
    out.append("</g>")
    out.append(R(0, 0, w, h, "none", t["line"], 1))
    out.append("</g>")
    return "".join(out)


def unit_svg(th, P, u):
    """u = dict(kind, lon, lat, owner, n=1, sel=False, dx=0, dy=0, label=None)"""
    t = THEMES[th]
    x, y = P(u["lon"], u["lat"])
    x += u.get("dx", 0)
    y += u.get("dy", 0)
    col = NATION[u["owner"]][1]
    g = [f'<g transform="translate({x:.1f} {y:.1f})">']
    if u.get("sel"):
        g.append(C(0, -6, 17, "none", t["accent"], 2.5))
        g.append(C(0, -6, 21, "none", t["accent"], 1, op=0.5))
    if u["kind"] == "army":
        g.append(f'<line x1="0" y1="4" x2="0" y2="-20" stroke="{t["halo"]}" stroke-width="4.5" stroke-linecap="round"/>')
        g.append(f'<line x1="0" y1="4" x2="0" y2="-20" stroke="#ddd" stroke-width="1.8" stroke-linecap="round"/>')
        g.append(f'<path d="M0 -20 L14 -20 L11 -14 L14 -8 L0 -8 Z" fill="{col}" stroke="{t["halo"]}" stroke-width="1.8" stroke-linejoin="round"/>')
    else:
        g.append(f'<path d="M-9 -2 L9 -2 L5 5 L-5 5 Z" fill="{col}" stroke="{t["halo"]}" stroke-width="1.8" stroke-linejoin="round"/>')
        g.append(f'<path d="M0 -17 L0 -3 L8 -3 Z" fill="#f2efe4" stroke="{t["halo"]}" stroke-width="1.6" stroke-linejoin="round"/>')
    if u.get("n", 1) > 1:
        g.append(C(13, 7, 7.5, t["halo"], "#fff", 1))
        g.append(T(13, 10.3, u["n"], 9.5, "#fff", "middle", "bold"))
    if u.get("label"):
        g.append(T(0, 20, u["label"], 11, t["text"], "middle", font=SANS, weight="600", halo=t["halo"]))
    g.append("</g>")
    return "".join(g)


def pin(th, x, y, n, sel=False):
    t = THEMES[th]
    r = 12 if sel else 10
    s = [C(x, y, r + 7, "none", t["accent"], 2, op=0.55)] if sel else []
    s += [C(x, y, r, t["accent"] if sel else t["panel"], t["halo"], 2),
          T(x, y + 4.2, n, 12, t["halo"] if sel else t["ptext"], "middle", "bold")]
    return "".join(s)


def swatch_flag(x, y, col, th):
    t = THEMES[th]
    return (f'<path d="M{x} {y} h14 l-3 6 l3 6 h-14 Z" fill="{col}" stroke="{t["halo"]}" stroke-width="1.5"/>'
            f'<line x1="{x}" y1="{y - 2}" x2="{x}" y2="{y + 20}" stroke="#ddd" stroke-width="1.6"/>')


def button(x, y, w, h, label, th, primary=False, sub=None, rx=4, size=13, danger=False):
    t = THEMES[th]
    if primary:
        fill, tc, st = t["accent"], (t["halo"] if th == "B" else "#fbf3dc"), None
    else:
        fill, tc, st = t["panel2"], t["ptext"], t["line"]
    s = R(x, y, w, h, fill, st, 1, rx)
    s += T(x + w / 2, y + h / 2 + size * 0.35, label, size, tc, "middle", "bold" if primary else "600")
    if sub:
        s += T(x + w - 8, y + h / 2 + 4, sub, 10, tc, "end", op=0.75)
    return s


# ---------------------------------------------------------------- shared screens
W, H = 1440, 900


def minimap(th, x, y, view):
    """Whole-Mediterranean minimap, w=260; view = (lon0, lat0, lon1, lat1)."""
    t = THEMES[th]
    s = 260 / 55
    body = mapgroup(th, x, y, 260, 146, -10, 47, s, owners=True, tier=0, seas=False, mount_w=1.2)
    px0, py0 = x + (view[0] + 10) * s, y + (47 - view[1]) * s
    px1, py1 = x + (view[2] + 10) * s, y + (47 - view[3]) * s
    body += R(px0, py0, px1 - px0, py1 - py0, t["accent"], t["accent"], 1.6, op=0.18)
    body += R(px0, py0, px1 - px0, py1 - py0, "none", t["accent"], 1.8)
    body += R(x - 4, y - 4, 268, 154, "none", t["line"], 2, 3)
    return body


def zoom_cluster(th, x, y, level):
    t = THEMES[th]
    s = R(x, y, 40, 188, t["panel"], t["line"], 1, 6, op=0.96)
    for i, g in enumerate(["+", "−", "⌂", "◎"]):
        s += T(x + 20, y + 30 + i * 42, g, 20, t["ptext"], "middle", "bold")
        if i < 3:
            s += L(x + 6, y + 47 + i * 42, x + 34, y + 47 + i * 42, t["line"], 1)
    return s


def topbar_B(th, turn_txt, end_label, idle, report_dot=False):
    t = THEMES[th]
    s = R(0, 0, W, 48, t["bar"]) + L(0, 48, W, 48, t["line"], 1)
    s += T(18, 30, "OPEN IMPERIAL CONQUEST", 11, t["muted"], weight="bold", ls=2)
    s += T(236, 21, "Classical Mediterranean", 12, t["ptext"], weight="600")
    s += T(236, 38, "playing as Rome · seed 270", 10.5, t["muted"])
    s += R(412, 9, 1, 30, t["line"])
    s += T(430, 21, turn_txt[0], 13, t["ptext"], weight="bold", font=SERIF)
    s += T(430, 38, turn_txt[1], 10.5, t["muted"])
    s += R(580, 9, 1, 30, t["line"])
    for i, (k, v, d) in enumerate([("Treasury", "1,240", "+86"), ("Cities", "9", ""), ("Armies", "4", f"{idle} idle"), ("Fleets", "2", "")]):
        xx = 600 + i * 112
        s += T(xx, 21, k.upper(), 9.5, t["muted"], ls=1.2, weight="bold")
        s += T(xx, 39, v, 15, t["ptext"], weight="bold")
        if d:
            s += T(xx + 8 + len(v) * 9, 39, d, 11, t["ok"] if d.startswith("+") else t["accent"])
    s += button(1058, 8, 78, 32, "Report", th) + (C(1128, 12, 5, t["accent"]) if report_dot else "")
    s += button(1144, 8, 62, 32, "Save", th) + button(1214, 8, 44, 32, "☰", th)
    s += button(1268, 6, 160, 36, end_label, th, primary=True, sub="Enter", size=14)
    return s


def status_bar(th, text):
    t = THEMES[th]
    return R(0, 860, W, 40, t["bar"]) + L(0, 860, W, 860, t["line"], 1) + T(16, 885, text, 11.5, t["muted"])


KEYS = ("Click select · Right-click inspect · Drag pan · Wheel zoom · F fit · C centre on selection · "
        "Space next idle army · Enter confirm · Esc cancel · E end turn")


def dock_frame(th, title, kicker):
    t = THEMES[th]
    s = R(1100, 48, 340, 812, t["panel"]) + L(1100, 48, 1100, 860, t["line"], 1)
    s += T(1120, 80, kicker, 10.5, t["muted"], weight="bold", ls=1.5)
    s += T(1120, 108, title, 20, t["ptext"], weight="bold", font=SERIF)
    return s


def army_units(sel=False):
    return [
        dict(kind="army", lon=12.5, lat=41.9, owner="rome", n=1, sel=sel, dy=-4, dx=-2, label=None),
        dict(kind="fleet", lon=12.25, lat=41.62, owner="rome", dx=-14, dy=6),
        dict(kind="army", lon=15.65, lat=38.11, owner="rome", n=2, dx=10),
        dict(kind="army", lon=15.55, lat=38.19, owner="mamertines", dx=-12, dy=-4),
        dict(kind="army", lon=15.05, lat=37.25, owner="syracuse", n=3),
        dict(kind="fleet", lon=15.2, lat=37.0, owner="syracuse", dx=18, dy=12),
        dict(kind="fleet", lon=11.9, lat=37.6, owner="carthage", n=4),
        dict(kind="army", lon=13.6, lat=37.5, owner="carthage"),
    ]


def screen_B_orders():
    th = "B"
    t = THEMES[th]
    s, lon0, lat0 = 116, 10.2, 43.2
    path = [(12.5, 41.9), (12.7, 41.65), (12.95, 41.5), (13.25, 41.28)]
    path2 = [(13.25, 41.28), (13.8, 41.2), (14.25, 41.1)]

    def ov(P, land, tile):
        r = 8 * tile
        rx, ry = P(12.5, 41.9)
        o = f'<g clip-path="url(#{land})">'
        o += C(rx, ry, r, t["accent"], t["accent"], 2, extra='fill-opacity="0.20" stroke-dasharray="7 5"')
        o += C(rx, ry, r * 2, "none", t["accent"], 1.2, op=0.5, extra='stroke-dasharray="3 6"')
        o += "</g>"
        o += T(rx + r * 0.72, ry - r * 0.72, "8 moves", 11, t["accent"], weight="bold", halo=t["halo"])
        o += T(rx + r * 1.35, ry - r * 1.35, "turn 2", 10.5, t["accent"], halo=t["halo"], op=0.8)
        pp = [P(*p) for p in path]
        o += f'<path d="{poly_d(pp, False)}" fill="none" stroke="{t["halo"]}" stroke-width="7" stroke-linecap="round" stroke-linejoin="round"/>'
        o += f'<path d="{poly_d(pp, False)}" fill="none" stroke="#fff" stroke-width="3" stroke-dasharray="1 8" stroke-linecap="round" stroke-linejoin="round"/>'
        dx, dy = P(13.25, 41.28)
        o += C(dx, dy, 15, "none", "#fff", 2.5) + C(dx, dy, 5, "#fff")
        o += R(dx + 18, dy - 38, 168, 46, t["panel"], t["accent"], 1.5, 5, op=0.97)
        o += T(dx + 28, dy - 19, "Tarracina · 7 of 8 moves", 12, t["ptext"], weight="bold")
        o += T(dx + 28, dy - 3, "Arrives this turn · 1 move left", 11, t["ok"])
        return o

    units = army_units(sel=True)
    body = R(0, 0, W, H, t["bar"])
    body += mapgroup(th, 0, 48, 1100, 812, lon0, lat0, s, grid=True, tier=3, units=units, overlay=ov)
    body += R(16, 64, 232, 30, t["panel"], t["line"], 1, 5, op=0.96) + T(28, 84, "Turn 2 report · 4 events ▸", 12, t["ptext"])
    body += zoom_cluster(th, 1044, 64, 3)
    body += minimap(th, 20, 48 + 812 - 168, (lon0, lat0, lon0 + 1100 / s, lat0 - 812 / s))
    body += R(300, 48 + 812 - 40, 250, 26, t["panel"], t["line"], 1, 5, op=0.96)
    body += T(312, 48 + 812 - 22, "LOCAL · 16 px tile", 10.5, t["muted"], weight="bold", ls=1) + L(470, 48 + 812 - 24, 534, 48 + 812 - 24, t["ptext"], 2)
    body += T(502, 48 + 812 - 30, "4 tiles", 9, t["muted"], "middle")
    body += topbar_B(th, ("Turn 3 · 269 BC", "Spring · Rome to move"), "End turn", 2)
    body += status_bar(th, KEYS)
    d = dock_frame(th, "Army of Rome", "SELECTED ARMY")
    d += swatch_flag(1120, 122, NATION["rome"][1], th)
    d += T(1146, 134, "At Roma · 12 units · 12,400 troops", 12, t["muted"])
    d += R(1120, 156, 300, 54, t["panel2"], t["line"], 1, 6)
    d += T(1134, 178, "MOVES", 9.5, t["muted"], weight="bold", ls=1.2) + T(1134, 200, "8 / 8", 17, t["ptext"], weight="bold")
    for i in range(8):
        d += R(1226 + i * 22, 174, 17, 10, t["accent"] if i < 7 else t["line"], None, 0, 2, op=1 if i < 7 else 0.8)
    d += T(1226, 202, "7 would be used by the previewed move", 10.5, t["muted"])
    d += T(1120, 238, "DESTINATION", 10.5, t["muted"], weight="bold", ls=1.5)
    d += R(1120, 248, 300, 88, t["panel2"], t["accent"], 1.5, 6)
    d += T(1136, 272, "Tarracina", 16, t["ptext"], weight="bold", font=SERIF) + T(1136, 290, "Roman coastal city · plain · road", 11.5, t["muted"])
    d += T(1136, 312, "Cost 7 moves · arrives this turn", 12, t["ok"], weight="bold")
    d += button(1120, 350, 180, 38, "Move here", th, True, sub="Enter") + button(1308, 350, 112, 38, "Cancel", th, sub="Esc")
    d += T(1120, 420, "UNITS (12)", 10.5, t["muted"], weight="bold", ls=1.5)
    for i, (n, c) in enumerate([("Legionary infantry", 6), ("Allied infantry", 3), ("Cavalry", 2), ("Commander", 1)]):
        yy = 432 + i * 30
        d += R(1120, yy, 300, 26, t["panel2"], None, 0, 4) + T(1134, yy + 18, n, 12, t["ptext"]) + T(1406, yy + 18, str(c), 12, t["ptext"], "end", "bold")
    d += T(1120, 578, "OTHER ORDERS", 10.5, t["muted"], weight="bold", ls=1.5)
    for i, n in enumerate(["Hold position", "Split army…", "Merge / transfer units…", "Disband…"]):
        d += button(1120 + (i % 2) * 154, 590 + (i // 2) * 44, 146, 36, n, th, size=12)
    d += R(1120, 700, 300, 108, "none", t["line"], 1, 6, extra='stroke-dasharray="4 4"')
    d += T(1134, 722, "Before you commit", 11.5, t["ptext"], weight="bold")
    d += T(1134, 742, "Faint dashed ring: tiles reachable this turn.", 11, t["muted"])
    d += T(1134, 760, "Outer dotted ring: reachable next turn.", 11, t["muted"])
    d += T(1134, 778, "Hover previews, click commits, Esc cancels.", 11, t["muted"])
    return svg_doc(W, H, body + d, "Direction B War Room: local army orders",
                   "Dark chart direction with a docked context panel: army selected at Rome, reach rings and a previewed move to Tarracina.")


def screen_B_overview():
    th = "B"
    t = THEMES[th]
    s = 20
    body = R(0, 0, W, H, t["bar"])

    def ov(P, land, tile):
        o = ""
        x, y = P(12.5, 41.9)
        o += C(x, y - 6, 26, "none", t["accent"], 2.5, extra='stroke-dasharray="5 4"')
        o += T(x + 34, y - 28, "Your army (idle)", 11.5, t["accent"], weight="bold", halo=t["halo"])
        o += f'<path d="M{x+30} {y-24} L{x+10} {y-10}" stroke="{t["accent"]}" stroke-width="1.5"/>'
        # hot spots: stacked chips not icons
        for lon, lat, own, n, k in [(15.4, 37.9, "syracuse", 3, "army"), (11.5, 37.4, "carthage", 4, "fleet"), (28.7, 31.5, "ptolemy", 6, "fleet"),
                                    (23.0, 38.0, "athens", 2, "fleet"), (35.5, 35.5, "seleucid", 9, "army")]:
            px, py = P(lon, lat)
            col = NATION[own][1]
            o += R(px - 12, py - 9, 24, 18, col, t["halo"], 1.8, 4) + T(px, py + 4, n, 11, "#fff", "middle", "bold")
        return o

    units = [dict(kind="army", lon=12.5, lat=41.9, owner="rome", sel=False, dy=-4)]
    body += mapgroup(th, 0, 48 + 103, 1100, 606, -10, 47, s, grid=False, tier=1, units=units, overlay=ov, label_names={'Roma', 'Carthago', 'Syracusae', 'Alexandria', 'Antiochia', 'Massalia', 'Pella'}, nation_labels=True)
    body += R(0, 48, 1100, 103, "#0c1317") + R(0, 48 + 709, 1100, 103, "#0c1317")
    body += R(16, 64, 232, 30, t["panel"], t["line"], 1, 5, op=0.96) + T(28, 84, "Turn 2 report · 4 events ▸", 12, t["ptext"])
    body += zoom_cluster(th, 1044, 64, 1)
    body += T(300, 48 + 103 + 606 + 28, "Overview: nation names, a few capitals, force chips. Every other name appears as you zoom in.", 11.5, t["muted"], italic=True)
    body += topbar_B(th, ("Turn 3 · 269 BC", "Spring · Rome to move"), "End turn", 2)
    body += status_bar(th, KEYS)
    d = dock_frame(th, "Rome", "YOUR REALM")
    d += T(1120, 128, "9 cities · 4 armies · 2 fleets · treasury 1,240 (+86)", 12, t["muted"])
    d += T(1120, 166, "NEEDS YOUR ATTENTION", 10.5, t["muted"], weight="bold", ls=1.5)
    items = [("Army of Rome", "idle · 8 moves · at Roma", "Select"), ("Fleet at Ostia", "idle · 6 moves", "Select"),
             ("Capua", "nothing in production", "Open"), ("Mamertines ask for an alliance", "diplomacy · decide or ignore", "Review")]
    for i, (a, b, c) in enumerate(items):
        yy = 178 + i * 62
        d += R(1120, yy, 300, 54, t["panel2"], t["line"], 1, 6) + T(1134, yy + 22, a, 13, t["ptext"], weight="bold") + T(1134, yy + 40, b, 11, t["muted"])
        d += T(1402, yy + 32, c + " ›", 11.5, t["accent"], "end", "bold")
    d += T(1120, 452, "NATIONS", 10.5, t["muted"], weight="bold", ls=1.5)
    for i, (k, rel) in enumerate([("carthage", "peace"), ("syracuse", "peace"), ("mamertines", "no contact"), ("epirus", "peace"),
                                  ("macedon", "peace"), ("ptolemy", "no contact"), ("seleucid", "no contact")]):
        yy = 464 + i * 29
        d += R(1120, yy + 4, 12, 12, NATION[k][1], t["halo"], 1.5, 2) + T(1142, yy + 15, NATION[k][0], 12, t["ptext"]) + T(1410, yy + 15, rel, 11, t["muted"], "end")
    d += T(1120, 690, "Click any nation or city on the map to inspect it.", 11.5, t["muted"], italic=True)
    d += T(1120, 712, "Nothing here changes the game until you give an order.", 11.5, t["muted"], italic=True)
    d += R(1120, 740, 300, 96, "none", t["line"], 1, 6, extra='stroke-dasharray="4 4"')
    d += T(1134, 762, "Camera rule", 11.5, t["ptext"], weight="bold")
    d += T(1134, 782, "The map never moves by itself, except when you", 11, t["muted"]) + T(1134, 798, "ask (Space, C, a report link, or a minimap click).", 11, t["muted"])
    body += minimap(th, 20, 48 + 812 - 168, (-10, 47, 45, 16.7))
    return svg_doc(W, H, body + d, "Direction B War Room: whole-map overview",
                   "Whole Mediterranean at fit zoom: nation colours, capitals only, stacked chips for forces, a realm dock listing what needs attention.")


def screen_B_aftermath():
    th = "B"
    t = THEMES[th]
    s, lon0, lat0 = 70, 8.0, 44.0
    pins = [(15.55, 38.19, 1, 12, -14), (11.7, 37.6, 2, -6, -2), (15.55, 38.19, 3, 26, 8), (17.23, 40.47, 4, 0, 0)]

    def ov(P, land, tile):
        o = ""
        x, y = P(15.55, 38.19)
        o += C(x, y, 34, t["accent"], t["accent"], 2, extra='fill-opacity="0.12" stroke-dasharray="6 4"')
        for lon, lat, n, dx, dy in pins:
            px, py = P(lon, lat)
            o += pin(th, px + dx, py + dy, n, n == 1)
        return o

    units = [
        dict(kind="army", lon=15.65, lat=38.11, owner="rome", n=2, dx=18, dy=10),
        dict(kind="army", lon=15.55, lat=38.19, owner="mamertines", dx=-20, dy=-6),
        dict(kind="army", lon=15.2, lat=37.5, owner="syracuse", n=3, dx=-22, dy=10),
        dict(kind="fleet", lon=15.4, lat=37.7, owner="syracuse", dx=30, dy=0),
        dict(kind="fleet", lon=11.5, lat=37.4, owner="carthage", n=4),
        dict(kind="fleet", lon=12.25, lat=41.62, owner="rome", dx=-10),
        dict(kind="army", lon=12.5, lat=41.9, owner="rome", dy=-4),
    ]
    body = R(0, 0, W, H, t["bar"])
    body += mapgroup(th, 0, 48, 1100, 812, lon0, lat0, s, grid=False, tier=2, units=units, overlay=ov)
    body += zoom_cluster(th, 1044, 64, 2)
    body += R(16, 64, 340, 34, t["panel"], t["accent"], 1.5, 5, op=0.97) + T(28, 86, "Showing the Strait of Messina ▸ next event  N", 12, t["ptext"], weight="600")
    body += minimap(th, 20, 48 + 812 - 168, (lon0, lat0, lon0 + 1100 / s, lat0 - 812 / s))
    body += topbar_B(th, ("Turn 3 · 269 BC", "Spring · Rome to move"), "End turn", 2, report_dot=True)
    body += status_bar(th, "N / P next / previous event · Click a pin or a row to focus · Esc close the report (pins stay until you end the next turn) · " + "Space next idle army")
    d = dock_frame(th, "Turn 2 report", "WHAT HAPPENED · 269 BC")
    d += T(1120, 128, "6 events · 2 involve you · 3 minor events folded", 12, t["muted"])
    rows = [(1, "⚔", "Syracuse besieges Messana", "Mamertines hold; siege continues", True, "needs decision"),
            (2, "⚓", "Carthaginian fleet off Lilybaeum", "4 ships · 2 days' sail from Sicily", False, ""),
            (3, "✉", "Mamertines ask Rome for an alliance", "Diplomacy · no deadline", False, "needs decision"),
            (4, "⌂", "Tarentum: order restored", "garrison 1,100 · revenue +12", False, "")]
    for i, (n, ic, a, b, sel, tag) in enumerate(rows):
        yy = 144 + i * 66
        d += R(1120, yy, 300, 58, t["panel2"], t["accent"] if sel else t["line"], 2 if sel else 1, 6)
        d += C(1142, yy + 29, 12, t["accent"] if sel else t["panel"], t["halo"], 2) + T(1142, yy + 33, n, 12, t["halo"] if sel else t["ptext"], "middle", "bold")
        d += T(1164, yy + 24, ic + "  " + a, 12.5, t["ptext"], weight="bold") + T(1164, yy + 42, b, 11, t["muted"])
        if tag:
            d += R(1346, yy + 34, 68, 16, t["accent"], None, 0, 8, op=0.2) + T(1380, yy + 45.5, "decision", 9.5, t["accent"], "middle", "bold")
    d += T(1120, 424, "+ 3 minor events (Egyptian fleet drill, Epirote levy,", 11.5, t["muted"]) + T(1120, 440, "Athenian harvest) · expand", 11.5, t["muted"])
    d += R(1120, 462, 300, 250, t["panel2"], t["accent"], 1.5, 6)
    d += T(1136, 488, "1 · Syracuse besieges Messana", 14, t["ptext"], weight="bold", font=SERIF)
    d += T(1136, 510, "Syracusan army (≈6,800) is camped before Messana.", 11.5, t["muted"])
    d += T(1136, 526, "The Mamertine garrison (≈2,100) refused terms.", 11.5, t["muted"])
    d += T(1136, 550, "No battle was fought this turn. Next turn:", 11.5, t["ptext"], weight="600")
    d += T(1136, 566, "an assault is likely unless the city is relieved.", 11.5, t["ptext"])
    d += T(1136, 592, "Nearest force of yours: Rhegium (2 armies), 1 tile", 11.5, t["muted"]) + T(1136, 608, "across the strait; no fleet there.", 11.5, t["muted"])
    d += button(1136, 630, 130, 34, "Inspect Messana", th, True, size=12) + button(1274, 630, 130, 34, "Full report", th, size=12)
    d += button(1136, 674, 268, 30, "Open diplomacy: Mamertine offer", th, size=12)
    d += button(1120, 728, 300, 40, "Dismiss report · plan turn 3", th, size=13)
    d += T(1120, 796, "Report in the top bar reopens the last 10 turns.", 11, t["muted"], italic=True)
    return svg_doc(W, H, body + d, "Direction B War Room: turn aftermath",
                   "After End turn: map framed on the Strait of Messina with numbered event pins, a report dock listing events, one event expanded with actions.")


def screen_A_orders():
    th = "A"
    t = THEMES[th]
    s, lon0, lat0 = 116, 10.2, 43.2
    path = [(12.5, 41.9), (12.7, 41.65), (12.95, 41.5), (13.25, 41.28)]

    def ov(P, land, tile):
        r = 8 * tile
        rx, ry = P(12.5, 41.9)
        o = f'<g clip-path="url(#{land})">' + C(rx, ry, r, t["accent"], t["accent"], 2, extra='fill-opacity="0.16" stroke-dasharray="7 5"') + "</g>"
        o += T(rx + r * 0.7, ry - r * 0.7, "8 moves", 12, t["accent"], weight="bold", font=SERIF, italic=True, halo=t["halo"])
        pp = [P(*p) for p in path]
        o += f'<path d="{poly_d(pp, False)}" fill="none" stroke="{t["accent"]}" stroke-width="3.2" stroke-dasharray="2 7" stroke-linecap="round"/>'
        dx, dy = P(13.25, 41.28)
        o += C(dx, dy, 15, "none", t["accent"], 2.5) + T(dx + 22, dy - 12, "7 of 8 moves", 12.5, t["accent"], weight="bold", font=SERIF, italic=True, halo=t["halo"])
        return o

    body = mapgroup(th, 0, 0, W, H, lon0 - 0.6, lat0 + 0.2, s, grid=True, tier=3, units=army_units(True), overlay=ov)
    # wooden header plaque
    body += R(470, 0, 500, 50, t["bar"], "#1d140c", 2, 0) + T(720, 24, "TURN III · 269 BC", 16, "#f1e4c2", "middle", "bold", SERIF, ls=3)
    body += T(720, 42, "Spring · Rome to move · Treasury 1,240 (+86)", 11.5, "#d7c49b", "middle", font=SERIF, italic=True)
    # orders card
    body += R(1020, 70, 390, 470, t["panel"], t["edge"], 2.5, 3) + R(1027, 77, 376, 456, "none", t["line"], 1)
    body += T(1215, 112, "Army of Rome", 24, t["ptext"], "middle", "bold", SERIF)
    body += T(1215, 134, "at Roma · 12 units · 12,400 troops", 12.5, t["muted"], "middle", font=SERIF, italic=True)
    body += L(1050, 150, 1380, 150, t["line"], 1.2)
    body += T(1050, 180, "Moves remaining", 13, t["muted"], font=SERIF) + T(1380, 180, "8 of 8", 15, t["ptext"], "end", "bold", SERIF)
    body += T(1050, 214, "Destination", 13, t["muted"], font=SERIF) + T(1380, 214, "Tarracina", 17, t["ptext"], "end", "bold", SERIF)
    body += T(1050, 244, "Cost", 13, t["muted"], font=SERIF) + T(1380, 244, "7 moves · arrives this turn", 13, t["ok"], "end", "bold", SERIF)
    body += L(1050, 262, 1380, 262, t["line"], 1.2)
    for i, (n, c) in enumerate([("Legionary infantry", 6), ("Allied infantry", 3), ("Cavalry", 2), ("Commander", 1)]):
        body += T(1050, 292 + i * 26, n, 14, t["ptext"], font=SERIF) + T(1380, 292 + i * 26, c, 14, t["ptext"], "end", "bold", SERIF)
    body += R(1050, 420, 160, 44, t["accent"], "#5e130c", 1.5, 3) + T(1130, 448, "Move here  Enter", 15, "#fbf3dc", "middle", "bold", SERIF)
    body += R(1222, 420, 158, 44, t["panel2"], t["edge"], 1.5, 3) + T(1301, 448, "Cancel  Esc", 15, t["ptext"], "middle", "bold", SERIF)
    body += T(1050, 494, "Hold · Split · Merge · Disband", 12.5, t["muted"], font=SERIF, italic=True)
    body += minimap(th, 24, 900 - 176, (lon0 - 0.6, lat0 + 0.2, lon0 - 0.6 + W / s, lat0 + 0.2 - H / s))
    body += zoom_cluster(th, 330, 900 - 196, 3)
    # wax seal end-turn
    body += C(1344, 806, 52, "#8f2418", "#4d0f08", 3) + C(1344, 806, 42, "none", "#d98a7c", 1.5, op=0.6)
    body += T(1344, 800, "END", 19, "#f8e5d8", "middle", "bold", SERIF, ls=2) + T(1344, 822, "TURN", 15, "#f8e5d8", "middle", "bold", SERIF, ls=2)
    body += T(1344, 876, "2 armies idle", 11.5, t["ptext"], "middle", font=SERIF, italic=True, halo=t["halo"])
    return svg_doc(W, H, body, "Direction A Cartographer's Table: local army orders",
                   "Parchment direction: map full-bleed, paper cards float over it, a wax-seal End turn button.")


# ---------------------------------------------------------------- tile scenes
STRAIT = [
    "~~~~~~~~~~.f^^",
    "~~~~~~~~~~..f^",
    "~~~~..~~~~..ff",
    "~~~..c~~~~..f.",
    "~~...f.~~~~..f",
    "~~..f..~~~~c..",
    "~.f^f..~~~~~..",
    "~.^^f..~~~~~~.",
]
TERR = {"~": "sea", ".": "plain", "f": "forest", "^": "mountain", "c": "plain"}
COST = {"plain": 1, "forest": 2, "mountain": 3}


def dijkstra(rows, src, maxc):
    dist = {src: 0}
    pq = [(0, src)]
    while pq:
        d, (x, y) = heapq.heappop(pq)
        if d > dist[(x, y)]:
            continue
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                nx, ny = x + dx, y + dy
                if (dx or dy) and 0 <= ny < len(rows) and 0 <= nx < len(rows[0]):
                    ter = TERR[rows[ny][nx]]
                    if ter == "sea":
                        continue
                    nd = d + COST[ter]
                    if nd <= maxc and nd < dist.get((nx, ny), 99):
                        dist[(nx, ny)] = nd
                        heapq.heappush(pq, (nd, (nx, ny)))
    return dist


def tile_scene(th, x, y, ts, cols, rows, x0, y0, items=()):
    """Draw tiles x0..x0+cols, y0..y0+rows of STRAIT at size ts; items are callables(g) -> svg."""
    t = THEMES[th]
    fills = dict(sea=t["sea"], plain=t["land"], forest="#6c7f55" if th == "B" else "#cbd2a0",
                 mountain=t["mount"])
    o = [f'<g transform="translate({x},{y})">']
    for j in range(rows):
        for i in range(cols):
            ch = STRAIT[y0 + j][x0 + i]
            ter = TERR[ch]
            o.append(R(i * ts, j * ts, ts, ts, fills[ter], t["grid"] if th == "A" else "#000", 1, 0, op=1,
                       extra=f'stroke-opacity="{0.18 if th == "A" else 0.22}"'))
            if ter == "forest":
                o.append(T(i * ts + ts / 2, j * ts + ts * 0.66, "♣", ts * 0.5, "#2c4026" if th == "B" else "#6f7a45", "middle", op=0.8))
            if ter == "mountain":
                o.append(T(i * ts + ts / 2, j * ts + ts * 0.7, "▲", ts * 0.5, "#35342d" if th == "B" else "#7a6040", "middle", op=0.8))
    G = lambda tx, ty: ((tx - x0 + 0.5) * ts, (ty - y0 + 0.5) * ts)
    for it in items:
        o.append(it(G, ts))
    o.append("</g>")
    return "".join(o)


def city_tile(th, name, tx, ty, own):
    t = THEMES[th]

    def f(G, ts):
        x, y = G(tx, ty)
        col = NATION[own][1]
        return R(x - ts * 0.3, y - ts * 0.3, ts * 0.6, ts * 0.6, col, t["halo"], 2, 2) + T(x, y + ts * 0.78, name, 11, t["text"], "middle", weight="bold", font=SERIF, halo=t["halo"])
    return f


def unit_tile(th, kind, tx, ty, own, n=1, sel=False, dx=0, dy=0):
    t = THEMES[th]

    def f(G, ts):
        x, y = G(tx, ty)
        return unit_svg(th, lambda a, b: (x, y + 8), dict(kind=kind, lon=0, lat=0, owner=own, n=n, sel=sel, dx=dx, dy=dy))
    return f


def shade_tiles(th, cells, col, op):
    def f(G, ts):
        return "".join(R(G(a, b)[0] - ts / 2 + 1, G(a, b)[1] - ts / 2 + 1, ts - 2, ts - 2, col, None, 0, 0, op=op) for a, b in cells)
    return f


def path_tiles(th, cells, solid=False):
    t = THEMES[th]

    def f(G, ts):
        pts = [G(a, b) for a, b in cells]
        d = poly_d(pts, False)
        if solid:
            return f'<path d="{d}" fill="none" stroke="{t["halo"]}" stroke-width="8" stroke-linecap="round" stroke-linejoin="round"/><path d="{d}" fill="none" stroke="{t["accent"]}" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"/>'
        return f'<path d="{d}" fill="none" stroke="{t["halo"]}" stroke-width="7" stroke-linecap="round"/><path d="{d}" fill="none" stroke="#fff" stroke-width="3" stroke-dasharray="1 8" stroke-linecap="round"/>'
    return f


def tile_ring(th, tx, ty, col, w=2.5):
    def f(G, ts):
        x, y = G(tx, ty)
        return R(x - ts / 2 + 2, y - ts / 2 + 2, ts - 4, ts - 4, "none", col, w, 3)
    return f


def callout(th, tx, ty, lines, dx=14, dy=-10, border=None, w=170):
    t = THEMES[th]

    def f(G, ts):
        x, y = G(tx, ty)
        x += dx
        y += dy
        h = 14 + 16 * len(lines)
        o = R(x, y - h / 2, w, h, t["panel"], border or t["line"], 1.5, 5, op=0.98)
        for i, (txt, col, wt) in enumerate(lines):
            o += T(x + 10, y - h / 2 + 20 + i * 16, txt, 11.5, col or t["ptext"], weight=wt or "normal")
        return o
    return f


def screen_cards(th="B"):
    t = THEMES[th]
    cw, ch, ts = 440, 262, 32
    cards = []
    ARMY = (11, 5)
    reach = {k: v for k, v in dijkstra(STRAIT, ARMY, 4).items()}
    body = R(0, 0, 1440, 860, t["bar"])
    body += T(30, 44, "Inspect, select, preview, issue: six states of one tile interaction", 20, t["ptext"], weight="bold", font=SERIF)
    body += T(30, 66, "Scene: a Roman army at Rhegium, the Strait of Messina to its west. Same rules, same visuals on both directions.", 12, t["muted"])
    cap = []

    def card(i, title, rule, items, foot):
        col, row = i % 3, i // 3
        x, y = 30 + col * (cw + 20), 90 + row * (ch + 124)
        s = R(x, y, cw, ch + 108, t["panel"], t["line"], 1, 8)
        s += T(x + 16, y + 28, f"{i + 1}  {title}", 15, t["ptext"], weight="bold")
        s += tile_scene(th, x + 16, y + 44, ts, 13, 8, 1, 0, items)
        s += T(x + 16, y + ch + 22, rule, 12, t["accent"], weight="bold")
        for k, line in enumerate(foot):
            s += T(x + 16, y + ch + 44 + k * 17, line, 11.5, t["muted"])
        return s

    base = [city_tile(th, "Messana", 5, 3, "mamertines"), city_tile(th, "Rhegium", 11, 5, "rome")]
    army = unit_tile(th, "army", 11, 5, "rome", sel=False)
    sel_army = unit_tile(th, "army", 11, 5, "rome", sel=True)
    dest = (12, 2)
    near = [(11, 5), (11, 4), (12, 3), (12, 2)]
    cards.append(card(0, "Inspect", "Hover or right-click: information only", base + [army, tile_ring(th, 10, 3, "#fff", 2),
                      callout(th, 10, 3, [("Forest", None, "bold"), ("Costs 2 moves · no owner", t["muted"], None)], -184, 40, w=172)],
                      ["Nothing is selected, the camera does not move,", "the dock is unchanged. Safe to explore at no cost."]))
    cards.append(card(1, "Select", "Click an army: reach shown, dock opens",
                      base + [shade_tiles(th, [c for c, d in reach.items() if d <= 4], t["accent"], 0.28), sel_army,
                              callout(th, 11, 5, [("Army of Rome · 4 moves left", None, "bold")], -190, -44, w=190)],
                      ["Shaded tiles are reachable this turn (forest costs 2).", "Selecting never changes the camera unless you press C."]))
    cards.append(card(2, "Preview", "Hover a destination: path and cost, nothing committed",
                      base + [shade_tiles(th, [c for c, d in reach.items() if d <= 4], t["accent"], 0.18), path_tiles(th, near), sel_army, tile_ring(th, *dest, "#fff", 3),
                              callout(th, *dest, [("3 moves · this turn", t["ok"], "bold"), ("1 move left on arrival", t["muted"], None)], -190, 20, w=180)],
                      ["Dotted path, cost chip, remaining moves.", "Same data appears in the dock; pointer leaves, preview goes."]))
    cards.append(card(3, "Issue", "Click again or Enter: the army moves",
                      base + [path_tiles(th, near, True), unit_tile(th, "army", 12, 2, "rome", sel=True), tile_ring(th, 11, 5, t["muted"], 1.5),
                              callout(th, 12, 2, [("Moved to (12, 2) · 1 move left", None, "bold"), ("Undo  Ctrl+Z", t["accent"], None)], -202, 36, w=200)],
                      ["Path stays solid for a moment; the army is now selected", "at the new tile. Toast confirms; Undo is one keypress."]))
    bad = (8, 4)
    cards.append(card(4, "Invalid move", "Hover or click sea: refused, nothing changes",
                      base + [shade_tiles(th, [c for c, d in reach.items() if d <= 4], t["accent"], 0.18), sel_army,
                              shade_tiles(th, [bad], t["bad"], 0.45), tile_ring(th, *bad, t["bad"], 3),
                              callout(th, *bad, [("✕ Sea: armies cannot enter", t["bad"], "bold"), ("Embark from a port with a fleet", t["muted"], None)], -150, -62, border=t["bad"], w=210)],
                      ["Cursor shows ✕, tile tinted red, reason and the fix in one line.", "Click does nothing but repeat the reason; selection is kept."]))
    stack = [("Army of Rome", "rome", "army"), ("Roman garrison", "rome", "army"), ("Roman fleet", "rome", "fleet"), ("Messanan army", "mamertines", "army")]

    def crowd(G, ts):
        x, y = G(11, 5)
        o = R(x - ts / 2 + 2, y - ts / 2 + 2, ts - 4, ts - 4, "none", t["accent"], 2.5, 3)
        o += C(x + 14, y - 14, 10, t["accent"], t["halo"], 2) + T(x + 14, y - 10, "4", 12, t["halo"], "middle", "bold")
        px, py = x - 236, y - 118
        o += R(px, py, 212, 134, t["panel"], t["accent"], 1.5, 6, op=0.98)
        o += T(px + 12, py + 20, "4 stacks on this tile · ↑↓ to choose", 10.5, t["muted"], weight="bold")
        for k, (n, own, kind) in enumerate(stack):
            yy = py + 28 + k * 25
            o += R(px + 8, yy, 196, 22, t["panel2"] if k else t["accent"], None, 0, 4, op=1 if not k else 1)
            o += R(px + 14, yy + 6, 9, 10, NATION[own][1], t["halo"], 1, 1) + T(px + 30, yy + 16, n, 11.5, t["halo"] if k == 0 else t["ptext"], weight="bold" if k == 0 else "normal")
        return o
    cards.append(card(5, "Crowded tile", "Click a stack badge: pick which force",
                      base + [army, crowd],
                      ["One tile, many forces: badge shows the count; a picker", "lists them. Enemy stacks are inspect-only. Tab cycles."]))
    return svg_doc(1440, 860, body + "".join(cards), "Tile interaction states",
                   "Six cards: inspect, select, preview, issue, invalid move, crowded tile.")


# ---------------------------------------------------------------- zoom ladder
def screen_ladder():
    th = "B"
    t = THEMES[th]
    pw, ph = 322, 290
    body = R(0, 0, 1440, 660, t["bar"])
    body += T(30, 44, "What appears at each zoom level, at the Strait of Messina", 20, t["ptext"], weight="bold", font=SERIF)
    body += T(30, 66, "Rule: each level adds one kind of information; nothing already shown moves or changes meaning. Icons keep a constant on-screen size.", 12, t["muted"])
    specs = [
        ("L1  Whole map", 20, 14.9, 38.6, dict(tier=1, units=[dict(kind="army", lon=15.2, lat=37.4, owner="syracuse", n=3)]),
         ["Terrain tint, nation colour, capitals", "Stacks as count chips (no icons)", "Sea names; no borders drawn"]),
        ("L2  Region", 70, 14.9, 38.6, dict(tier=2, units=[dict(kind="army", lon=15.2, lat=37.4, owner="syracuse", n=3, dx=-12), dict(kind="fleet", lon=15.6, lat=37.6, owner="syracuse", dx=18),
                                                          dict(kind="army", lon=15.65, lat=38.11, owner="rome", n=2, dx=14, dy=6), dict(kind="army", lon=15.55, lat=38.19, owner="mamertines", dx=-14, dy=-6)]),
         ["Borders as ownership edges", "Major city names, army / fleet icons", "Event pins, selected-order path"]),
        ("L3  Local", 230, 15.5, 38.15, dict(tier=3, grid=True, units=[dict(kind="army", lon=15.55, lat=38.19, owner="mamertines", dx=-10, dy=-6, n=2), dict(kind="army", lon=15.65, lat=38.11, owner="rome", n=2, dx=14, dy=12),
                                                                    dict(kind="fleet", lon=15.75, lat=38.2, owner="syracuse", dx=0, dy=-6), dict(kind="fleet", lon=15.3, lat=37.95, owner="carthage", n=2, dy=6)]),
         ["Tile grid, rivers and roads", "Every city name, unit labels", "Reach shading and move costs"]),
    ]
    for i, (name, s, lon, lat, kw, bullets) in enumerate(specs):
        x = 30 + i * (pw + 18)
        body += R(x, 90, pw, 470, t["panel"], t["line"], 1, 8)
        body += T(x + 14, 116, name, 15, t["ptext"], weight="bold")
        body += T(x + 14, 134, f"{s} px per degree · tile ≈ {s / TILES_PER_DEG:.1f} px", 11, t["muted"])
        gi = kw.pop("grid", False)
        body += mapgroup(th, x + 14, 146, pw - 28, ph, lon - (pw - 28) / 2 / s, lat + ph / 2 / s, s, grid=gi, **kw)
        for k, b in enumerate(bullets):
            body += T(x + 16, 466 + k * 20, "• " + b, 12, t["ptext"])
    # L4 tile scene
    x = 30 + 3 * (pw + 18)
    body += R(x, 90, pw, 470, t["panel"], t["line"], 1, 8)
    body += T(x + 14, 116, "L4  Tile", 15, t["ptext"], weight="bold") + T(x + 14, 134, "48 px tile · the level where you decide", 11, t["muted"])
    body += tile_scene(th, x + 14, 146, 21, 14, 8, 0, 0, [city_tile(th, "Messana", 5, 3, "mamertines"), city_tile(th, "Rhegium", 11, 5, "rome"),
                                                         unit_tile(th, "army", 5, 3, "mamertines", 2, dx=-6), unit_tile(th, "army", 11, 5, "rome", 2, dx=8), unit_tile(th, "fleet", 8, 4, "syracuse", dy=-4), unit_tile(th, "fleet", 7, 2, "carthage", 2)])
    for k, b in enumerate(["Individual tiles, terrain cost, owner", "Stacks fan out to a picker", "Unit names, strength, orders"]):
        body += T(x + 16, 466 + k * 20, "• " + b, 12, t["ptext"])
    # dense-area rules
    body += R(30, 576, 1380, 64, "none", t["line"], 1, 8, extra='stroke-dasharray="4 4"')
    body += T(46, 598, "Dense areas (Sicily, Messina, the Aegean):", 12.5, t["accent"], weight="bold")
    body += T(46, 616, "1) labels are placed by importance: a lower-tier name hides before it overlaps a higher one, or moves to the side;  2) forces sharing a tile merge into a stack with a count;", 11.5, t["muted"])
    body += T(46, 632, "3) ownership is an edge line plus a 34% wash, never a solid fill, so rivers, roads and names stay readable;  4) the selected thing is always drawn on top.", 11.5, t["muted"])
    return svg_doc(1440, 660, body, "Map layers by zoom level", "Four panels of the Strait of Messina at increasing zoom showing which layers appear.")


# ---------------------------------------------------------------- narrow
def screen_narrow():
    th = "B"
    t = THEMES[th]
    body = R(0, 0, 1380, 760, "#0a0f12")
    body += T(30, 40, "Narrower windows: the map keeps its space, panels move", 20, t["ptext"], weight="bold", font=SERIF)
    body += T(30, 62, "Design target is 1280 × 720 and up. Below 1100 px the dock becomes a slide-over; below 800 px it becomes a bottom sheet.", 12, t["muted"])

    def frame(x, y, w, h, sc, inner):
        return f'<g transform="translate({x} {y}) scale({sc})">' + R(0, 0, w, h, t["bar"], t["line"], 2, 6) + inner + "</g>"

    # landscape 1024x640 at .78
    w1, h1 = 1024, 640
    i1 = mapgroup(th, 0, 40, w1, h1 - 76, 10.2, 43.2, 90, grid=False, tier=3, units=army_units(True))
    i1 += R(0, 0, w1, 40, t["bar"]) + T(14, 26, "Turn 3 · 269 BC", 13, t["ptext"], weight="bold", font=SERIF) + T(160, 26, "1,240 ▲86 · 4 armies (2 idle)", 11, t["muted"])
    i1 += button(886, 5, 128, 30, "End turn ⏎", th, True, size=12) + button(790, 5, 86, 30, "Report", th, size=12)
    i1 += R(720, 40, 304, h1 - 76, t["panel"], t["line"], 1, op=0.97) + T(738, 72, "Army of Rome", 18, t["ptext"], weight="bold", font=SERIF)
    i1 += T(738, 94, "Moves 8/8 · Tarracina: 7 moves", 11.5, t["muted"]) + button(738, 112, 150, 34, "Move here ⏎", th, True, size=12) + button(896, 112, 106, 34, "Cancel", th, size=12)
    i1 += R(1, 604, w1 - 2, 36, t["bar"]) + T(14, 627, "Minimap moves into the ☰ menu; dock slides over the map and closes with Esc or a map click.", 11, t["muted"])
    body += frame(30, 90, w1, h1, 0.72, i1)
    body += T(30, 90 + h1 * 0.72 + 24, "Small laptop · 1024 × 640 · dock is a slide-over", 12, t["accent"], weight="bold")
    # portrait 768x1024 at .6
    w2, h2 = 768, 1024
    i2 = mapgroup(th, 0, 40, w2, 560, 10.8, 43.0, 80, tier=3, units=army_units(True))
    i2 += R(0, 0, w2, 40, t["bar"]) + T(12, 26, "Turn 3 · 269 BC", 13, t["ptext"], weight="bold", font=SERIF) + button(620, 5, 136, 30, "End turn", th, True, size=12)
    i2 += R(0, 600, w2, h2 - 600, t["panel"], t["line"], 1) + R(344, 610, 80, 5, t["line"], None, 0, 3)
    i2 += T(24, 652, "Army of Rome", 20, t["ptext"], weight="bold", font=SERIF) + T(24, 676, "Moves 8/8 · previewing Tarracina: 7 moves", 12, t["muted"])
    i2 += button(24, 700, 360, 52, "Move here", th, True, size=15) + button(396, 700, 348, 52, "Cancel", th, size=15)
    i2 += T(24, 790, "Tap: select / preview. Tap the preview again, or Move here, to commit.", 12, t["muted"])
    i2 += T(24, 812, "Pinch zoom · two-finger pan · hit targets ≥ 44 px", 12, t["muted"])
    body += frame(790, 90, w2, h2, 0.44, i2)
    body += T(790, 90 + h2 * 0.44 + 24, "Tablet portrait · 768 × 1024 · bottom sheet, touch", 12, t["accent"], weight="bold")
    # table
    x = 1150
    body += R(x, 90, 210, 560, t["panel"], t["line"], 1, 8) + T(x + 14, 116, "First release", 15, t["ptext"], weight="bold")
    rows = [("Mouse + keyboard", "Full support", t["ok"]), ("Laptop 1024 px and up", "Full support", t["ok"]),
            ("Tablet touch", "Playable: tap, pinch, pan", t["accent"]), ("Phone", "Not a target; saves must", t["bad"]),
            ("Keyboard", "Every command; map", t["ok"]), ("Screen reader", "Dock, report, menus are", t["accent"])]
    more = ["", "still load and export", "cursor with arrows + Enter", "real HTML; map events", ""]
    more2 = ["", "", "", "also as a text list", ""]
    for k, (a, b, c) in enumerate(rows):
        yy = 148 + k * 74
        body += T(x + 14, yy, a, 12.5, t["ptext"], weight="bold") + T(x + 14, yy + 18, b, 11.5, c)
        if k == 2:
            body += T(x + 14, yy + 34, "(bottom sheet)", 11.5, t["muted"])
        if k == 3:
            body += T(x + 14, yy + 34, "still load", 11.5, t["muted"])
        if k == 4:
            body += T(x + 14, yy + 34, "cursor: arrows + Enter", 11.5, t["muted"])
        if k == 5:
            body += T(x + 14, yy + 34, "real HTML; map events", 11.5, t["muted"]) + T(x + 14, yy + 50, "also listed as text", 11.5, t["muted"])
    return svg_doc(1380, 760, body, "Narrow windows and touch", "Small laptop slide-over dock and tablet portrait bottom sheet, with a first-release support table.")


# ---------------------------------------------------------------- annotated flow
def mini_screen(x, y, w, h, lon0, lat0, sc, units=(), overlay=None, dock=None, tier=3, strip=None):
    th = "B"
    t = THEMES[th]
    dw = 64
    o = R(x, y, w, h, t["bar"], t["line"], 1.5, 4)
    o += R(x, y, w, 12, t["bar"]) + R(x + 6, y + 4, 40, 4, t["muted"], None, 0, 2, op=0.6) + R(x + w - 44, y + 3, 38, 6, t["accent"], None, 0, 2)
    o += mapgroup(th, x, y + 12, w - dw, h - 12, lon0, lat0, sc, tier=tier, units=units, overlay=overlay, seas=False, label_size=8)
    o += R(x + w - dw, y + 12, dw, h - 12, t["panel"]) + L(x + w - dw, y + 12, x + w - dw, y + h, t["line"], 1)
    for i, (txt, col) in enumerate(dock or []):
        o += R(x + w - dw + 6, y + 20 + i * 12, 40 if i else 30, 5, col or t["muted"], None, 0, 2, op=0.8 if i else 1)
    if strip:
        o += R(x + 10, y + 18, 110, 14, t["panel"], t["accent"], 1, 4, op=0.97) + T(x + 16, y + 28, strip, 8, t["ptext"])
    return o


def screen_flow():
    th = "B"
    t = THEMES[th]
    W2, H2 = 1440, 900
    body = R(0, 0, W2, H2, "#0a0f12")
    body += T(40, 44, "Annotated screen flow: one campaign, first turns, save and return", 22, t["ptext"], weight="bold", font=SERIF)
    body += T(40, 66, "Direction B War Room, static map + report, quick-result battles. Tags AC-nn point to the acceptance criteria in docs/design/web-brief.md.", 12, t["muted"])
    tw, th_, gx = 244, 170, 280
    rows = [100, 470]
    ROME = [dict(kind="army", lon=12.5, lat=41.9, owner="rome", dy=-3), dict(kind="fleet", lon=12.25, lat=41.62, owner="rome", dx=-8)]
    ovsel = lambda P, land, tile: (f'<g clip-path="url(#{land})">' + C(*P(12.5, 41.9), 30, t["accent"], t["accent"], 1.5, extra='fill-opacity="0.2" stroke-dasharray="4 3"') + "</g>"
                                   + C(P(12.5, 41.9)[0], P(12.5, 41.9)[1] - 6, 11, "none", t["accent"], 2))
    ovprev = lambda P, land, tile: ovsel(P, land, tile) + (
        f'<path d="{poly_d([P(12.5, 41.9), P(12.9, 41.5), P(13.25, 41.28)], False)}" fill="none" stroke="#fff" stroke-width="2" stroke-dasharray="1 5" stroke-linecap="round"/>'
        + R(P(13.25, 41.28)[0] + 6, P(13.25, 41.28)[1] - 20, 58, 14, t["panel"], t["accent"], 1, 3) + T(P(13.25, 41.28)[0] + 10, P(13.25, 41.28)[1] - 10, "7 of 8 moves", 7.5, t["ptext"]))
    ovdone = lambda P, land, tile: (R(P(13.25, 41.28)[0] + 6, P(13.25, 41.28)[1] - 30, 72, 20, t["panel"], t["accent"], 1, 3)
                                    + T(P(13.25, 41.28)[0] + 10, P(13.25, 41.28)[1] - 17, "Moved · Undo", 7.5, t["ptext"]))
    done_units = [dict(kind="army", lon=13.25, lat=41.28, owner="rome", sel=True, dy=-3), dict(kind="fleet", lon=12.25, lat=41.62, owner="rome", dx=-8)]
    big = (11.2, 42.7, 60)
    steps = []
    # 1 start
    def start(x, y, cont=False):
        o = R(x, y, tw, th_, t["bar"], t["line"], 1.5, 4) + T(x + 12, y + 22, "OPEN IMPERIAL CONQUEST", 8, t["muted"], weight="bold", ls=1.5)
        if cont:
            o += R(x + 12, y + 34, tw - 24, 40, t["panel2"], t["accent"], 1.5, 5) + T(x + 22, y + 52, "Continue", 11, t["ptext"], weight="bold") + T(x + 22, y + 67, "Rome · Turn 7 · 262 BC", 9, t["accent"])
        for i, (n, sel) in enumerate([("Italy, 500 BC", False), ("Classical Mediterranean, 270 BC", not cont)]):
            yy = y + (84 if cont else 36) + i * 40
            o += R(x + 12, yy, tw - 24, 34, t["panel2"], t["accent"] if sel else t["line"], 1.5 if sel else 1, 5)
            o += R(x + 18, yy + 5, 34, 24, t["sea"], None, 0, 3) + R(x + 24, yy + 10, 18, 12, t["land"], None, 0, 3)
            o += T(x + 60, yy + 15, n, 9.5, t["ptext"], weight="bold") + T(x + 60, yy + 27, "three-line brief · 15 seats", 7.5, t["muted"])
        if not cont:
            o += R(x + 12, y + th_ - 40, 80, 24, t["panel2"], t["line"], 1, 4) + T(x + 52, y + th_ - 24, "Seat: Rome", 9, t["ptext"], "middle")
            o += R(x + tw - 92, y + th_ - 40, 80, 24, t["accent"], None, 0, 4) + T(x + tw - 52, y + th_ - 24, "Begin", 10, t["halo"], "middle", "bold")
        return o
    cap = []
    items = [
        ("1  Start a campaign", ["Cards with map, brief, seat (Rome default)", "Continue only if a save exists", "AC-01 AC-02"], lambda x, y: start(x, y)),
        ("2  Opening: find Rome", ["Local zoom on the capital, name readable", "Realm dock lists idle army, fleet, city", "AC-03 AC-04"], lambda x, y: mini_screen(x, y, tw, th_, *big, units=ROME, dock=[("", t["accent"]), ("", None), ("", None), ("", None)])),
        ("3  Select an army", ["Click flag or Space: ring + reach rings", "Dock: units, moves meter, no camera move", "AC-07 AC-08 AC-11"], lambda x, y: mini_screen(x, y, tw, th_, *big, units=[dict(ROME[0], sel=True), ROME[1]], overlay=ovsel, dock=[("", t["accent"]), ("", None), ("", None)])),
        ("4  Preview an order", ["Hover: dotted path, cost chip, no commit", "Sea or off-reach: red tile + one-line reason", "AC-11 AC-12 AC-13"], lambda x, y: mini_screen(x, y, tw, th_, *big, units=[dict(ROME[0], sel=True), ROME[1]], overlay=ovprev, dock=[("", t["accent"]), ("", None), ("", t["ok"])])),
        ("5  Issue the order", ["Click again or Enter: glide, toast, Undo", "Moves left = before minus previewed cost", "AC-12 AC-14 AC-15"], lambda x, y: mini_screen(x, y, tw, th_, *big, units=done_units, overlay=ovdone, dock=[("", t["accent"]), ("", None), ("", None)])),
        ("6  End turn, AI plays", ["E or button, no confirm; strip names nations", "Map static; Esc skips the strip only", "AC-16"], lambda x, y: mini_screen(x, y, tw, th_, *big, units=done_units, strip="Carthage…  Syracuse…", dock=[("", None), ("", None)])),
        ("7  Read the report", ["Ranked events, pins 1-4, minor ones folded", "N / P step; camera eases; Back returns", "AC-17 AC-18 AC-19"], lambda x, y: mini_screen(x, y, tw, th_, 8.0, 44.0, 14, units=[dict(kind="army", lon=15.55, lat=38.19, owner="mamertines"), dict(kind="army", lon=15.2, lat=37.5, owner="syracuse", n=3)], overlay=lambda P, l, tl: pin(th, *P(15.55, 38.19), "1", True) + pin(th, P(11.7, 37.6)[0], P(11.7, 37.6)[1], "2"), tier=2, dock=[("", t["accent"]), ("", t["accent"]), ("", None), ("", None)])),
        ("8  Decide", ["Decision rows deep-link: diplomacy, siege", "Accept / Decline / Ignore; typed engine commands", "AC-19"], None),
        ("9  Save", ["Menu: autosave, 3 slots, export, import", "Campaigns keep separate slots", "AC-20 AC-21"], None),
        ("10  Return later", ["Continue: same turn, camera, selection", "Saved text equals the engine's own", "AC-20"], lambda x, y: start(x, y, True)),
    ]
    for i, (title, lines, fn) in enumerate(items):
        r, c = divmod(i, 5)
        x, y = 40 + c * gx, rows[r]
        if fn:
            body += fn(x, y)
        elif i == 7:
            body += R(x, y, tw, th_, t["panel"], t["line"], 1.5, 4) + T(x + 12, y + 22, "Mamertines offer an alliance", 10.5, t["ptext"], weight="bold", font=SERIF)
            body += T(x + 12, y + 40, "Answer now or leave pending.", 8.5, t["muted"])
            body += button(x + 12, y + 56, 64, 24, "Accept", th, True, size=9) + button(x + 82, y + 56, 64, 24, "Decline", th, size=9) + button(x + 152, y + 56, 80, 24, "Ignore", th, size=9)
            body += R(x + 12, y + 96, tw - 24, 56, "none", t["line"], 1, 4, extra='stroke-dasharray="3 3"') + T(x + 20, y + 114, "Consequences shown before you click:", 8.5, t["ptext"], weight="bold") + T(x + 20, y + 130, "alliance may bring war with Syracuse.", 8.5, t["muted"])
        elif i == 8:
            body += R(x, y, tw, th_, "#0c1317", t["line"], 1.5, 4) + R(x + 36, y + 14, tw - 72, th_ - 28, t["panel"], t["line"], 1, 6)
            body += T(x + 48, y + 34, "Menu", 11, t["ptext"], weight="bold")
            for k, (a, b) in enumerate([("Autosave", "Turn 7"), ("Slot 1", "Turn 5"), ("Slot 2", "empty"), ("Slot 3", "empty")]):
                body += R(x + 48, y + 44 + k * 20, tw - 96, 16, t["panel2"], None, 0, 3) + T(x + 54, y + 56 + k * 20, a, 8.5, t["ptext"]) + T(x + tw - 54, y + 56 + k * 20, b, 8.5, t["muted"], "end")
            body += button(x + 48, y + 128, 60, 22, "Export", th, size=8.5) + button(x + 114, y + 128, 60, 22, "Import", th, size=8.5)
        ty = y + th_ + 22
        body += C(x + 9, ty - 4, 10, t["accent"]) + T(x + 9, ty, title.split()[0], 11, t["halo"], "middle", "bold")
        body += T(x + 26, ty, " ".join(title.split()[1:]), 13, t["ptext"], weight="bold")
        for k, ln in enumerate(lines):
            body += T(x + 2, ty + 20 + k * 16, ln, 10.5, t["accent"] if ln.startswith("AC-") else t["muted"], weight="bold" if ln.startswith("AC-") else "normal")
        if c < 4:
            body += L(x + tw + 6, y + th_ / 2, x + gx - 6, y + th_ / 2, t["accent"], 2) + f'<path d="M{x + gx - 6} {y + th_ / 2 - 5} l8 5 l-8 5 Z" fill="{t["accent"]}"/>'
    # wrap arrow 5 -> 6
    xa, ya = 40 + 4 * gx + tw / 2, rows[0] + th_ + 112
    body += f'<path d="M{xa} {ya} V{ya + 18} H{40 + tw / 2} V{rows[1] - 22}" fill="none" stroke="{t["accent"]}" stroke-width="2" stroke-dasharray="5 4"/>'
    body += f'<path d="M{40 + tw / 2 - 5} {rows[1] - 24} l5 8 l5 -8 Z" fill="{t["accent"]}"/>'
    body += T(40, 862, "Cross-cutting on every screen: Esc backs out one level; Backspace returns to the previous camera; the camera never moves unasked; the status bar always lists the keys valid in the current state.", 11.5, t["muted"])
    return svg_doc(W2, H2, body, "Annotated screen flow", "Ten steps from starting a campaign through the first turn, the AI turn report, a decision, saving and returning.")


def main():
    files = {
        "01-direction-a-cartographers-table-orders.svg": screen_A_orders(),
        "02-direction-b-war-room-orders.svg": screen_B_orders(),
        "03-direction-b-war-room-overview.svg": screen_B_overview(),
        "04-direction-b-war-room-aftermath.svg": screen_B_aftermath(),
        "05-map-layers-by-zoom.svg": screen_ladder(),
        "06-tile-interaction-states.svg": screen_cards(),
        "07-narrow-and-touch.svg": screen_narrow(),
        "08-annotated-screen-flow.svg": screen_flow(),
    }
    for name, svg in files.items():
        with open(os.path.join(OUT, name), "w", encoding="utf-8", newline="\n") as f:
            f.write(svg)
        print(name, len(svg) // 1024, "KB")


if __name__ == "__main__":
    main()
