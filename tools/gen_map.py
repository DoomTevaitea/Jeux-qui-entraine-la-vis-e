"""
Génère scripts/CombatMap.cs à partir du plan dessiné maps/taupe.png (site de gauche).

Lecture des pixels :
  noir      -> vide / mur plein
  blanc     -> trait = mur fin ; petit carré blanc fermé = caisse
  gris      -> sol
  olive     -> sol du site (zone de plant)
  rouge/bleu-> barrières : traitées comme du sol (ouvertes)

Usage : python tools/gen_map.py
"""
from collections import deque
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
IMG = ROOT / "maps" / "taupe.png"
OUT = ROOT / "scripts" / "CombatMap.cs"

# Zone du plan utilisée (pixels) : site de gauche + accès depuis la salle d'attaque.
PX0, PX1, PY0, PY1 = 128, 424, 246, 704
S = 0.125                  # mètres par pixel (la smoke du plan fait ~7 m)
OX, OZ = 276, 246          # pixel qui tombe sur x = 0 / z = -44
CELL = 0.5                 # résolution de la grille (m)
ROOM_X0, ROOM_X1, ROOM_Z0, ROOM_Z1 = -30.0, 30.0, -45.0, 15.0
SPAWN_PX = (394, 698)

im = Image.open(IMG).convert("RGB")
W, H = im.size
pix = im.load()


def kind(x, y):
    if not (PX0 <= x < PX1 and PY0 <= y < PY1):
        return "void"
    r, g, b = pix[x, y]
    if r < 40 and g < 40 and b < 40:
        return "void"
    if r > 235 and g > 235 and b > 235:
        return "white"
    if abs(r - 152) < 8 and abs(b - 120) < 10 and g > 140:
        return "site"
    return "floor"


K = {(x, y): kind(x, y) for x in range(PX0, PX1) for y in range(PY0, PY1)}


def k(x, y):
    return K.get((x, y), "void")


# --- caisses : petites zones de sol entièrement fermées par des traits blancs
seen, box = set(), set()
for start, t in K.items():
    if t not in ("floor", "site") or start in seen:
        continue
    comp, q, touches_void = [], deque([start]), False
    seen.add(start)
    while q:
        x, y = q.popleft()
        comp.append((x, y))
        for n in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            tn = k(*n)
            if tn == "void":
                touches_void = True
            elif tn in ("floor", "site") and n not in seen:
                seen.add(n)
                q.append(n)
    xs = [p[0] for p in comp]
    ys = [p[1] for p in comp]
    if len(comp) < 450 and max(xs) - min(xs) <= 28 and max(ys) - min(ys) <= 28:
        for (x, y) in comp:
            for dx in range(-2, 3):
                for dy in range(-2, 3):
                    if k(x + dx, y + dy) in ("white", "floor", "site"):
                        box.add((x + dx, y + dy))

# --- grille de cellules
NX = int((ROOM_X1 - ROOM_X0) / CELL)
NZ = int((ROOM_Z1 - ROOM_Z0) / CELL)


def cell_pixels(i, j):
    x0 = ROOM_X0 + i * CELL
    z0 = ROOM_Z0 + j * CELL
    px0 = OX + x0 / S
    py0 = OZ + (z0 + 44) / S
    n = int(CELL / S)
    return [(int(px0) + a, int(py0) + b) for a in range(n) for b in range(n)]


grid = [[None] * NZ for _ in range(NX)]
for i in range(NX):
    for j in range(NZ):
        ps = cell_pixels(i, j)
        c = {"void": 0, "white": 0, "site": 0, "floor": 0}
        nb = 0
        for p in ps:
            c[k(*p)] += 1
            if p in box:
                nb += 1
        if nb >= 4:
            t = "box"
        elif c["void"] >= 8:
            t = "wall"
        elif c["white"] >= 3:
            t = "wall"
        elif c["site"] >= 8:
            t = "site"
        else:
            t = "floor"
        grid[i][j] = t


