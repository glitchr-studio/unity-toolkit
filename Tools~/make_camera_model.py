#!/usr/bin/env python3
"""Writes Editor/Models/SceneCamera.obj: the camera drawn for a camera in the Scene view, a reflex camera with a long
lens and a petal hood.

The model looks along +z with the lens on the z axis and the hood's front at the origin; it is about a unit long.
Its groups are drawn in their own colours by SceneCameraView: Body, Dark (grip, rings, the hood's inside) and Glass.
Every part is a section (a closed outline in x and y) carried along an axis through a profile of
(place along the axis, size of the section[, share of the petals' cut]).
Written right-handed with faces counter-clockwise, as an OBJ file is; Unity mirrors x on import, so the grip, at -x
here, is at the right hand of someone behind the camera.
"""
import math, os

verts, groups = [], {}

def circle(radius, sides=40):
    return [(radius * math.cos(2 * math.pi * i / sides), radius * math.sin(2 * math.pi * i / sides)) for i in range(sides)]

def rounded(half_w, half_h, r, each=5):
    pts = []
    for cx, cy, start in ((half_w - r, half_h - r, 0), (-half_w + r, half_h - r, 90), (-half_w + r, -half_h + r, 180), (half_w - r, -half_h + r, 270)):
        for i in range(each + 1):
            a = math.radians(start + 90 * i / each)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts

def carry(group, section, profile, at=(0, 0, 0), axis="z", petals=None):
    rings, sides = [], len(section)
    for step in profile:
        along, size, cut = step[0], step[1], (step[2] if len(step) > 2 else 0)
        ring = []
        for i in range(1 if size == 0 else sides):
            x, y = section[i][0] * size, section[i][1] * size
            z = along - (cut * petals(math.atan2(y, x)) if petals and cut else 0)
            if axis == "x": x, y, z = z, x, y          # (rotations: the axis laid along x, or stood along y)
            elif axis == "y": x, y, z = y, z, x
            verts.append((x + at[0], y + at[1], z + at[2]))
            ring.append(len(verts))
        rings.append(ring)
    faces = groups.setdefault(group, [])
    for a, b in zip(rings, rings[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            if len(a) == 1 and len(b) == 1: continue
            if len(a) == 1: faces.append((a[0], b[j], b[i]))
            elif len(b) == 1: faces.append((a[i], a[j], b[0]))
            else: faces.append((a[i], a[j], b[j], b[i]))

def solid(z0, z1, bevel=0.03, shrink=0.93, front=1.0):
    # A profile closed at both ends, its edges cut; `front` narrows it toward z1.
    return [(z0, 0), (z0, shrink), (z0 + bevel, 1), (z1 - bevel, front), (z1, front * shrink), (z1, 0)]

B = -1.02                                             # the body's back
# The body, the grip its hand holds, the prism's hump over the lens, the eyecup behind it.
carry("Body", rounded(0.37, 0.25, 0.08), solid(B, B + 0.26), at=(-0.05, 0, 0))
carry("Dark", rounded(0.105, 0.245, 0.09), solid(B + 0.10, B + 0.46, 0.05), at=(-0.31, -0.005, 0))
carry("Body", rounded(0.16, 0.10, 0.05), solid(B + 0.01, B + 0.36, 0.04, 0.9, 0.82), at=(0, 0.27, 0))
carry("Dark", rounded(0.075, 0.05, 0.02), solid(B - 0.035, B + 0.02, 0.01), at=(0, 0.25, 0))
# On top: the shutter's button on the grip, a dial behind it, the mode dial on the other shoulder.
carry("Body", circle(0.04, 20), solid(0.23, 0.275, 0.01), at=(-0.31, 0, B + 0.38), axis="y")
carry("Dark", circle(0.055, 24), solid(0.24, 0.275, 0.008), at=(-0.27, 0, B + 0.15), axis="y")
carry("Body", circle(0.075, 28), solid(0.24, 0.30, 0.012), at=(0.20, 0, B + 0.13), axis="y")
# The lens: its mount, the barrel, two rings to turn, the front that widens to take the hood.
M = B + 0.26
carry("Body", circle(1), [(M - 0.01, 0.215), (M + 0.05, 0.215), (M + 0.06, 0.17), (M + 0.11, 0.17)])
carry("Dark", circle(1), [(M + 0.11, 0.17), (M + 0.115, 0.185), (M + 0.25, 0.185), (M + 0.255, 0.17)])
carry("Body", circle(1), [(M + 0.255, 0.17), (M + 0.30, 0.17)])
carry("Dark", circle(1), [(M + 0.30, 0.17), (M + 0.305, 0.19), (M + 0.42, 0.19), (M + 0.425, 0.175)])
carry("Body", circle(1), [(M + 0.425, 0.175), (-0.26, 0.175), (-0.24, 0.20), (-0.20, 0.20)])
# The hood: four petals, long above and below, cut back at the sides; dark inside, down to the glass.
petals = lambda a: 0.13 * abs(math.cos(a)) ** 1.6
carry("Body", circle(1, 64), [(-0.20, 0.20), (-0.19, 0.215), (0, 0.275, 1)], petals=petals)
carry("Dark", circle(1, 64), [(0, 0.275, 1), (0, 0.26, 1), (-0.19, 0.17), (-0.19, 0.14)], petals=petals)
carry("Glass", circle(1, 64), [(-0.19, 0.14), (-0.172, 0.08), (-0.165, 0)])

out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Editor", "Models", "SceneCamera.obj")
with open(out, "w") as f:
    f.write("# The Scene view's camera model. Made by Tools~/make_camera_model.py: change that, not this.\n")
    for v in verts: f.write("v %.5f %.5f %.5f\n" % v)
    for name, faces in groups.items():
        f.write("g %s\n" % name)
        for face in faces: f.write("f " + " ".join(str(i) for i in face) + "\n")
zs = [v[2] for v in verts]
print(len(verts), "points,", sum(len(g) for g in groups.values()), "faces, z", min(zs), "to", max(zs))