def rects(match):
    used = [[False] * NZ for _ in range(NX)]
    out = []
    for j in range(NZ):
        for i in range(NX):
            if used[i][j] or not match(grid[i][j]):
                continue
            i1 = i
            while i1 + 1 < NX and not used[i1 + 1][j] and match(grid[i1 + 1][j]):
                i1 += 1
            j1 = j
            while j1 + 1 < NZ and all(not used[a][j1 + 1] and match(grid[a][j1 + 1]) for a in range(i, i1 + 1)):
                j1 += 1
            for a in range(i, i1 + 1):
                for b in range(j, j1 + 1):
                    used[a][b] = True
            out.append((ROOM_X0 + i * CELL, ROOM_Z0 + j * CELL, ROOM_X0 + (i1 + 1) * CELL, ROOM_Z0 + (j1 + 1) * CELL))
    return out


walls = rects(lambda t: t == "wall")
boxes = rects(lambda t: t == "box")
site = rects(lambda t: t == "site")


def to_world(px, py):
    return (px - OX) * S, (py - OZ) * S - 44


def cell_of(x, z):
    return int((x - ROOM_X0) / CELL), int((z - ROOM_Z0) / CELL)


def walkable(t):
    return t in ("floor", "site")


# --- cachettes : cellules dégagées (1,5 m) collées à un couvert, dans la zone défendue
def clear_around(i, j, r):
    return all(0 <= a < NX and 0 <= b < NZ and walkable(grid[a][b])
               for a in range(i - r, i + r + 1) for b in range(j - r, j + r + 1))


def near_cover(i, j):
    for a in range(i - 3, i + 4):
        for b in range(j - 3, j + 4):
            if 0 <= a < NX and 0 <= b < NZ and grid[a][b] in ("wall", "box"):
                return True
    return False


zone_x0, zone_z0 = to_world(128, 246)
zone_x1, zone_z1 = to_world(410, 470)
cands = []
for i in range(NX):
    for j in range(NZ):
        x = ROOM_X0 + (i + 0.5) * CELL
        z = ROOM_Z0 + (j + 0.5) * CELL
        if zone_x0 <= x <= zone_x1 and zone_z0 <= z <= zone_z1 and clear_around(i, j, 1) and near_cover(i, j):
            cands.append((x, z, grid[i][j] == "site"))

spots = []
for want_site, count in ((True, 12), (False, 18)):
    pool = [c for c in cands if c[2] == want_site]
    for _ in range(count):
        if not pool:
            break
        if not spots:
            best = pool[len(pool) // 2]
        else:
            best = max(pool, key=lambda c: min((c[0] - s[0]) ** 2 + (c[1] - s[1]) ** 2 for s in spots))
        spots.append(best)
        pool.remove(best)

sx, sz = to_world(*SPAWN_PX)
assert walkable(grid[cell_of(sx, sz)[0]][cell_of(sx, sz)[1]]), "spawn dans un mur"


def f(v):
    return ("%.2f" % v).rstrip("0").rstrip(".") + "f"


def arr(rs, extra=None):
    lines = []
    for r in rs:
        vals = list(r) + ([extra(r)] if extra else [])
        lines.append("        " + ", ".join(f(v) for v in vals) + ",")
    return "\n".join(lines)


def box_h(r):
    return 1.5 if max(r[2] - r[0], r[3] - r[1]) < 2 else 2.2


OUT.write_text(f"""using Godot;

namespace AimTrainer;

// Généré par tools/gen_map.py à partir de maps/taupe.png (site de gauche).
// Ne pas modifier à la main : modifier le plan puis relancer le script.
public partial class ClearMode
{{
    public static readonly Vector3 PlayerSpawn = new({f(sx)}, 0, {f(sz)});

    // Murs : x0, z0, x1, z1 (hauteur Wh)
    static readonly float[] MapWalls =
    {{
{arr(walls)}
    }};

    // Caisses : x0, z0, x1, z1, hauteur
    static readonly float[] MapBoxes =
    {{
{arr(boxes, box_h)}
    }};

    // Sol du site : x0, z0, x1, z1
    static readonly float[] MapSite =
    {{
{arr(site)}
    }};

    static readonly Spot[] Spots =
    {{
{chr(10).join("        S(%s, %s)," % (f(x), f(z)) for x, z, _ in spots)}
    }};
}}
""", encoding="utf-8")
print(f"murs {len(walls)}  caisses {len(boxes)}  site {len(site)}  cachettes {len(spots)}  spawn ({sx:.2f}, {sz:.2f})")
