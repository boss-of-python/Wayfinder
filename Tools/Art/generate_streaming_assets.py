#!/usr/bin/env python3
"""Deterministic generator for Wayfinder's 60 required 3D streaming assets (§14.2, §14.3, LEGAL-01).

Emits:
  * 60 pure-ASCII Wavefront .obj meshes under `Assets/StreamingAssets/Models/` (LF line endings,
    1 unit = 1 meter, +Z forward, +Y up, consistent placement datum, valid v/vt/vn/f indices,
    non-degenerate triangles, zero third-party geometry).
  * `Assets/Wayfinder/Content/streaming_assets.json` (canonical manifest required by
    `CampaignContent.RequiredFiles`, `Tools/Validation/validate_content.py`, `ProjectSetup`,
    `BuildCommands`, and `StreamingAssetCatalog`).
"""

import argparse
import csv
import hashlib
import json
import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
STREAMING_MODELS_DIR = os.path.join(ROOT, "Assets", "StreamingAssets", "Models")
MANIFEST_PATH = os.path.join(ROOT, "Assets", "Wayfinder", "Content", "streaming_assets.json")
ASSET_MANIFEST_CSV = os.path.join(ROOT, "Docs", "ASSET_MANIFEST.csv")

# The only license this generator may claim. Any other license on an existing row means a CC0 importer
# owns that asset, and the deterministic builders must leave it alone (see preserved_imports()).
PROJECT_OWNED_LICENSE = "Project-owned generated"


class MeshBuilder:
    """Builds a deterministic Wavefront OBJ mesh with positions, UVs, and per-face normals."""

    def __init__(self, asset_id: str, description: str):
        self.asset_id = asset_id
        self.description = description
        self.vertices = []   # list of (x, y, z)
        self.uvs = []        # list of (u, v)
        self.normals = []    # list of (nx, ny, nz)
        self.faces = []      # list of ((v1, vt1, vn1), (v2, vt2, vn2), (v3, vt3, vn3)) 1-based

    def _add_v(self, x: float, y: float, z: float) -> int:
        self.vertices.append((round(x, 5), round(y, 5), round(z, 5)))
        return len(self.vertices)

    def _add_vt(self, u: float, v: float) -> int:
        self.uvs.append((round(u, 5), round(v, 5)))
        return len(self.uvs)

    def _add_vn(self, nx: float, ny: float, nz: float) -> int:
        length = math.sqrt(nx * nx + ny * ny + nz * nz)
        if length < 1e-9:
            nx, ny, nz = 0.0, 1.0, 0.0
        else:
            nx, ny, nz = nx / length, ny / length, nz / length
        self.normals.append((round(nx, 5), round(ny, 5), round(nz, 5)))
        return len(self.normals)

    @staticmethod
    def _face_normal(p0, p1, p2):
        ux, uy, uz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
        vx, vy, vz = p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2]
        nx = uy * vz - uz * vy
        ny = uz * vx - ux * vz
        nz = ux * vy - uy * vx
        return nx, ny, nz

    def add_triangle(self, p0, p1, p2, uv0=(0.0, 0.0), uv1=(1.0, 0.0), uv2=(0.5, 1.0)):
        nx, ny, nz = self._face_normal(p0, p1, p2)
        if math.sqrt(nx * nx + ny * ny + nz * nz) < 1e-7:
            return
        i0 = self._add_v(*p0)
        i1 = self._add_v(*p1)
        i2 = self._add_v(*p2)
        t0 = self._add_vt(*uv0)
        t1 = self._add_vt(*uv1)
        t2 = self._add_vt(*uv2)
        n = self._add_vn(nx, ny, nz)
        self.faces.append(((i0, t0, n), (i1, t1, n), (i2, t2, n)))

    def add_quad(self, p0, p1, p2, p3):
        """Adds two CCW triangles (p0, p1, p2) and (p0, p2, p3)."""
        self.add_triangle(p0, p1, p2, (0.0, 0.0), (1.0, 0.0), (1.0, 1.0))
        self.add_triangle(p0, p2, p3, (0.0, 0.0), (1.0, 1.0), (0.0, 1.0))

    def add_box(self, min_x: float, min_y: float, min_z: float,
                max_x: float, max_y: float, max_z: float):
        """Adds an axis-aligned box with outward-pointing CCW faces."""
        p000 = (min_x, min_y, min_z)
        p100 = (max_x, min_y, min_z)
        p110 = (max_x, max_y, min_z)
        p010 = (min_x, max_y, min_z)
        p001 = (min_x, min_y, max_z)
        p101 = (max_x, min_y, max_z)
        p111 = (max_x, max_y, max_z)
        p011 = (min_x, max_y, max_z)

        # +Z (front), -Z (back), +X (right), -X (left), +Y (top), -Y (bottom)
        self.add_quad(p001, p101, p111, p011)
        self.add_quad(p100, p000, p010, p110)
        self.add_quad(p101, p100, p110, p111)
        self.add_quad(p000, p001, p011, p010)
        self.add_quad(p011, p111, p110, p010)
        self.add_quad(p000, p100, p101, p001)

    def add_frustum_y(self, cx: float, cz: float, y0: float, y1: float,
                      r0x: float, r0z: float, r1x: float, r1z: float,
                      segments: int = 8, cap_bottom: bool = True, cap_top: bool = True):
        """Adds a vertical frustum/cylinder/cone along +Y."""
        bottom_ring = []
        top_ring = []
        for i in range(segments):
            angle = 2.0 * math.pi * i / segments
            ca, sa = math.cos(angle), math.sin(angle)
            bottom_ring.append((cx + r0x * ca, y0, cz + r0z * sa))
            top_ring.append((cx + r1x * ca, y1, cz + r1z * sa))

        for i in range(segments):
            nxt = (i + 1) % segments
            b0, b1 = bottom_ring[i], bottom_ring[nxt]
            t0, t1 = top_ring[i], top_ring[nxt]
            if r1x < 1e-5 and r1z < 1e-5:
                self.add_triangle(b0, t0, b1, (0.0, 0.0), (0.5, 1.0), (1.0, 0.0))
            else:
                self.add_quad(b0, t0, t1, b1)

        if cap_bottom and (r0x > 1e-5 or r0z > 1e-5):
            center_b = (cx, y0, cz)
            for i in range(segments):
                nxt = (i + 1) % segments
                self.add_triangle(center_b, bottom_ring[i], bottom_ring[nxt],
                                  (0.5, 0.5), (0.0, 0.0), (1.0, 0.0))

        if cap_top and (r1x > 1e-5 or r1z > 1e-5):
            center_t = (cx, y1, cz)
            for i in range(segments):
                nxt = (i + 1) % segments
                self.add_triangle(center_t, top_ring[nxt], top_ring[i],
                                  (0.5, 0.5), (1.0, 1.0), (0.0, 1.0))

    def add_prism_roof_z(self, min_x: float, max_x: float, base_y: float, peak_y: float,
                         min_z: float, max_z: float):
        """Adds a gable roof with ridge running along Z."""
        mid_x = 0.5 * (min_x + max_x)
        bl0 = (min_x, base_y, min_z)
        br0 = (max_x, base_y, min_z)
        pk0 = (mid_x, peak_y, min_z)
        bl1 = (min_x, base_y, max_z)
        br1 = (max_x, base_y, max_z)
        pk1 = (mid_x, peak_y, max_z)

        # Left slope, right slope, bottom, front/back gables
        self.add_quad(bl0, bl1, pk1, pk0)
        self.add_quad(br1, br0, pk0, pk1)
        self.add_quad(bl0, br0, br1, bl1)
        self.add_triangle(bl1, br1, pk1, (0.0, 0.0), (1.0, 0.0), (0.5, 1.0))
        self.add_triangle(br0, bl0, pk0, (0.0, 0.0), (1.0, 0.0), (0.5, 1.0))

    # ---- Phase E1 detail kit (all deterministic, all pure triangles) --------------------

    def add_beam(self, p0, p1, thickness: float = 0.08):
        """A square-section beam between two points — trusses, railings, trestles, braces."""
        dx, dy, dz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
        length = math.sqrt(dx * dx + dy * dy + dz * dz)
        if length < 1e-6:
            return
        # Any direction not parallel to the beam gives a stable perpendicular frame.
        if abs(dy) < 0.9 * length:
            ux, uy, uz = 0.0, 1.0, 0.0
        else:
            ux, uy, uz = 1.0, 0.0, 0.0
        # u = normalize(up x d), v = normalize(d x u)
        ax, ay, az = uy * dz - uz * dy, uz * dx - ux * dz, ux * dy - uy * dx
        alen = math.sqrt(ax * ax + ay * ay + az * az) or 1.0
        ax, ay, az = ax / alen, ay / alen, az / alen
        bx, by, bz = dy * az - dz * ay, dz * ax - dx * az, dx * ay - dy * ax
        blen = math.sqrt(bx * bx + by * by + bz * bz) or 1.0
        bx, by, bz = bx / blen, by / blen, bz / blen
        t = thickness * 0.5
        offset = [
            (ax * t + bx * t, ay * t + by * t, az * t + bz * t),
            (ax * t - bx * t, ay * t - by * t, az * t - bz * t),
            (-ax * t - bx * t, -ay * t - by * t, -az * t - bz * t),
            (-ax * t + bx * t, -ay * t + by * t, -az * t + bz * t),
        ]
        start = [(p0[0] + o[0], p0[1] + o[1], p0[2] + o[2]) for o in offset]
        end = [(p1[0] + o[0], p1[1] + o[1], p1[2] + o[2]) for o in offset]
        for i in range(4):
            nxt = (i + 1) % 4
            self.add_quad(start[i], start[nxt], end[nxt], end[i])
        self.add_quad(start[3], start[2], start[1], start[0])
        self.add_quad(end[0], end[1], end[2], end[3])

    def add_arch_band(self, x0: float, x1: float, cy: float, cz: float,
                      r_inner: float, r_outer: float, segments: int = 6,
                      start_deg: float = 0.0, end_deg: float = 180.0):
        """A band between two radii in the Y-Z plane, extruded along X.

        Wheel arches, portal rings, sandstone arches and dome ribs all come from this.
        """
        inner, outer = [], []
        for i in range(segments + 1):
            a = math.radians(start_deg + (end_deg - start_deg) * i / segments)
            ca, sa = math.cos(a), math.sin(a)
            inner.append((cy + r_inner * ca, cz + r_inner * sa))
            outer.append((cy + r_outer * ca, cz + r_outer * sa))
        for i in range(segments):
            # Outer face, inner face and the two end caps at i == 0.
            self.add_quad((x0, outer[i][0], outer[i][1]), (x1, outer[i][0], outer[i][1]),
                          (x1, outer[i + 1][0], outer[i + 1][1]), (x0, outer[i + 1][0], outer[i + 1][1]))
            self.add_quad((x0, inner[i + 1][0], inner[i + 1][1]), (x1, inner[i + 1][0], inner[i + 1][1]),
                          (x1, inner[i][0], inner[i][1]), (x0, inner[i][0], inner[i][1]))
            self.add_quad((x0, inner[i][0], inner[i][1]), (x0, outer[i][0], outer[i][1]),
                          (x0, outer[i + 1][0], outer[i + 1][1]), (x0, inner[i + 1][0], inner[i + 1][1]))
            self.add_quad((x1, outer[i][0], outer[i][1]), (x1, inner[i][0], inner[i][1]),
                          (x1, inner[i + 1][0], inner[i + 1][1]), (x1, outer[i + 1][0], outer[i + 1][1]))

    def add_railing(self, x0: float, z0: float, x1: float, z1: float, y: float,
                    height: float = 1.0, posts: int = 3, thickness: float = 0.07):
        """Posts plus a top rail along a straight run."""
        for i in range(max(2, posts)):
            t = i / (max(2, posts) - 1)
            px, pz = x0 + (x1 - x0) * t, z0 + (z1 - z0) * t
            self.add_beam((px, y, pz), (px, y + height, pz), thickness * 1.6)
        self.add_beam((x0, y + height, z0), (x1, y + height, z1), thickness)

    def add_stairs(self, x0: float, x1: float, z0: float, y0: float,
                   rise: float, run: float, steps: int, direction: int = 1):
        """A straight flight of steps climbing along Z (direction +1 or -1)."""
        for i in range(max(1, steps)):
            z = z0 + direction * i * run
            z_next = z + direction * run
            self.add_box(x0, y0 + i * rise, min(z, z_next), x1, y0 + (i + 1) * rise, max(z, z_next))

    def add_dish(self, cx: float, cz: float, y: float, radius: float, depth: float,
                 segments: int = 10):
        """A shallow concave dish (radar/relay), opening upward."""
        center = (cx, y + depth, cz)
        rim = []
        for i in range(segments):
            a = 2.0 * math.pi * i / segments
            rim.append((cx + radius * math.cos(a), y, cz + radius * math.sin(a)))
        for i in range(segments):
            nxt = (i + 1) % segments
            self.add_triangle(center, rim[nxt], rim[i], (0.5, 0.5), (1.0, 1.0), (0.0, 1.0))

    def snap_ground_datum(self, max_snap: float = 0.10) -> None:
        """Slides the mesh so its lowest vertex sits exactly on Y = 0 (ground_datum_y0, §14.3).

        Beams and bands are built around a centre line, so a member that ends on the ground plane
        still pokes half a thickness below it. Snapping is only allowed for a sub-decimetre drift:
        anything larger means a builder placed geometry badly and must be fixed, not nudged.
        """
        if not self.vertices:
            return
        lowest = min(v[1] for v in self.vertices)
        if abs(lowest) <= 1e-9:
            return
        if abs(lowest) > max_snap:
            raise ValueError(
                f"{self.asset_id}: ground datum is off by {lowest:.4f} m (> {max_snap} m); fix the builder")
        self.vertices = [
            (round(x, 5), round(y - lowest, 5), round(z, 5)) for (x, y, z) in self.vertices
        ]

    def bounds(self):
        xs = [v[0] for v in self.vertices]
        ys = [v[1] for v in self.vertices]
        zs = [v[2] for v in self.vertices]
        return (
            [round(min(xs), 4), round(min(ys), 4), round(min(zs), 4)],
            [round(max(xs), 4), round(max(ys), 4), round(max(zs), 4)],
        )

    def to_obj(self) -> str:
        lines = [
            f"# Wayfinder 3D Streaming Asset: {self.asset_id}",
            f"# Description: {self.description}",
            "# Generator: Tools/Art/generate_streaming_assets.py (deterministic, seed 481516)",
            "# License: Project-owned generated (LEGAL-01)",
            "# Conventions: 1 unit = 1 meter, +Z forward, +Y up (§14.3)",
            f"o {self.asset_id}",
        ]
        for x, y, z in self.vertices:
            lines.append(f"v {x:.5f} {y:.5f} {z:.5f}")
        for u, v in self.uvs:
            lines.append(f"vt {u:.5f} {v:.5f}")
        for nx, ny, nz in self.normals:
            lines.append(f"vn {nx:.5f} {ny:.5f} {nz:.5f}")
        for (v0, t0, n0), (v1, t1, n1), (v2, t2, n2) in self.faces:
            lines.append(f"f {v0}/{t0}/{n0} {v1}/{t1}/{n1} {v2}/{t2}/{n2}")
        return "\n".join(lines) + "\n"


def build_scout_chassis() -> MeshBuilder:
    m = MeshBuilder("veh.scout.s1.chassis", "Scout S1 4x4 utility chassis, cab, roof rack and cargo bed (§4.2, §14.2)")
    # Lower frame + rock sliders (datum Y=0 at lower chassis base, total 1.70m x 1.45m x 3.90m)
    m.add_box(-0.85, 0.00, -1.95, 0.85, 0.48, 1.95)
    # Front hood / engine bay (+Z forward)
    m.add_box(-0.80, 0.48, 0.65, 0.80, 0.88, 1.85)
    # Front bumper + winch fairlead housing
    m.add_box(-0.85, 0.12, 1.85, 0.85, 0.42, 1.95)
    # Enclosed cab
    m.add_box(-0.82, 0.48, -0.55, 0.82, 1.32, 0.65)
    # Roof utility rack
    m.add_box(-0.72, 1.32, -0.50, 0.72, 1.45, 0.55)
    # Rear flatbed side rails (left, right, headboard)
    m.add_box(-0.85, 0.48, -1.95, -0.72, 0.78, -0.55)
    m.add_box(0.72, 0.48, -1.95, 0.85, 0.78, -0.55)
    m.add_box(-0.72, 0.48, -1.95, 0.72, 0.72, -1.82)

    # ---- Phase E1 detail: fender flares, sliders, snorkel, light bar, tailgate spare ----
    for z in (1.35, -1.35):
        for x0, x1 in ((-0.98, -0.72), (0.72, 0.98)):
            m.add_arch_band(x0, x1, 0.36, z, 0.38, 0.52, segments=5, start_deg=-90.0, end_deg=90.0)
    for z0, z1 in ((-1.55, 1.25),):
        m.add_beam((-0.92, 0.30, z0), (-0.92, 0.30, z1), 0.16)     # rock slider, left
        m.add_beam((0.92, 0.30, z0), (0.92, 0.30, z1), 0.16)       # rock slider, right
    m.add_box(0.62, 1.32, 0.55, 0.78, 2.10, 0.70)                  # snorkel stack
    m.add_box(-0.55, 1.45, -0.12, 0.55, 1.58, 0.02)                # roof light bar
    m.add_arch_band(-0.16, 0.16, 0.36, -1.86, 0.16, 0.34, segments=8, start_deg=0.0, end_deg=360.0)  # spare wheel
    return m


def build_scout_wheel() -> MeshBuilder:
    m = MeshBuilder("veh.scout.s1.wheel", "Scout S1 off-road tire and wheel rim, 0.36 m radius, axle-centered (§4.2, §14.3)")
    segments = 12
    radius = 0.36
    hub_r = 0.20
    half_w = 0.13
    ring_l = []
    ring_r = []
    hub_l = []
    hub_r_pts = []
    for i in range(segments):
        a = 2.0 * math.pi * i / segments
        y = radius * math.cos(a)
        z = radius * math.sin(a)
        hy = hub_r * math.cos(a)
        hz = hub_r * math.sin(a)
        ring_l.append((-half_w, y, z))
        ring_r.append((half_w, y, z))
        hub_l.append((-half_w * 0.85, hy, hz))
        hub_r_pts.append((half_w * 0.85, hy, hz))

    for i in range(segments):
        nxt = (i + 1) % segments
        # Outer tread band
        m.add_quad(ring_l[i], ring_r[i], ring_r[nxt], ring_l[nxt])
        # Left sidewall + hub cap
        m.add_quad(hub_l[i], ring_l[i], ring_l[nxt], hub_l[nxt])
        m.add_triangle((-half_w * 0.85, 0.0, 0.0), hub_l[i], hub_l[nxt])
        # Right sidewall + hub cap
        m.add_quad(ring_r[i], hub_r_pts[i], hub_r_pts[nxt], ring_r[nxt])
        m.add_triangle((half_w * 0.85, 0.0, 0.0), hub_r_pts[nxt], hub_r_pts[i])

    # Phase E1: six spokes per sidewall plus tread lugs, all mirror-symmetric about Y.
    for i in range(6):
        a = 2.0 * math.pi * i / 6.0
        m.add_beam((0.0, 0.06 * math.sin(a), 0.06 * math.cos(a)),
                   (half_w * 0.9, (hub_r + radius) * 0.5 * math.cos(a), (hub_r + radius) * 0.5 * math.sin(a)), 0.05)
        m.add_beam((0.0, -0.06 * math.sin(a), -0.06 * math.cos(a)),
                   (-half_w * 0.9, (hub_r + radius) * 0.5 * math.cos(a), (hub_r + radius) * 0.5 * math.sin(a)), 0.05)
    for i in range(segments):
        a = 2.0 * math.pi * (i + 0.5) / segments
        m.add_box(-half_w * 0.95, radius * 0.86 * math.cos(a) - 0.05, radius * 0.86 * math.sin(a) - 0.05,
                  half_w * 0.95, radius * 0.86 * math.cos(a) + 0.05, radius * 0.86 * math.sin(a) + 0.05)
    return m


def build_home_garage() -> MeshBuilder:
    m = MeshBuilder("env.hub.home_garage", "Forest home garage bay with pitched roof and workshop annex (§12.1, §14.2)")
    # Concrete foundation slab (12m x 10m)
    m.add_box(-6.00, 0.00, -5.00, 6.00, 0.25, 5.00)
    # Left wall, right wall, rear wall (leaving front drive-in bay open)
    m.add_box(-5.80, 0.25, -4.80, -4.80, 3.80, 4.80)
    m.add_box(2.80, 0.25, -4.80, 5.80, 3.80, 4.80)
    m.add_box(-4.80, 0.25, -4.80, 2.80, 3.80, -3.80)
    # Overhead lintel beam above service bay
    m.add_box(-4.80, 3.20, 3.80, 2.80, 3.80, 4.80)
    # Pitched roof over entire structure
    m.add_prism_roof_z(-6.00, 6.00, 3.80, 5.20, -5.00, 5.00)

    # Phase E1: roof trusses, workshop windows, roller-door frame and apron ramp.
    for i in range(5):
        z = -4.60 + i * 2.30
        m.add_beam((-5.80, 4.30, z), (5.80, 4.30, z), 0.16)
        m.add_beam((-5.80, 3.80, z), (-5.80, 4.30, z), 0.12)
        m.add_beam((5.80, 3.80, z), (5.80, 4.30, z), 0.12)
    for x in (-3.60, 0.00, 3.60):
        m.add_box(x - 0.70, 1.30, 4.78, x + 0.70, 2.70, 4.84)       # bay windows
    m.add_box(-4.80, 0.00, 4.80, 2.80, 0.10, 7.40)                 # apron slab
    m.add_box(-4.60, 3.20, 4.78, 2.60, 3.32, 4.86)                 # roller door head
    return m


def build_field_camp() -> MeshBuilder:
    m = MeshBuilder("env.hub.field_camp", "Expedition field camp shelter, timber pad, supply crate and beacon mast (§12.2, §14.2)")
    # Timber deck pad (5m x 5m)
    m.add_box(-2.50, 0.00, -2.50, 2.50, 0.18, 2.50)
    # Canvas tent walls + pitched ridge roof
    m.add_box(-1.80, 0.18, -1.60, 0.60, 1.35, 1.40)
    m.add_prism_roof_z(-1.90, 0.70, 1.35, 2.25, -1.70, 1.50)
    # Camp storage locker crate
    m.add_box(1.00, 0.18, -1.20, 2.10, 0.95, 0.20)
    # Signal lantern post
    m.add_box(1.55, 0.18, 1.35, 1.85, 2.80, 1.65)

    # Phase E1: guy lines, mess table, fire ring and spares crates.
    for (x, z) in ((-2.30, -2.30), (2.30, -2.30), (2.30, 2.30), (-2.30, 2.30)):
        m.add_beam((0.0, 2.10, 0.0), (x, 0.18, z), 0.05)           # tent guys
    m.add_box(-2.10, 0.18, 0.30, -0.90, 0.72, 1.20)                # mess table
    m.add_frustum_y(0.55, 2.05, 0.18, 0.44, 0.42, 0.42, 0.30, 0.30, segments=7)   # fire ring
    for i in range(4):
        m.add_beam((0.55 + 0.12 * i, 0.20, 2.05), (0.66 + 0.12 * i, 0.52, 2.14), 0.06)
    m.add_box(1.00, 0.18, 0.30, 1.70, 0.66, 1.00)                  # spare crate
    return m


def build_landmark_watchtower() -> MeshBuilder:
    m = MeshBuilder("env.landmark.watchtower", "Forest lookout watchtower with braced legs, deck and peaked roof (§8.2, §14.2)")
    # 4 corner foundation piers + timber legs
    for sx in (-1.60, 1.20):
        for sz in (-1.60, 1.20):
            m.add_box(sx, 0.00, sz, sx + 0.40, 8.20, sz + 0.40)
    # Mid-height cross-brace collar
    m.add_box(-1.70, 4.00, -1.70, 1.70, 4.35, 1.70)
    # Observation platform deck
    m.add_box(-2.10, 8.20, -2.10, 2.10, 8.60, 2.10)
    # Lookout cabin
    m.add_box(-1.65, 8.60, -1.65, 1.65, 10.60, 1.65)
    # Pyramidal roof
    m.add_frustum_y(0.0, 0.0, 10.60, 12.00, 2.10, 2.10, 0.0, 0.0, segments=4, cap_bottom=True, cap_top=False)

    # Phase E1: stair flights, deck railing, leg cross-bracing and a mast antenna.
    m.add_stairs(-0.55, 0.55, 1.60, 0.00, 0.34, 0.52, 14, direction=1)
    m.add_railing(-2.05, 2.05, 2.05, 2.05, 8.60, height=1.00, posts=4)
    m.add_railing(-2.05, -2.05, -2.05, 2.05, 8.60, height=1.00, posts=4)
    for h in (2.10, 6.10):
        m.add_beam((-1.60, h, -1.60), (1.60, h, 1.60), 0.07)
        m.add_beam((1.60, h, -1.60), (-1.60, h, 1.60), 0.07)
    m.add_beam((0.0, 12.00, 0.0), (0.0, 14.20, 0.0), 0.05)         # antenna mast
    m.add_box(-0.30, 10.30, 1.65, 0.30, 11.10, 1.72)               # lookout window
    return m


def build_relay_tower() -> MeshBuilder:
    m = MeshBuilder("env.prop.relay_tower",
                    "Regional radio relay: four-legged tapered lattice mast with X-bracing, guy struts, "
                    "dish head and a service cabinet (§6.1, §14.2)")
    m.add_box(-1.30, 0.00, -1.30, 1.30, 0.45, 1.30)                    # anchor pad
    m.add_box(0.45, 0.45, -0.60, 1.15, 1.95, 0.60)                     # transceiver cabinet

    # Four tapered legs, in three sections, with a horizontal ring and X-bracing per bay.
    levels = (0.45, 6.00, 11.60, 17.20)
    radii = (1.45, 1.02, 0.62, 0.26)
    corners = ((-1, -1), (1, -1), (1, 1), (-1, 1))
    for i in range(len(levels) - 1):
        y0, y1 = levels[i], levels[i + 1]
        r0, r1 = radii[i], radii[i + 1]
        for (sx, sz) in corners:
            m.add_beam((sx * r0, y0, sz * r0), (sx * r1, y1, sz * r1), 0.13)
        for (sx, sz) in corners:                                       # horizontal ring
            nxt = (-sz, sx)
            m.add_beam((sx * r1, y1, sz * r1), (nxt[0] * r1, y1, nxt[1] * r1), 0.07)
        for (sx, sz) in corners:                                       # face X-bracing
            nxt = (-sz, sx)
            m.add_beam((sx * r0, y0, sz * r0), (nxt[0] * r1, y1, nxt[1] * r1), 0.055)
            m.add_beam((nxt[0] * r0, y0, nxt[1] * r0), (sx * r1, y1, sz * r1), 0.055)

    # Head: platform, dish, panel antennas on a crossarm and a lightning rod.
    m.add_box(-0.42, 17.20, -0.42, 0.42, 17.55, 0.42)
    m.add_dish(0.00, 0.00, 17.55, 1.05, 0.62, segments=10)
    m.add_beam((-1.35, 16.10, 0.0), (1.35, 16.10, 0.0), 0.09)          # crossarm
    for x in (-1.25, 1.25):
        m.add_box(x - 0.16, 15.20, -0.12, x + 0.16, 16.10, 0.12)       # panel antennas
    m.add_beam((0.00, 17.55, 0.00), (0.00, 19.70, 0.00), 0.04)         # lightning rod
    m.add_beam((0.80, 1.95, 0.0), (0.80, 16.10, 0.0), 0.06)            # feeder run

    # Four guy struts down to ground anchors — the read that says "guyed mast" at 100 m.
    for i in range(4):
        a = math.radians(45.0 + 90.0 * i)
        ca, sa = math.cos(a), math.sin(a)
        m.add_beam((0.56 * ca, 11.60, 0.56 * sa), (4.30 * ca, 0.30, 4.30 * sa), 0.075)
        m.add_box(4.30 * ca - 0.32, 0.00, 4.30 * sa - 0.32,
                  4.30 * ca + 0.32, 0.55, 4.30 * sa + 0.32)            # guy anchor block
        m.add_beam((4.30 * ca, 0.55, 4.30 * sa), (4.30 * ca, 1.05, 4.30 * sa), 0.06)

    # Service ladder up the -Z face.
    for y in (2.40, 6.40, 10.40, 14.40):
        m.add_box(-0.22, y, -1.06, 0.22, y + 0.06, -0.98)
    return m


def build_salvage_cache() -> MeshBuilder:
    m = MeshBuilder("env.prop.salvage_cache", "Weatherproof expedition salvage cache chest with skids and bevelled lid (§10.3, §14.2)")
    # Bottom runner skids
    m.add_box(-0.60, 0.00, -0.45, -0.42, 0.10, 0.45)
    m.add_box(0.42, 0.00, -0.45, 0.60, 0.10, 0.45)
    # Main crate body
    m.add_box(-0.58, 0.10, -0.42, 0.58, 0.62, 0.42)
    # Bevelled top lid
    m.add_frustum_y(0.0, 0.0, 0.62, 0.80, 0.60, 0.45, 0.50, 0.36, segments=4)

    # Phase E1: hinge straps, corner brackets, lifting handle and a stencil plate.
    for z in (-0.40, 0.40):
        m.add_box(-0.50, 0.60, z - 0.05, 0.50, 0.66, z + 0.05)     # hinge straps
    for (x, z) in ((-0.52, -0.38), (0.52, -0.38), (-0.52, 0.38), (0.52, 0.38)):
        m.add_box(x - 0.07, 0.10, z - 0.07, x + 0.07, 0.62, z + 0.07)   # corner brackets
    m.add_beam((-0.30, 0.80, 0.0), (0.30, 0.80, 0.0), 0.06)          # lid handle
    m.add_box(-0.22, 0.30, 0.42, 0.22, 0.52, 0.44)                   # stencil plate
    return m


def build_creek_gauge() -> MeshBuilder:
    m = MeshBuilder("env.prop.creek_gauge", "Hydrological ford depth gauge post with base collar and high-water fin (§5.3, §14.2)")
    # Concrete base collar
    m.add_box(-0.20, 0.00, -0.20, 0.20, 0.25, 0.20)
    # Vertical graduated post
    m.add_box(-0.08, 0.25, -0.08, 0.08, 2.40, 0.08)
    # 0.55 m baseline safe-wading indicator tick + 0.85 m snorkel tick + top marker fin
    m.add_box(-0.16, 0.52, -0.04, 0.16, 0.58, 0.04)
    m.add_box(-0.16, 0.82, -0.04, 0.16, 0.88, 0.04)
    m.add_box(-0.18, 2.10, -0.04, 0.18, 2.35, 0.04)

    # Phase E1: float arm, guy stake and a second bank of graduations.
    m.add_beam((-0.08, 1.60, 0.0), (-0.85, 0.35, 0.0), 0.05)        # float arm
    m.add_frustum_y(-0.85, 0.0, 0.00, 0.18, 0.16, 0.16, 0.10, 0.10, segments=6)   # float
    m.add_beam((0.30, 0.00, 0.30), (0.10, 0.70, 0.06), 0.05)        # guy stake
    for y in (0.35, 0.70, 1.05, 1.40, 1.75):
        m.add_box(-0.14, y, 0.04, 0.14, y + 0.05, 0.08)             # graduation ticks
    return m


def build_forest_pine() -> MeshBuilder:
    m = MeshBuilder("env.tree.forest_pine", "Conifer pine tree with tapered trunk and 3 layered foliage cones (§7.6, §14.2)")
    # Tapered trunk
    m.add_frustum_y(0.0, 0.0, 0.00, 2.60, 0.28, 0.28, 0.18, 0.18, segments=8)
    # 3 tiered foliage cones
    m.add_frustum_y(0.0, 0.0, 2.00, 4.80, 1.60, 1.60, 0.35, 0.35, segments=8)
    m.add_frustum_y(0.0, 0.0, 4.10, 6.80, 1.25, 1.25, 0.25, 0.25, segments=8)
    m.add_frustum_y(0.0, 0.0, 6.10, 8.50, 0.85, 0.85, 0.00, 0.00, segments=8, cap_top=False)

    # Phase E1: buttress roots, a fourth crown tier and side branch stubs.
    for i in range(5):
        a = 2.0 * math.pi * i / 5.0
        m.add_frustum_y(0.34 * math.cos(a), 0.34 * math.sin(a), 0.00, 0.55,
                        0.40, 0.40, 0.16, 0.16, segments=5, cap_top=False)   # root buttress
    m.add_frustum_y(0.0, 0.0, 3.30, 5.60, 1.05, 1.05, 0.30, 0.30, segments=8)   # middle tier
    for i in range(4):
        a = 2.0 * math.pi * (i + 0.5) / 4.0
        m.add_beam((0.12 * math.cos(a), 3.10, 0.12 * math.sin(a)),
                   (0.85 * math.cos(a), 2.40, 0.85 * math.sin(a)), 0.06)        # branch stub
    return m


def build_granite_outcrop() -> MeshBuilder:
    m = MeshBuilder("env.rock.granite_outcrop", "Faceted granite boulder outcrop with shoulder slab (§7.6, §14.2)")
    # Main faceted boulder body
    m.add_frustum_y(-0.15, 0.05, 0.00, 1.15, 1.25, 1.15, 0.95, 0.85, segments=7)
    m.add_frustum_y(-0.10, 0.05, 1.15, 1.80, 0.95, 0.85, 0.32, 0.28, segments=7)
    # Secondary low shoulder boulder
    m.add_frustum_y(0.65, -0.25, 0.00, 0.85, 0.75, 0.70, 0.35, 0.30, segments=6)

    # Phase E1: fracture cracks, a talus chip and a moss cap slab.
    m.add_beam((-1.05, 0.55, 0.60), (0.85, 1.35, 0.30), 0.05)       # crack line
    m.add_beam((-0.60, 1.20, -0.75), (0.45, 1.75, -0.35), 0.04)
    m.add_frustum_y(1.55, 0.55, 0.00, 0.42, 0.40, 0.36, 0.18, 0.16, segments=5)   # talus chip
    m.add_frustum_y(-0.15, 0.05, 1.70, 1.92, 0.62, 0.56, 0.30, 0.26, segments=6)  # moss cap
    return m


def build_mule_chassis() -> MeshBuilder:
    m = MeshBuilder("veh.mule.m2.chassis", "Mule M2 4x4 heavy cargo utility truck chassis and staked flatbed (§4.2, §10.1)")
    # Heavy ladder frame + side steps (datum Y=0 at lower frame rail, 1.96m wide x 4.60m long)
    m.add_box(-0.98, 0.00, -2.30, 0.98, 0.52, 2.30)
    # Forward engine nose & radiator grille
    m.add_box(-0.92, 0.52, 1.05, 0.92, 1.02, 2.22)
    # Heavy steel front bumper
    m.add_box(-0.98, 0.14, 2.20, 0.98, 0.46, 2.35)
    # Forward crew cab
    m.add_box(-0.94, 0.52, -0.15, 0.94, 1.52, 1.05)
    # Headache rack behind cab
    m.add_box(-0.96, 0.52, -0.28, 0.96, 1.56, -0.15)
    # Long cargo flatbed deck + left/right stake sideboards + tailgate
    m.add_box(-0.98, 0.52, -2.30, -0.84, 0.96, -0.28)
    m.add_box(0.84, 0.52, -2.30, 0.98, 0.96, -0.28)
    m.add_box(-0.84, 0.52, -2.30, 0.84, 0.88, -2.16)

    # ---- Phase E1 detail: fender flares, stake posts, bed straps, loading ramp ----
    for z in (1.55, -1.55):
        for x0, x1 in ((-1.12, -0.86), (0.86, 1.12)):
            m.add_arch_band(x0, x1, 0.42, z, 0.44, 0.58, segments=5, start_deg=-90.0, end_deg=90.0)
    for z in (-0.55, -1.10, -1.65, -2.10):                         # stake pockets along the flatbed
        m.add_box(-1.00, 0.96, z - 0.06, -0.86, 1.58, z + 0.06)
        m.add_box(0.86, 0.96, z - 0.06, 1.00, 1.58, z + 0.06)
    for x in (-0.55, 0.00, 0.55):                                  # load straps over the bed
        m.add_beam((x, 0.96, -2.20), (x, 0.96, -0.40), 0.05)
    m.add_prism_roof_z(-0.70, 0.70, 0.00, 0.52, -2.95, -2.30)      # tail loading ramp
    m.add_box(-1.06, 1.20, 0.90, -0.94, 1.44, 1.02)                # mirror post, left
    m.add_box(0.94, 1.20, 0.90, 1.06, 1.44, 1.02)                  # mirror post, right
    return m


def build_lynx_chassis() -> MeshBuilder:
    m = MeshBuilder("veh.lynx.l3.chassis", "Lynx L3 agile technical rock crawler with tubular roll cage (§4.2, §10.1)")
    # High-clearance boat-sided tub (datum Y=0 at skidplate bottom, 1.84m wide x 3.60m long)
    m.add_box(-0.92, 0.00, -1.80, 0.92, 0.46, 1.80)
    # Tapered front hood
    m.add_box(-0.76, 0.46, 0.55, 0.76, 0.84, 1.72)
    # Stubby rock-crawler winch bumper + stinger bar
    m.add_box(-0.68, 0.18, 1.72, 0.68, 0.48, 1.86)
    # Cockpit lower tub
    m.add_box(-0.86, 0.46, -0.65, 0.86, 0.92, 0.55)
    # Left & right roll-cage side rails + overhead canopy bar
    m.add_box(-0.86, 0.92, -0.65, -0.72, 1.38, 0.45)
    m.add_box(0.72, 0.92, -0.65, 0.86, 1.38, 0.45)
    m.add_box(-0.86, 1.28, -0.65, 0.86, 1.40, 0.45)
    # Rear spare-tire carrier deck
    m.add_box(-0.78, 0.46, -1.80, 0.78, 0.78, -0.65)

    # ---- Phase E1 detail: arch flares, cage diagonals, light bar, tow hooks ----
    for z in (1.28, -1.28):
        for x0, x1 in ((-1.06, -0.80), (0.80, 1.06)):
            m.add_arch_band(x0, x1, 0.40, z, 0.42, 0.56, segments=5, start_deg=-90.0, end_deg=90.0)
    m.add_beam((-0.80, 0.94, 0.30), (0.80, 1.36, -0.55), 0.07)     # cage diagonal
    m.add_beam((0.80, 0.94, 0.30), (-0.80, 1.36, -0.55), 0.07)
    m.add_box(-0.62, 1.40, -0.05, 0.62, 1.52, 0.10)                # roof light bar
    for x in (-0.42, 0.42):                                        # recovery hooks
        m.add_beam((x, 0.30, 1.86), (x, 0.30, 2.06), 0.09)
    m.add_arch_band(-0.16, 0.16, 0.34, -1.72, 0.15, 0.32, segments=8, start_deg=0.0, end_deg=360.0)
    return m


def build_atlas_chassis() -> MeshBuilder:
    m = MeshBuilder("veh.atlas.a4.chassis", "Atlas A4 long-range expedition rig with cab-over nose and service canopy (§4.2, §10.1)")
    # Deep reinforced expedition chassis frame (datum Y=0, 2.20m wide x 5.20m long)
    m.add_box(-1.10, 0.00, -2.60, 1.10, 0.58, 2.60)
    # Cab-over forward control cabin
    m.add_box(-1.06, 0.58, 0.85, 1.06, 1.88, 2.52)
    # Heavy expedition bullbar + winch housing
    m.add_box(-1.10, 0.16, 2.52, 1.10, 0.62, 2.68)
    # Twin side saddle fuel tanks
    m.add_box(-1.14, 0.18, -0.35, -0.92, 0.54, 0.75)
    m.add_box(0.92, 0.18, -0.35, 1.14, 0.54, 0.75)
    # Rear enclosed expedition module / service canopy with bevelled roof
    m.add_box(-1.08, 0.58, -2.55, 1.08, 1.76, 0.70)
    m.add_prism_roof_z(-1.08, 1.08, 1.76, 2.02, -2.55, 0.70)
    # Roof beacon & sensor bar above cab
    m.add_box(-0.85, 1.88, 1.15, 0.85, 2.04, 2.15)

    # ---- Phase E1 detail: arch flares, roof rack, service ladder, awning rail, spare pair ----
    for z in (1.75, -1.75):
        for x0, x1 in ((-1.24, -0.98), (0.98, 1.24)):
            m.add_arch_band(x0, x1, 0.46, z, 0.48, 0.62, segments=5, start_deg=-90.0, end_deg=90.0)
    for z in (-2.30, -1.35, -0.40):                                # roof rack cross bars
        m.add_beam((-1.00, 2.06, z), (1.00, 2.06, z), 0.09)
    m.add_beam((-1.00, 2.06, -2.50), (-1.00, 2.06, 0.30), 0.08)    # rack side rails
    m.add_beam((1.00, 2.06, -2.50), (1.00, 2.06, 0.30), 0.08)
    for i in range(5):                                             # service ladder rungs
        m.add_box(1.06, 0.85 + i * 0.24, -2.10, 1.16, 0.91 + i * 0.24, -1.40)
    m.add_beam((1.18, 1.92, -2.50), (1.18, 1.92, 0.40), 0.06)      # awning rail
    for x in (-0.55, 0.55):                                        # twin rear spare wheels
        m.add_arch_band(x - 0.14, x + 0.14, 0.36, -2.72, 0.16, 0.34, segments=8, start_deg=0.0, end_deg=360.0)
    return m


def build_timber_bridge_span() -> MeshBuilder:
    m = MeshBuilder("env.landmark.bridge_span", "Timber creek crossing bridge with stone abutments, stringers and wheel curbs (§6.2, §8.2)")
    # Near and far stone abutments (-Z and +Z ends, 10m total span)
    m.add_box(-2.40, 0.00, -5.00, 2.40, 1.10, -3.80)
    m.add_box(-2.40, 0.00, 3.80, 2.40, 1.10, 5.00)
    # Center creek pier
    m.add_box(-2.10, 0.00, -0.45, 2.10, 1.10, 0.45)
    # Timber plank deck
    m.add_box(-2.30, 1.10, -4.80, 2.30, 1.32, 4.80)
    # Left & right heavy timber wheel guard curbs
    m.add_box(-2.30, 1.32, -4.80, -1.95, 1.62, 4.80)
    m.add_box(1.95, 1.32, -4.80, 2.30, 1.62, 4.80)
    # Approach ramps at -Z and +Z ends
    m.add_prism_roof_z(-2.30, 2.30, 0.00, 1.10, -5.80, -4.80)
    m.add_prism_roof_z(-2.30, 2.30, 0.00, 1.10, 4.80, 5.80)

    # Phase E1: truss diagonals under the deck, deck plank seams and post railings.
    for i in range(6):
        z0 = -4.40 + i * 1.47
        m.add_beam((-2.05, 0.30, z0), (-2.05, 1.10, z0 + 1.10), 0.09)
        m.add_beam((2.05, 0.30, z0), (2.05, 1.10, z0 + 1.10), 0.09)
    for i in range(12):
        z = -4.70 + i * 0.78
        m.add_box(-2.28, 1.32, z, 2.28, 1.36, z + 0.06)             # plank seams
    m.add_railing(-2.12, -4.70, -2.12, 4.70, 1.62, height=0.95, posts=5)
    m.add_railing(2.12, -4.70, 2.12, 4.70, 1.62, height=0.95, posts=5)
    return m


def build_city_overpass() -> MeshBuilder:
    m = MeshBuilder("env.landmark.city_overpass", "Ruined city concrete highway overpass pier, crosshead and broken deck (§6.2, §8.2)")
    # Wide reinforced concrete footing pad
    m.add_box(-3.20, 0.00, -2.20, 3.20, 0.55, 2.20)
    # Twin octagonal concrete support columns
    m.add_frustum_y(-1.85, 0.0, 0.55, 5.40, 0.65, 0.65, 0.58, 0.58, segments=8)
    m.add_frustum_y(1.85, 0.0, 0.55, 5.40, 0.65, 0.65, 0.58, 0.58, segments=8)
    # Hammerhead pier cap / crossbeam
    m.add_box(-4.20, 5.40, -1.25, 4.20, 6.20, 1.25)
    # Cantilevered broken highway deck slab + jersey barriers
    m.add_box(-4.40, 6.20, -4.50, 4.40, 6.65, 4.50)
    m.add_box(-4.40, 6.65, -4.50, -3.95, 7.35, 4.50)
    m.add_box(3.95, 6.65, -4.50, 4.40, 7.35, 4.50)

    # Phase E1: pier rebar stubs, deck transverse beams and a broken parapet edge.
    for i in range(5):
        z = -4.20 + i * 2.10
        m.add_box(-4.40, 6.10, z - 0.12, 4.40, 6.24, z + 0.12)      # transverse beams
    for i in range(6):
        m.add_beam((-3.60 + i * 1.44, 7.35, 4.50), (-3.60 + i * 1.44, 7.90, 4.50), 0.05)   # rebar
    m.add_box(-4.40, 6.65, 4.30, -0.90, 7.55, 4.50)                 # broken parapet
    m.add_box(-3.20, 0.00, -2.20, 3.20, 0.18, -0.60)                # scour apron
    return m


def build_fuel_depot_tank() -> MeshBuilder:
    m = MeshBuilder("env.prop.fuel_depot_tank", "Garage fuel reserve tank on concrete containment pad and cradles (§10.3, §12.1)")
    # Bunded concrete containment base pad
    m.add_box(-1.35, 0.00, -2.10, 1.35, 0.22, 2.10)
    # Front and rear saddle cradles
    m.add_box(-0.95, 0.22, -1.35, 0.95, 0.72, -0.95)
    m.add_box(-0.95, 0.22, 0.95, 0.95, 0.72, 1.35)
    # Elevated tank body (octagonal horizontal-style tank block + top fill turret + pump cabinet)
    m.add_box(-0.90, 0.65, -1.75, 0.90, 1.95, 1.75)
    m.add_frustum_y(0.0, 0.0, 1.95, 2.25, 0.32, 0.32, 0.28, 0.28, segments=6)
    m.add_box(-0.45, 0.22, 1.75, 0.45, 1.35, 2.05)

    # Phase E1: service ladder, guard rail ring, outlet pipe and hazard plinth.
    for i in range(7):
        m.add_box(1.55, 0.60 + i * 0.55, -0.10, 1.72, 0.66 + i * 0.55, 0.10)   # ladder rungs
    m.add_frustum_y(0.0, 0.0, 4.20, 4.45, 1.70, 1.70, 1.70, 1.70, segments=10)  # top guard ring
    m.add_beam((-1.70, 1.05, 0.0), (-2.40, 0.35, 0.0), 0.12)        # outlet pipe
    m.add_box(-2.55, 0.00, -0.30, -2.15, 0.40, 0.30)                # valve block
    m.add_frustum_y(0.0, 0.0, 0.00, 0.35, 1.95, 1.95, 1.90, 1.90, segments=10)  # plinth ring
    return m


def build_winch_anchor_bollard() -> MeshBuilder:
    m = MeshBuilder("env.prop.winch_anchor_bollard", "Anchored steel winch recovery bollard with base flange and top cap (§5.2, §14.2)")
    # Heavy bolted steel base plate on ground datum Y=0
    m.add_box(-0.38, 0.00, -0.38, 0.38, 0.12, 0.38)
    # Main cylindrical steel bollard post
    m.add_frustum_y(0.0, 0.0, 0.12, 0.92, 0.18, 0.18, 0.16, 0.16, segments=8)
    # Flared cable-retaining crown cap + cross pin
    m.add_frustum_y(0.0, 0.0, 0.92, 1.10, 0.23, 0.23, 0.19, 0.19, segments=8)
    m.add_box(-0.28, 0.68, -0.05, 0.28, 0.78, 0.05)

    # Phase E1: base plate anchor bolts, cable eye and hazard chevron plate.
    for (x, z) in ((-0.42, -0.42), (0.42, -0.42), (-0.42, 0.42), (0.42, 0.42)):
        m.add_box(x - 0.07, 0.16, z - 0.07, x + 0.07, 0.34, z + 0.07)   # anchor bolts
    m.add_arch_band(-0.10, 0.10, 0.62, 0.30, 0.14, 0.30, segments=8, start_deg=0.0, end_deg=360.0)   # cable eye
    m.add_box(-0.55, 0.16, 0.52, 0.55, 0.70, 0.58)                  # hazard plate
    return m


def build_trail_cairn_marker() -> MeshBuilder:
    m = MeshBuilder("env.prop.trail_cairn_marker", "Stacked stone frontier route cairn with survey flag pole (§8.2, §14.2)")
    # 3 stacked tapered stone tiers from Y=0
    m.add_frustum_y(0.0, 0.0, 0.00, 0.42, 0.62, 0.58, 0.48, 0.45, segments=7)
    m.add_frustum_y(0.02, -0.01, 0.42, 0.78, 0.44, 0.42, 0.31, 0.29, segments=7)
    m.add_frustum_y(-0.01, 0.02, 0.78, 1.06, 0.27, 0.25, 0.14, 0.13, segments=6)
    # Timber survey stake & high-visibility pennant board
    m.add_box(-0.04, 1.00, -0.04, 0.04, 1.95, 0.04)
    m.add_box(0.04, 1.62, -0.02, 0.38, 1.90, 0.02)

    # Phase E1: extra stacked stones, a route flag and a small plaque.
    m.add_frustum_y(0.05, -0.05, 0.44, 0.72, 0.34, 0.32, 0.26, 0.24, segments=6)
    m.add_frustum_y(-0.04, 0.06, 0.72, 0.94, 0.24, 0.22, 0.16, 0.15, segments=5)
    m.add_beam((0.30, 0.20, 0.0), (0.30, 1.55, 0.0), 0.05)          # flag pole
    m.add_box(0.30, 1.15, 0.0, 0.72, 1.50, 0.04)                    # flag
    m.add_box(-0.18, 0.44, 0.26, 0.18, 0.60, 0.30)                  # plaque
    return m


def build_wetland_cypress() -> MeshBuilder:
    m = MeshBuilder("env.tree.wetland_cypress", "Wetlands bald cypress with fluted buttress base and wide canopy (§6.2, §7.6)")
    # Fluted swollen buttress base (Y=0) + tapered trunk
    m.add_frustum_y(0.0, 0.0, 0.00, 1.40, 0.68, 0.68, 0.32, 0.32, segments=8)
    m.add_frustum_y(0.0, 0.0, 1.40, 4.20, 0.32, 0.32, 0.20, 0.20, segments=8)
    # Broad flat-topped wetland canopy tiers
    m.add_frustum_y(0.0, 0.0, 3.60, 5.40, 2.10, 2.10, 1.55, 1.55, segments=8)
    m.add_frustum_y(0.15, -0.10, 5.10, 6.70, 1.45, 1.45, 0.65, 0.65, segments=8)

    # Phase E1: flared buttress roots, a fourth crown tier and hanging moss strands.
    for i in range(5):
        a = 2.0 * math.pi * i / 5.0
        m.add_frustum_y(0.42 * math.cos(a), 0.42 * math.sin(a), 0.00, 0.85,
                        0.50, 0.50, 0.22, 0.22, segments=5, cap_top=False)
    m.add_frustum_y(0.0, 0.0, 4.60, 6.90, 1.05, 1.05, 0.22, 0.22, segments=8)
    for i in range(6):
        a = 2.0 * math.pi * i / 6.0
        m.add_beam((1.10 * math.cos(a), 5.20, 1.10 * math.sin(a)),
                   (1.30 * math.cos(a), 2.60, 1.30 * math.sin(a)), 0.04)   # hanging moss
    return m


def build_canyon_hoodoo() -> MeshBuilder:
    m = MeshBuilder("env.rock.canyon_hoodoo", "Stratified red canyon sandstone hoodoo spire with overhang caprock (§6.2, §7.6)")
    # Pedestal talus base (Y=0)
    m.add_frustum_y(0.0, 0.0, 0.00, 1.10, 1.35, 1.20, 0.82, 0.75, segments=7)
    # Eroded narrow neck
    m.add_frustum_y(0.03, -0.02, 1.10, 2.35, 0.82, 0.75, 0.52, 0.48, segments=7)
    # Wider stratified caprock overhang + crown
    m.add_frustum_y(0.0, 0.02, 2.35, 3.15, 0.96, 0.88, 0.74, 0.68, segments=7)
    m.add_frustum_y(-0.02, 0.0, 3.15, 3.65, 0.74, 0.68, 0.28, 0.24, segments=7)

    # Phase E1: cap rock, erosion bands and two smaller sibling stacks.
    m.add_frustum_y(0.0, 0.0, 3.10, 3.55, 0.62, 0.58, 0.78, 0.72, segments=7)   # hard cap rock
    for y in (0.80, 1.60, 2.40):
        m.add_frustum_y(0.0, 0.0, y, y + 0.14, 0.66, 0.62, 0.68, 0.64, segments=7)
    m.add_frustum_y(0.95, 0.75, 0.00, 1.35, 0.34, 0.32, 0.18, 0.17, segments=6)
    m.add_frustum_y(-0.85, -0.60, 0.00, 0.95, 0.28, 0.26, 0.14, 0.13, segments=6)
    return m


def _build_wheel_mesh(asset_id: str, description: str, radius: float, hub_r: float, half_w: float, segments: int = 12) -> MeshBuilder:
    m = MeshBuilder(asset_id, description)
    ring_l, ring_r, hub_l, hub_r_pts = [], [], [], []
    for i in range(segments):
        a = 2.0 * math.pi * i / segments
        y = radius * math.cos(a)
        z = radius * math.sin(a)
        hy = hub_r * math.cos(a)
        hz = hub_r * math.sin(a)
        ring_l.append((-half_w, y, z))
        ring_r.append((half_w, y, z))
        hub_l.append((-half_w * 0.85, hy, hz))
        hub_r_pts.append((half_w * 0.85, hy, hz))

    for i in range(segments):
        nxt = (i + 1) % segments
        m.add_quad(ring_l[i], ring_r[i], ring_r[nxt], ring_l[nxt])
        m.add_quad(hub_l[i], ring_l[i], ring_l[nxt], hub_l[nxt])
        m.add_triangle((-half_w * 0.85, 0.0, 0.0), hub_l[i], hub_l[nxt])
        m.add_quad(ring_r[i], hub_r_pts[i], hub_r_pts[nxt], ring_r[nxt])
        m.add_triangle((half_w * 0.85, 0.0, 0.0), hub_r_pts[nxt], hub_r_pts[i])

    # Phase E1: multi-spoke rims and tread lugs. Every addition is mirrored about Y, so the
    # axle_center pivot convention (symmetric Y bounds) still holds.
    spokes = 6
    mid_r = (hub_r + radius) * 0.5
    for i in range(spokes):
        a = 2.0 * math.pi * i / spokes
        m.add_beam((half_w * 0.85, hub_r * math.cos(a), hub_r * math.sin(a)),
                   (half_w * 0.9, mid_r * math.cos(a), mid_r * math.sin(a)), radius * 0.09)
        m.add_beam((-half_w * 0.85, hub_r * math.cos(a), hub_r * math.sin(a)),
                   (-half_w * 0.9, mid_r * math.cos(a), mid_r * math.sin(a)), radius * 0.09)
    for i in range(segments):
        a = 2.0 * math.pi * (i + 0.5) / segments
        lug_half = radius * 0.10
        m.add_box(-half_w * 0.92, radius * 0.88 * math.cos(a) - lug_half, radius * 0.88 * math.sin(a) - lug_half,
                  half_w * 0.92, radius * 0.88 * math.cos(a) + lug_half, radius * 0.88 * math.sin(a) + lug_half)
    return m


def build_mule_wheel() -> MeshBuilder:
    return _build_wheel_mesh(
        "veh.mule.m2.wheel",
        "Mule M2 heavy-duty cargo truck tire and steel rim, 0.42 m radius, axle-centered (§4.2, §14.3)",
        radius=0.42,
        hub_r=0.23,
        half_w=0.16,
        segments=12,
    )


def build_lynx_wheel() -> MeshBuilder:
    return _build_wheel_mesh(
        "veh.lynx.l3.wheel",
        "Lynx L3 beadlock crawler tire and rim, 0.40 m radius, axle-centered (§4.2, §14.3)",
        radius=0.40,
        hub_r=0.21,
        half_w=0.15,
        segments=12,
    )


def build_atlas_wheel() -> MeshBuilder:
    return _build_wheel_mesh(
        "veh.atlas.a4.wheel",
        "Atlas A4 deep-lug expedition tire and planetary hub, 0.48 m radius, axle-centered (§4.2, §14.3)",
        radius=0.48,
        hub_r=0.26,
        half_w=0.19,
        segments=12,
    )


def build_outpost_garage() -> MeshBuilder:
    m = MeshBuilder("env.hub.outpost_garage", "Regional biome outpost garage bay with Quonset-style arched roof and loading dock (§12.1, §14.2)")
    # Raised reinforced concrete apron slab (10m x 9m)
    m.add_box(-5.00, 0.00, -4.50, 5.00, 0.24, 4.50)
    # Left tool bay wall, right logistics wall, rear bulkhead
    m.add_box(-4.80, 0.24, -4.30, -3.70, 3.40, 4.30)
    m.add_box(2.40, 0.24, -4.30, 4.80, 3.40, 4.30)
    m.add_box(-3.70, 0.24, -4.30, 2.40, 3.40, -3.40)
    # Side cargo loading dock platform + awning
    m.add_box(4.80, 0.00, -2.20, 6.10, 0.85, 2.20)
    # Bevelled industrial roof + ridge vent
    m.add_prism_roof_z(-5.10, 5.10, 3.40, 4.55, -4.50, 4.50)
    m.add_box(-0.55, 4.40, -2.50, 0.55, 4.85, 2.50)

    # Phase E1: roof truss line, service windows, fuel pumps and a pylon sign.
    for i in range(4):
        z = -3.60 + i * 2.40
        m.add_beam((-5.20, 4.05, z), (5.20, 4.05, z), 0.14)
    for x in (-3.10, 0.00, 3.10):
        m.add_box(x - 0.60, 1.45, 3.42, x + 0.60, 2.55, 3.48)
    for x in (-1.60, 1.60):                                         # fuel pumps
        m.add_box(x - 0.32, 0.20, 5.40, x + 0.32, 1.55, 6.00)
        m.add_box(x - 0.40, 1.55, 5.34, x + 0.40, 1.72, 6.06)
    m.add_box(-6.20, 0.00, 4.60, 6.20, 0.16, 7.20)                  # forecourt slab
    m.add_beam((5.60, 0.00, 6.40), (5.60, 3.20, 6.40), 0.12)        # pylon sign post
    m.add_box(4.90, 3.20, 6.30, 6.30, 4.10, 6.50)                   # pylon sign
    return m


def build_highland_observatory() -> MeshBuilder:
    m = MeshBuilder("env.landmark.highland_observatory",
                    "Highland ridge weather observatory: stone plinth, collared observation drum, "
                    "ribbed observatory dome with an open slit and an anemometer mast (§6.2, §8.2)")
    # Octagonal stone plinth, collar course and instrument drum (Y=0 datum).
    m.add_frustum_y(0.0, 0.0, 0.00, 1.20, 3.40, 3.40, 3.10, 3.10, segments=8)
    m.add_frustum_y(0.0, 0.0, 1.20, 1.60, 3.22, 3.22, 3.00, 3.00, segments=8)
    m.add_frustum_y(0.0, 0.0, 1.60, 3.60, 2.65, 2.65, 2.65, 2.65, segments=8)
    for i in range(3):
        a = math.radians(120.0 * i)
        m.add_box(2.60 * math.cos(a) - 0.12, 2.10, 2.60 * math.sin(a) - 0.12,
                  2.60 * math.cos(a) + 0.12, 2.95, 2.60 * math.sin(a) + 0.12)   # louvre ribs

    # Observation deck ring and handrail — the first unmistakable band of the silhouette.
    m.add_frustum_y(0.0, 0.0, 3.60, 3.95, 3.15, 3.15, 3.15, 3.15, segments=8)
    deck = [(3.05 * math.cos(math.radians(90.0 * i + 45.0)),
             3.05 * math.sin(math.radians(90.0 * i + 45.0))) for i in range(4)]
    for i in range(4):
        x0, z0 = deck[i]
        x1, z1 = deck[(i + 1) % 4]
        m.add_railing(x0, z0, x1, z1, 3.95, height=1.00, posts=2)

    # Dome: collared hemisphere in five ribbed rings.
    m.add_frustum_y(0.0, 0.0, 3.95, 4.20, 2.76, 2.76, 2.70, 2.70, segments=8)
    rings = ((4.20, 5.10, 2.70, 2.36), (5.10, 5.95, 2.36, 1.92), (5.95, 6.70, 1.92, 1.35),
             (6.70, 7.30, 1.35, 0.78), (7.30, 7.62, 0.78, 0.00))
    for (y0, y1, r0, r1) in rings:
        m.add_frustum_y(0.0, 0.0, y0, y1, r0, r0, r1, r1, segments=8, cap_top=(r1 > 1e-5))
    for i in range(4):                                  # four meridian ribs hugging the shell
        a = math.radians(90.0 * i + 45.0)
        ca, sa = math.cos(a), math.sin(a)
        m.add_beam((2.66 * ca, 4.22, 2.66 * sa), (1.90 * ca, 5.92, 1.90 * sa), 0.06)
        m.add_beam((1.90 * ca, 5.92, 1.90 * sa), (0.70 * ca, 7.32, 0.70 * sa), 0.055)

    # Telescope slit: a raised double lip along the +X meridian, open at the crown.
    for side in (-0.28, 0.28):
        m.add_beam((2.84, 4.28, side), (1.96, 5.96, side), 0.16)
        m.add_beam((1.96, 5.96, side), (0.76, 7.36, side), 0.14)

    # Anemometer mast, three cups and a lightning rod on the crown.
    m.add_frustum_y(0.0, 0.0, 7.55, 10.10, 0.075, 0.075, 0.045, 0.045, segments=6)
    for i in range(3):
        a = math.radians(120.0 * i)
        ca, sa = math.cos(a), math.sin(a)
        m.add_beam((0.0, 9.95, 0.0), (0.60 * ca, 9.95, 0.60 * sa), 0.035)
        m.add_box(0.60 * ca - 0.11, 9.82, 0.60 * sa - 0.11,
                  0.60 * ca + 0.11, 10.12, 0.60 * sa + 0.11)             # anemometer cups
    m.add_beam((0.0, 10.10, 0.0), (0.0, 11.30, 0.0), 0.03)               # lightning rod

    # Entry vestibule on the -Z side, with a short external stair up to the deck.
    m.add_box(-1.05, 0.00, -3.80, 1.05, 2.55, -2.40)
    m.add_box(-1.20, 2.55, -3.95, 1.20, 2.78, -2.30)                     # vestibule canopy
    m.add_stairs(-0.75, 0.75, 1.40, 0.00, 0.42, 0.60, 9, direction=1)
    for x in (-0.82, 0.82):
        m.add_beam((x, 0.00, 1.25), (x, 3.78, 6.90), 0.08)               # stair stringers
    return m


def build_wetland_pump_station() -> MeshBuilder:
    m = MeshBuilder("env.landmark.wetland_pump_station", "Wetlands flood-control sluice gate, pump house and intake manifolds (§6.2, §8.2)")
    # Concrete sluice headwall & basin deck (Y=0)
    m.add_box(-3.60, 0.00, -2.80, 3.60, 0.90, 2.80)
    # Elevated pump control room
    m.add_box(-2.40, 0.90, -2.20, 1.60, 3.50, 1.40)
    m.add_prism_roof_z(-2.55, 1.75, 3.50, 4.30, -2.35, 1.55)
    # Twin vertical intake standpipes + discharge header
    m.add_frustum_y(2.35, -0.95, 0.90, 3.80, 0.48, 0.48, 0.48, 0.48, segments=8)
    m.add_frustum_y(2.35, 0.95, 0.90, 3.80, 0.48, 0.48, 0.48, 0.48, segments=8)
    m.add_box(1.60, 2.60, -1.25, 2.95, 3.20, 1.25)

    # Phase E1: intake pipes, valve wheels, walkway railings and a roof truss.
    for x in (-1.35, 1.35):
        m.add_frustum_y(x, 0.0, 0.00, 1.20, 0.30, 0.30, 0.30, 0.30, segments=8)   # intake pipes
        m.add_frustum_y(x, 0.0, 1.20, 1.30, 0.42, 0.42, 0.42, 0.42, segments=8)   # flanges
    m.add_arch_band(-0.10, 0.10, 1.90, 0.0, 0.18, 0.34, segments=8, start_deg=0.0, end_deg=360.0)   # valve wheel
    m.add_railing(-3.10, 1.65, 3.10, 1.65, 2.10, height=0.95, posts=4)           # walkway rail
    for i in range(4):
        m.add_beam((-3.00 + i * 2.00, 3.60, -1.20), (-3.00 + i * 2.00, 3.60, 1.20), 0.09)   # roof truss
    return m


def build_solar_beacon_pod() -> MeshBuilder:
    m = MeshBuilder("env.prop.solar_beacon_pod", "Autonomous field telemetry pod with tripod base, battery box and solar wing (§8.2, §9.1)")
    # Weighted hexagonal tripod footpad (Y=0)
    m.add_frustum_y(0.0, 0.0, 0.00, 0.22, 0.72, 0.72, 0.52, 0.52, segments=6)
    # Insulated battery & logger enclosure
    m.add_box(-0.36, 0.22, -0.32, 0.36, 0.86, 0.32)
    # Sensor mast
    m.add_box(-0.07, 0.86, -0.07, 0.07, 2.45, 0.07)
    # Tilted solar array panel wing + top strobe head
    m.add_box(-0.68, 1.55, -0.42, 0.68, 1.68, 0.42)
    m.add_frustum_y(0.0, 0.0, 2.45, 2.72, 0.14, 0.14, 0.08, 0.08, segments=6)

    # Phase E1: tilted solar panel, tripod legs and a sensor antenna.
    m.add_beam((-0.70, 0.55, -0.55), (-0.55, 0.00, -0.70), 0.05)
    m.add_beam((0.70, 0.55, -0.55), (0.55, 0.00, -0.70), 0.05)
    m.add_beam((0.00, 0.55, 0.70), (0.00, 0.00, 0.85), 0.05)
    m.add_box(-0.80, 0.55, -0.45, 0.80, 0.62, 0.55)                 # panel frame
    m.add_box(-0.74, 0.62, -0.40, 0.74, 0.66, 0.50)                 # panel face
    m.add_beam((0.0, 0.95, 0.0), (0.0, 1.60, 0.0), 0.03)            # antenna
    m.add_frustum_y(0.0, 0.0, 1.60, 1.72, 0.10, 0.10, 0.03, 0.03, segments=5)
    return m


def build_cargo_pallet_stack() -> MeshBuilder:
    m = MeshBuilder("env.prop.cargo_pallet_stack", "Timber logistics pallet with strapped supply cases and fuel jerrycans (§10.3, §12.3)")
    # Standard 1.4m x 1.2m timber forklift pallet runners & deck (Y=0)
    m.add_box(-0.70, 0.00, -0.60, -0.52, 0.10, 0.60)
    m.add_box(-0.09, 0.00, -0.60, 0.09, 0.10, 0.60)
    m.add_box(0.52, 0.00, -0.60, 0.70, 0.10, 0.60)
    m.add_box(-0.70, 0.10, -0.60, 0.70, 0.16, 0.60)
    # Lower heavy equipment case + upper ration/parts crates + jerrycan pair
    m.add_box(-0.64, 0.16, -0.54, 0.18, 0.74, 0.54)
    m.add_box(-0.58, 0.74, -0.48, 0.12, 1.18, 0.18)
    m.add_box(0.22, 0.16, -0.50, 0.64, 0.68, -0.04)
    m.add_box(0.22, 0.16, 0.04, 0.64, 0.68, 0.50)

    # Phase E1: banded strapping, corner posts and a second stacked pallet.
    for x in (-0.55, 0.00, 0.55):
        m.add_box(x - 0.05, 0.10, -0.62, x + 0.05, 0.62, -0.55)     # straps
        m.add_box(x - 0.05, 0.10, 0.55, x + 0.05, 0.62, 0.62)
    for (x, z) in ((-0.62, -0.55), (0.62, -0.55), (-0.62, 0.55), (0.62, 0.55)):
        m.add_box(x - 0.06, 0.10, z - 0.06, x + 0.06, 0.70, z + 0.06)   # corner posts
    m.add_box(-0.52, 0.62, -0.46, 0.52, 0.78, 0.46)                 # upper crate
    m.add_box(-0.46, 0.78, -0.40, 0.46, 0.90, 0.40)
    return m


def build_highland_larch() -> MeshBuilder:
    m = MeshBuilder("env.tree.highland_larch", "Windswept subalpine highland larch with gnarly trunk and asymmetric crown (§6.2, §7.6)")
    # Root flare & leaning subalpine trunk (Y=0)
    m.add_frustum_y(0.0, 0.0, 0.00, 1.80, 0.34, 0.34, 0.21, 0.21, segments=7)
    m.add_frustum_y(0.10, 0.05, 1.80, 3.90, 0.21, 0.21, 0.13, 0.13, segments=7)
    # Windswept needle clusters shifted slightly leeward (+X/+Z)
    m.add_frustum_y(0.18, 0.08, 2.40, 4.60, 1.35, 1.15, 0.42, 0.36, segments=7)
    m.add_frustum_y(0.26, 0.12, 4.10, 6.10, 1.05, 0.90, 0.28, 0.24, segments=7)
    m.add_frustum_y(0.32, 0.15, 5.60, 7.20, 0.68, 0.58, 0.00, 0.00, segments=7, cap_top=False)

    # Phase E1: swept crown bias, a fourth tier and a leaning trunk segment.
    m.add_beam((0.0, 2.60, 0.0), (0.45, 4.20, 0.20), 0.16)          # leaning upper trunk
    m.add_frustum_y(0.55, 0.25, 3.90, 6.20, 1.30, 1.20, 0.55, 0.50, segments=7)
    m.add_frustum_y(0.80, 0.35, 5.60, 7.60, 0.90, 0.85, 0.25, 0.22, segments=7)
    for i in range(3):
        a = math.radians(200.0 + i * 40.0)
        m.add_beam((0.10 * math.cos(a), 3.40, 0.10 * math.sin(a)),
                   (1.05 * math.cos(a), 2.50, 1.05 * math.sin(a)), 0.05)
    return m


def build_basalt_column_cluster() -> MeshBuilder:
    m = MeshBuilder("env.rock.basalt_column_cluster", "Hexagonal highland volcanic basalt column cluster (§6.2, §7.6)")
    # Central tall hexagonal prism + 3 stepped surrounding hexagonal columns (all rooted at Y=0)
    m.add_frustum_y(0.00, 0.00, 0.00, 2.45, 0.62, 0.62, 0.58, 0.58, segments=6)
    m.add_frustum_y(0.78, 0.32, 0.00, 1.75, 0.52, 0.52, 0.49, 0.49, segments=6)
    m.add_frustum_y(-0.68, 0.45, 0.00, 1.35, 0.48, 0.48, 0.45, 0.45, segments=6)
    m.add_frustum_y(-0.25, -0.72, 0.00, 0.95, 0.55, 0.55, 0.52, 0.52, segments=6)

    # Phase E1: a third column, talus blocks and a hexagonal column cap.
    m.add_frustum_y(-0.95, 0.85, 0.00, 3.10, 0.42, 0.40, 0.36, 0.34, segments=6)
    m.add_frustum_y(1.15, -0.95, 0.00, 2.30, 0.36, 0.34, 0.30, 0.28, segments=6)
    m.add_frustum_y(0.0, 0.0, 4.60, 4.78, 0.62, 0.58, 0.55, 0.50, segments=6)   # cap plate
    for i in range(3):
        m.add_frustum_y(-0.30 + 0.35 * i, -1.10 + 0.20 * i, 0.00, 0.28, 0.26, 0.24, 0.18, 0.16, segments=5)
    return m


# =====================================================================================
# Phase E1 — 30 biome set-piece models (60 streaming assets in total)
#
# Each builder is deterministic, emits only triangles through MeshBuilder, keeps the
# ground datum at Y = 0, and stays far inside its LOD0 triangle budget so the thousands
# of instanced props a chunk draws never become the bottleneck on a Moto G45.
# =====================================================================================


# ---- Meridian Ruins (City) ----------------------------------------------------------

def build_city_ruined_midrise() -> MeshBuilder:
    m = MeshBuilder("env.city.ruined_midrise", "Meridian Ruins shattered mid-rise tower with exposed floor slabs and rebar (§7.6, REM-E1)")
    # Tapered shell: a wide base that steps back twice, then a broken crown.
    m.add_box(-6.00, 0.00, -6.00, 6.00, 9.00, 6.00)
    m.add_box(-5.20, 9.00, -5.20, 5.20, 17.00, 5.20)
    m.add_box(-4.10, 17.00, -4.10, 4.10, 23.00, 4.10)
    # Exposed floor slabs where the cladding is gone (thin overhangs, front and left).
    for y in (9.00, 13.00, 17.00):
        m.add_box(-6.30, y, -6.30, 6.30, y + 0.30, 5.60)
        m.add_box(-6.30, y, -6.30, 5.60, y + 0.30, 6.30)
    # Window bays: recessed dark rows implied by an inset band on each face.
    for y in (2.40, 5.80, 10.40, 14.20, 18.60):
        m.add_box(-6.10, y, 6.00, 6.10, y + 1.60, 6.12)
        m.add_box(6.00, y, -6.10, 6.12, y + 1.60, 6.10)
    # Torn crown: a jagged parapet made of stepped blocks and leaning rebar beams.
    m.add_box(-4.10, 23.00, -4.10, -1.20, 24.60, 4.10)
    m.add_box(1.40, 23.00, -4.10, 4.10, 25.40, 2.20)
    for i, (x, z) in enumerate(((-3.20, -3.20), (0.40, 2.60), (3.10, -1.80))):
        m.add_beam((x, 23.00 + 0.4 * i, z), (x + 0.9, 25.60 + 0.6 * i, z - 0.7), 0.10)
    # Collapsed corner rubble spill.
    for i in range(4):
        m.add_box(-7.20 + i * 0.55, 0.00, 6.20 + i * 0.30, -5.60 + i * 0.55, 0.55 + 0.25 * i, 7.60 + i * 0.30)
    return m


def build_city_gas_station_canopy() -> MeshBuilder:
    m = MeshBuilder("env.city.gas_station_canopy", "Meridian Ruins derelict fuel canopy with pumps and kiosk (§7.6, REM-E1)")
    m.add_box(-7.00, 0.00, -4.20, 7.00, 0.18, 4.20)              # forecourt slab
    m.add_box(-6.40, 4.60, -3.60, 6.40, 5.10, 3.60)              # canopy deck
    m.add_box(-6.60, 5.10, -3.80, 6.60, 5.35, 3.80)              # fascia lip
    for x in (-5.60, -2.00, 2.00, 5.60):                         # canopy columns
        m.add_box(x - 0.22, 0.18, -0.22, x + 0.22, 4.60, 0.22)
    for x in (-4.40, 0.00, 4.40):                                # pump islands
        m.add_box(x - 0.55, 0.18, -0.55, x + 0.55, 0.70, 0.55)
        m.add_box(x - 0.30, 0.70, -0.30, x + 0.30, 1.95, 0.30)
    m.add_box(-6.60, 0.18, 2.60, -3.60, 3.20, 4.05)              # kiosk shell
    m.add_box(-6.80, 3.20, 2.40, -3.40, 3.55, 4.25)              # kiosk roof
    m.add_beam((-6.20, 3.20, 3.30), (-6.20, 0.18, 3.30), 0.12)   # door frame post
    return m


def _wheel(m: MeshBuilder, x0: float, x1: float, cy: float, cz: float, radius: float, segments: int = 8):
    """A wheel whose axle runs along X: an inner/outer sidewall ring plus a tread band."""
    m.add_arch_band(x0, x1, cy, cz, radius * 0.62, radius, segments=segments, start_deg=0.0, end_deg=360.0)


def build_city_rusted_sedan_wreck() -> MeshBuilder:
    m = MeshBuilder("env.city.rusted_sedan_wreck", "Meridian Ruins rusted sedan wreck, collapsed suspension (§7.6, REM-E1)")
    m.add_box(-0.90, 0.34, -2.10, 0.90, 0.86, 2.10)              # body shell
    m.add_box(-0.86, 0.20, -2.20, 0.86, 0.36, 2.20)              # underbody
    m.add_box(-0.78, 0.86, -1.05, 0.78, 1.44, 0.55)              # cabin greenhouse
    m.add_beam((-0.78, 0.86, -1.05), (0.78, 1.44, -1.05), 0.10)  # rear pillar brace (bent)
    m.add_box(-0.80, 0.86, 0.55, 0.80, 1.02, 1.35)               # crumpled hood line
    for z in (-1.40, 1.40):                                      # two wheels left, one missing
        _wheel(m, -1.02, -0.86, 0.32, z, 0.32)
        _wheel(m, 0.86, 1.02, 0.28, z, 0.28)
    m.add_box(-0.70, 0.20, 2.10, 0.70, 0.60, 2.35)               # detached bumper
    return m


def build_city_highway_gantry() -> MeshBuilder:
    m = MeshBuilder("env.city.highway_gantry", "Meridian Ruins overhead highway gantry with signage truss (§7.6, REM-E1)")
    for x in (-4.60, 4.60):                                      # lattice columns
        for dz in (-0.45, 0.45):
            m.add_beam((x, 0.00, dz), (x, 6.80, dz), 0.22)
        m.add_beam((x, 0.20, -0.60), (x, 6.60, 0.60), 0.10)      # cross brace
        m.add_box(x - 0.70, 0.00, -0.75, x + 0.70, 0.45, 0.75)   # footing
    m.add_box(-4.60, 6.80, -0.55, 4.60, 7.55, 0.55)              # main truss box
    for i in range(6):                                           # truss web
        x0 = -4.60 + i * 1.54
        m.add_beam((x0, 6.80, 0.55), (x0 + 0.77, 7.55, 0.55), 0.08)
        m.add_beam((x0 + 0.77, 7.55, -0.55), (x0 + 1.54, 6.80, -0.55), 0.08)
    m.add_box(-2.60, 7.55, -0.18, -0.30, 9.10, 0.18)             # sign panel A
    m.add_box(0.40, 7.55, -0.18, 2.90, 8.90, 0.18)               # sign panel B
    m.add_beam((-1.45, 9.10, 0.0), (-1.45, 7.55, 0.0), 0.10)     # sign hangers
    m.add_beam((1.65, 8.90, 0.0), (1.65, 7.55, 0.0), 0.10)
    return m


def build_city_bus_shelter() -> MeshBuilder:
    m = MeshBuilder("env.city.bus_shelter", "Meridian Ruins bus shelter with bench and advertising frame (§7.6, REM-E1)")
    m.add_box(-2.20, 0.00, -1.10, 2.20, 0.16, 1.10)              # kerb pad
    m.add_box(-2.10, 0.16, -1.00, 2.10, 2.55, -0.90)             # back wall
    for x in (-2.10, 2.10):                                      # side frames
        m.add_box(x - 0.10, 0.16, -0.90, x + 0.10, 2.55, 0.80)
    m.add_box(-2.40, 2.55, -1.20, 2.40, 2.75, 1.00)              # roof slab
    m.add_box(-1.90, 0.55, -0.80, 1.90, 0.70, -0.25)             # bench seat
    for x in (-1.60, 0.00, 1.60):
        m.add_box(x - 0.08, 0.16, -0.70, x + 0.08, 0.55, -0.35)  # bench legs
    m.add_box(-1.20, 0.95, -0.98, 1.20, 2.30, -0.92)             # ad panel recess
    return m


def build_city_concrete_barrier() -> MeshBuilder:
    m = MeshBuilder("env.city.concrete_barrier", "Meridian Ruins jersey barrier run with scuffed chamfers (§7.6, REM-E1)")
    m.add_box(-0.30, 0.00, -2.00, 0.30, 0.22, 2.00)              # base plinth
    m.add_box(-0.24, 0.22, -2.00, 0.24, 0.55, 2.00)              # mid body
    m.add_box(-0.14, 0.55, -2.00, 0.14, 0.82, 2.00)              # narrow top
    for z in (-1.35, 0.00, 1.35):                                # expansion joints
        m.add_box(-0.32, 0.00, z - 0.05, 0.32, 0.86, z + 0.05)
    return m


def build_city_water_tower() -> MeshBuilder:
    m = MeshBuilder("env.city.water_tower", "Meridian Ruins elevated water tower on splayed legs (§7.6, REM-E1)")
    for sx in (-1.00, 1.00):                                     # splayed legs
        for sz in (-1.00, 1.00):
            m.add_beam((sx * 2.30, 0.00, sz * 2.30), (sx * 1.25, 7.20, sz * 1.25), 0.24)
            m.add_box(sx * 2.30 - 0.35, 0.00, sz * 2.30 - 0.35, sx * 2.30 + 0.35, 0.30, sz * 2.30 + 0.35)
    m.add_beam((-2.10, 3.40, -2.10), (2.10, 3.40, 2.10), 0.10)   # cross bracing
    m.add_beam((2.10, 3.40, -2.10), (-2.10, 3.40, 2.10), 0.10)
    m.add_box(-1.60, 7.20, -1.60, 1.60, 7.55, 1.60)              # tank floor ring
    m.add_frustum_y(0.0, 0.0, 7.55, 12.10, 2.30, 2.30, 2.30, 2.30, segments=10)
    m.add_frustum_y(0.0, 0.0, 12.10, 13.10, 2.30, 2.30, 0.70, 0.70, segments=10)
    m.add_frustum_y(0.0, 0.0, 13.10, 13.55, 0.75, 0.75, 0.22, 0.22, segments=6)
    for i in range(6):                                           # ladder rungs
        m.add_box(-1.75, 1.00 + i * 1.05, -0.10, -1.62, 1.06 + i * 1.05, 0.10)
    return m


def build_city_collapsed_billboard() -> MeshBuilder:
    m = MeshBuilder("env.city.collapsed_billboard", "Meridian Ruins collapsed billboard frame leaning over the verge (§7.6, REM-E1)")
    m.add_box(-0.30, 0.00, -0.30, 0.30, 6.40, 0.30)              # standing post
    m.add_beam((0.30, 6.10, 0.00), (7.20, 1.10, 2.60), 0.22)     # broken spar falling to the ground
    m.add_beam((0.30, 5.40, 0.20), (5.60, 2.20, -1.90), 0.18)
    m.add_box(3.60, 0.00, 1.20, 8.60, 0.16, 3.60)                # fallen panel lying flat
    m.add_box(3.80, 0.16, 1.40, 8.40, 0.32, 3.40)                # panel face
    for i in range(4):                                           # torn frame ribs
        m.add_beam((3.90 + i * 1.30, 0.32, 1.40), (4.20 + i * 1.30, 0.32, 3.40), 0.09)
    return m


# ---- Mosswood Forest ----------------------------------------------------------------

def build_forest_birch() -> MeshBuilder:
    m = MeshBuilder("env.tree.forest_birch", "Mosswood birch with pale trunk, branch forks and airy crown (§7.6, REM-E1)")
    m.add_frustum_y(0.0, 0.0, 0.00, 6.20, 0.22, 0.22, 0.14, 0.14, segments=7)
    for i, (dx, dy) in enumerate(((0.55, 0.15), (-0.50, 0.30), (0.20, -0.55))):  # branches
        m.add_beam((0.0, 3.60 + 0.7 * i, 0.0), (dx * 3.0, 4.90 + 0.7 * i, dy * 3.0), 0.09)
    m.add_frustum_y(0.20, -0.10, 5.40, 7.90, 1.55, 1.45, 0.55, 0.50, segments=7)  # crowns
    m.add_frustum_y(-0.35, 0.25, 6.60, 9.10, 1.20, 1.15, 0.30, 0.28, segments=7)
    m.add_frustum_y(0.10, 0.10, 7.80, 10.10, 0.85, 0.80, 0.00, 0.00, segments=7, cap_top=False)
    return m


def build_forest_deadwood() -> MeshBuilder:
    m = MeshBuilder("env.tree.forest_deadwood", "Mosswood storm-broken deadwood snag with splintered crown (§7.6, REM-E1)")
    m.add_frustum_y(0.0, 0.0, 0.00, 5.40, 0.34, 0.32, 0.20, 0.19, segments=7)
    m.add_frustum_y(0.0, 0.0, 5.40, 6.30, 0.20, 0.19, 0.05, 0.05, segments=5, cap_top=False)
    for i, (dx, dy, dz) in enumerate(((1.5, 0.4, 0.3), (-1.7, 0.9, -0.4), (0.4, -1.6, 1.3))):
        m.add_beam((0.0, 2.60 + 0.9 * i, 0.0), (dx, 3.10 + 0.9 * i + dy, dz), 0.11)
    m.add_frustum_y(0.30, -0.20, 0.00, 0.55, 0.85, 0.80, 0.42, 0.40, segments=6)  # root buttress
    m.add_frustum_y(-0.30, 0.25, 0.00, 0.45, 0.75, 0.70, 0.34, 0.32, segments=6)
    return m


def build_forest_ranger_cabin() -> MeshBuilder:
    m = MeshBuilder("env.forest.ranger_cabin", "Mosswood ranger cabin with porch, chimney and shuttered windows (§7.6, REM-E1)")
    m.add_box(-3.60, 0.00, -3.00, 3.60, 0.30, 3.00)              # stone footing
    m.add_box(-3.30, 0.30, -2.70, 3.30, 2.90, 2.70)              # log walls
    m.add_prism_roof_z(-3.80, 3.80, 2.90, 4.60, -3.20, 3.20)     # gable roof
    m.add_box(-0.65, 0.30, 2.70, 0.65, 2.20, 2.76)               # door
    for x in (-2.40, 2.40):                                      # windows
        m.add_box(x - 0.55, 1.20, 2.70, x + 0.55, 2.10, 2.75)
        m.add_box(x - 0.65, 1.10, 2.66, x + 0.65, 1.20, 2.80)    # sill
    m.add_box(-3.90, 0.30, 2.70, 3.90, 0.42, 4.40)               # porch deck
    for x in (-3.60, 3.60):
        m.add_box(x - 0.12, 0.42, 4.10, x + 0.12, 2.95, 4.34)    # porch posts
    m.add_box(-3.95, 2.95, 2.60, 3.95, 3.15, 4.50)               # porch roof
    m.add_railing(-3.60, 4.40, 3.60, 4.40, 0.42, height=0.95, posts=4)   # deck rail
    m.add_box(2.20, 2.90, -1.60, 3.10, 5.30, -0.70)              # chimney
    m.add_box(2.10, 5.30, -1.70, 3.20, 5.50, -0.60)              # chimney cap
    return m


def build_forest_fallen_log_bridge() -> MeshBuilder:
    m = MeshBuilder("env.forest.fallen_log_bridge", "Mosswood fallen-log footbridge across a creek hollow (§7.6, REM-E1)")
    m.add_beam((-6.00, 0.55, 0.0), (6.00, 0.55, 0.0), 0.62)      # main log
    m.add_beam((-6.00, 0.95, 0.0), (6.00, 0.95, 0.0), 0.10)      # hand rope/rail
    for x in (-5.40, -2.70, 0.00, 2.70, 5.40):
        m.add_box(x - 0.55, 0.86, -0.42, x + 0.55, 0.94, 0.42)   # plank treads
        m.add_box(x - 0.06, 0.94, -0.06, x + 0.06, 1.42, 0.06)   # rail posts
    for x in (-5.60, 5.60):                                      # bank abutments
        m.add_box(x - 0.70, 0.00, -1.50, x + 0.70, 0.60, 1.50)
    m.add_frustum_y(-4.20, 1.80, 0.00, 0.75, 0.55, 0.50, 0.30, 0.28, segments=6)  # root mass
    return m


def build_forest_timber_dock() -> MeshBuilder:
    m = MeshBuilder("env.forest.timber_dock", "Mosswood timber loading dock on pilings (§7.6, REM-E1)")
    m.add_box(-2.40, 0.00, -3.00, 2.40, 0.18, 3.00)              # shore footing
    m.add_box(-2.40, 0.18, 3.00, 2.40, 0.55, 7.60)               # dock deck out over the water
    for z in (3.40, 5.30, 7.30):                                 # pilings
        for x in (-2.10, 2.10):
            m.add_box(x - 0.16, 0.00, z - 0.16, x + 0.16, 0.55, z + 0.16)
    m.add_railing(-2.30, 3.10, -2.30, 7.50, 0.55, height=0.95, posts=4)
    m.add_railing(2.30, 3.10, 2.30, 7.50, 0.55, height=0.95, posts=4)
    for i in range(6):                                           # deck plank seams
        z = 3.10 + i * 0.75
        m.add_box(-2.35, 0.55, z, 2.35, 0.58, z + 0.06)
    m.add_box(1.20, 0.55, 6.20, 2.10, 1.35, 7.10)                # mooring crate
    return m


def build_forest_mossy_rock_cluster() -> MeshBuilder:
    m = MeshBuilder("env.rock.mossy_cluster", "Mosswood moss-capped boulder cluster (§7.6, REM-E1)")
    m.add_frustum_y(0.00, 0.00, 0.00, 1.30, 1.30, 1.20, 1.00, 0.90, segments=7)
    m.add_frustum_y(0.00, 0.00, 1.30, 1.75, 1.00, 0.90, 0.40, 0.35, segments=7)
    m.add_frustum_y(1.45, -0.35, 0.00, 0.85, 0.80, 0.72, 0.38, 0.34, segments=6)
    m.add_frustum_y(-1.30, 0.60, 0.00, 0.65, 0.70, 0.62, 0.30, 0.28, segments=6)
    for (cx, cz, r) in ((0.00, 0.00, 0.95), (1.40, -0.35, 0.60), (-1.25, 0.55, 0.50)):   # moss caps
        m.add_frustum_y(cx, cz, 1.30 if r > 0.8 else 0.62, (1.42 if r > 0.8 else 0.72), r, r * 0.95, r * 0.72, r * 0.68, segments=6)
    return m


# ---- Redscar Canyon -----------------------------------------------------------------

def build_canyon_sandstone_arch() -> MeshBuilder:
    m = MeshBuilder("env.canyon.sandstone_arch",
                    "Redscar sandstone arch: twin piers, three cantilevered arch ribs, stepped intrados "
                    "and a talus apron (§7.6, REM-E1)")
    for z in (-6.20, 6.20):                                            # piers
        m.add_frustum_y(0.00, z, 0.00, 8.20, 2.20, 1.90, 1.55, 1.35, segments=7)
        for y in (2.20, 4.60, 6.80):                                   # bedding strata ledges
            m.add_box(-2.30, y, z - 2.00, 2.30, y + 0.26, z + 2.00)
        m.add_box(-1.90, 8.20, z - 1.60, 1.90, 9.30, z + 1.60)         # abutment caps

    # Three cantilevered ribs: a deep centre rib flanked by two thinner exposed ribs, plus the
    # stepped intrados between them, so the span reads as eroded sandstone rather than a hoop.
    m.add_arch_band(-1.95, 1.95, 8.20, 0.00, 4.30, 6.60, segments=11, start_deg=6.0, end_deg=174.0)
    for (x0, x1, r_in, r_out) in ((-2.45, -1.95, 4.85, 7.05), (1.95, 2.45, 4.85, 7.05)):
        m.add_arch_band(x0, x1, 8.20, 0.00, r_in, r_out, segments=9, start_deg=10.0, end_deg=170.0)
    for (x0, x1, r_in, r_out, segs) in ((-1.95, -0.65, 4.05, 6.35, 9),
                                        (-0.65, 0.65, 3.85, 6.55, 10),
                                        (0.65, 1.95, 4.05, 6.35, 9)):
        m.add_arch_band(x0, x1, 8.20, 0.00, r_in, r_out, segments=segs, start_deg=8.0, end_deg=172.0)

    # Eroded crest above the crown, with a wind-carved window through it.
    m.add_frustum_y(0.00, 0.00, 13.10, 14.60, 2.10, 2.60, 0.90, 1.40, segments=6)
    m.add_box(-1.20, 15.20, -0.60, 0.60, 16.40, 0.85)                  # hoodoo fin
    m.add_beam((-0.90, 16.40, 0.30), (0.40, 17.20, -0.20), 0.10)

    # Talus apron: fallen blocks piled around both pier feet.
    for (x, z, r, h) in ((-2.60, -7.40, 1.05, 1.30), (2.40, -6.90, 0.85, 0.95),
                         (-2.30, 7.10, 0.95, 1.10), (2.70, 7.60, 1.15, 1.45),
                         (0.90, -7.90, 0.70, 0.80), (-1.10, 8.20, 0.80, 0.90)):
        m.add_frustum_y(x, z, 0.00, h, r, r, r * 0.55, r * 0.55, segments=5)
    return m


def build_canyon_mesa_spire() -> MeshBuilder:
    m = MeshBuilder("env.canyon.mesa_spire", "Redscar layered mesa spire with stepped terraces (§7.6, REM-E1)")
    m.add_frustum_y(0.00, 0.00, 0.00, 6.00, 4.60, 4.20, 3.90, 3.60, segments=8)
    m.add_frustum_y(-0.40, 0.30, 6.00, 11.00, 3.90, 3.60, 3.10, 2.90, segments=8)
    m.add_frustum_y(0.30, -0.20, 11.00, 15.20, 3.10, 2.90, 2.30, 2.10, segments=7)
    m.add_frustum_y(-0.10, 0.10, 15.20, 18.40, 2.30, 2.10, 1.30, 1.20, segments=7)
    m.add_frustum_y(0.00, 0.00, 18.40, 19.60, 1.30, 1.20, 0.55, 0.50, segments=6)
    for y in (6.00, 11.00, 15.20):                                # erosion ledges
        m.add_box(-4.30 + y * 0.02, y, -4.00 + y * 0.02, 4.30 - y * 0.02, y + 0.22, 4.30 - y * 0.02)
    return m


def build_canyon_mine_portal() -> MeshBuilder:
    m = MeshBuilder("env.canyon.mine_portal", "Redscar abandoned mine portal with timber set and spoil heap (§7.6, REM-E1)")
    m.add_box(-4.20, 0.00, -3.20, 4.20, 2.10, 3.20)               # spoil bank around the adit
    m.add_box(-2.60, 0.00, 3.10, 2.60, 3.60, 3.40)                # portal face
    m.add_arch_band(-2.30, 2.30, 2.60, 3.30, 0.90, 1.35, segments=8, start_deg=-90.0, end_deg=90.0)
    for x in (-2.45, 2.45):                                       # timber set legs
        m.add_box(x - 0.18, 0.00, 3.30, x + 0.18, 2.60, 3.66)
    m.add_box(-2.70, 2.60, 3.28, 2.70, 2.94, 3.70)                # cap beam
    m.add_beam((-2.45, 2.60, 3.48), (-2.20, 3.30, 3.48), 0.12)     # knee braces
    m.add_beam((2.45, 2.60, 3.48), (2.20, 3.30, 3.48), 0.12)
    for i in range(3):                                            # rail line into the adit
        m.add_beam((-1.00 - 0.0 * i, 0.08, 3.30), (-1.00, 0.08, 5.40), 0.07)
        m.add_beam((1.00, 0.08, 3.30), (1.00, 0.08, 5.40), 0.07)
        break
    m.add_box(-0.30, 0.00, 3.60, 0.90, 0.85, 5.20)                # ore cart
    return m


def build_canyon_wooden_trestle() -> MeshBuilder:
    m = MeshBuilder("env.canyon.wooden_trestle",
                    "Redscar timber trestle: splayed A-frame bents, capped piles, longitudinal girts "
                    "and a planked deck with railings (§7.6, REM-E1)")
    m.add_box(-1.70, 3.55, -7.00, 1.70, 4.05, 7.00)                    # deck
    bents = (-6.40, -2.20, 2.20, 6.40)
    for index, z in enumerate(bents):
        cap = 3.55
        spread = 2.15 + 0.10 * abs(index - 1.5)                        # outer bents lean a little wider
        for sx in (-1, 1):
            m.add_beam((sx * spread, 0.00, z), (sx * 0.85, cap, z), 0.24)      # A-frame leg
            m.add_beam((sx * spread, 0.00, z), (sx * 2.05, 1.20, z), 0.16)     # splayed toe
            m.add_box(sx * spread - 0.40, 0.00, z - 0.42, sx * spread + 0.40, 0.34, z + 0.42)
        m.add_beam((-1.55, 1.70, z), (1.55, 1.70, z), 0.13)            # tie beam
        m.add_beam((-1.55, 1.70, z), (0.85, 3.55, z), 0.11)            # A-frame knee braces
        m.add_beam((1.55, 1.70, z), (-0.85, 3.55, z), 0.11)
        m.add_beam((-1.90, 0.45, z), (1.90, 3.10, z), 0.09)            # X bracing across the bent
        m.add_beam((1.90, 0.45, z), (-1.90, 3.10, z), 0.09)
        m.add_box(-1.95, 3.10, z - 0.24, 1.95, cap, z + 0.24)          # cap block
        m.add_box(-2.35, 0.00, z - 0.36, 2.35, 0.40, z + 0.36)         # sill

    for z in (-4.30, 0.00, 4.30):                                      # longitudinal stringers
        m.add_beam((-1.05, 3.72, z), (1.05, 3.72, z), 0.16)
    for z0, z1 in zip(bents, bents[1:]):                               # sway bracing between bents
        for sx in (-1, 1):
            m.add_beam((sx * 1.85, 0.55, z0), (sx * 1.55, 3.05, z1), 0.09)
    m.add_railing(-1.60, -6.90, -1.60, 6.90, 4.05, height=0.95, posts=4)
    m.add_railing(1.60, -6.90, 1.60, 6.90, 4.05, height=0.95, posts=4)
    for z in (-6.90, 6.90):                                            # end sills / abutment beams
        m.add_box(-2.05, 0.00, z - 0.25, 2.05, 0.45, z + 0.25)
    return m


def build_canyon_drill_rig() -> MeshBuilder:
    m = MeshBuilder("env.canyon.drill_rig", "Redscar abandoned drill rig derrick on a timber platform (§7.6, REM-E1)")
    m.add_box(-3.00, 0.00, -3.00, 3.00, 0.45, 3.00)                # platform
    for x in (-1.20, 1.20):                                        # derrick legs
        for z in (-1.20, 1.20):
            m.add_beam((x, 0.45, z), (x * 0.28, 9.40, z * 0.28), 0.16)
    for h in (2.20, 4.40, 6.60):                                   # bracing rings
        m.add_beam((-1.20 + h * 0.10, h, -1.20 + h * 0.10), (1.20 - h * 0.10, h, -1.20 + h * 0.10), 0.08)
        m.add_beam((1.20 - h * 0.10, h, -1.20 + h * 0.10), (1.20 - h * 0.10, h, 1.20 - h * 0.10), 0.08)
        m.add_beam((1.20 - h * 0.10, h, 1.20 - h * 0.10), (-1.20 + h * 0.10, h, 1.20 - h * 0.10), 0.08)
        m.add_beam((-1.20 + h * 0.10, h, 1.20 - h * 0.10), (-1.20 + h * 0.10, h, -1.20 + h * 0.10), 0.08)
    m.add_box(-0.55, 9.40, -0.55, 0.55, 10.00, 0.55)               # crown block
    m.add_beam((0.00, 9.40, 0.00), (0.00, 0.45, 0.00), 0.14)       # drill string
    m.add_box(-2.20, 0.45, 1.60, -0.60, 1.55, 2.80)                # engine housing
    m.add_frustum_y(2.10, -1.80, 0.45, 2.05, 0.55, 0.55, 0.30, 0.30, segments=7)   # fuel drum
    return m


def build_canyon_route_signpost() -> MeshBuilder:
    m = MeshBuilder("env.canyon.route_signpost", "Redscar route signpost with arrow boards and painted post (§7.6, REM-E1)")
    m.add_box(-0.16, 0.00, -0.16, 0.16, 3.10, 0.16)                # post
    m.add_box(-0.42, 0.00, -0.42, 0.42, 0.22, 0.42)                # base
    for i, (y, w, z_off) in enumerate(((2.55, 1.30, 0.18), (1.95, 1.05, -0.18))):
        m.add_box(-w * 0.5 + z_off, y, 0.16, w * 0.5 + z_off, y + 0.42, 0.24)
        m.add_box(w * 0.5 + z_off - 0.22, y + 0.08, 0.16, w * 0.5 + z_off + 0.10, y + 0.34, 0.24)   # arrow head block
    m.add_box(-0.55, 1.30, -0.02, 0.55, 1.72, 0.04)                # third board, facing the other way
    return m


# ---- Tideglass Wetlands --------------------------------------------------------------

def build_wetlands_stilt_shack() -> MeshBuilder:
    m = MeshBuilder("env.wetlands.stilt_shack", "Tideglass stilt fishing shack over open water (§7.6, REM-E1)")
    for x in (-1.80, 1.80):                                        # stilts
        for z in (-1.80, 1.80):
            m.add_box(x - 0.16, 0.00, z - 0.16, x + 0.16, 3.20, z + 0.16)
    m.add_box(-2.20, 3.20, -2.20, 2.20, 3.50, 2.20)                # deck
    m.add_box(-1.85, 3.50, -1.80, 1.85, 5.60, 1.80)                # cabin shell
    m.add_box(-0.45, 3.50, 1.80, 0.55, 5.10, 1.86)                 # door
    m.add_box(-1.60, 4.60, 1.80, -0.75, 5.25, 1.85)                # window
    m.add_box(-2.10, 5.60, -2.05, 2.10, 5.85, 2.05)                # eaves
    m.add_frustum_y(0.00, 0.00, 5.85, 7.30, 2.35, 2.30, 0.55, 0.55, segments=4)   # hipped roof
    m.add_railing(-2.10, 2.10, 2.10, 2.10, 3.50, height=0.90, posts=3)            # porch rail
    m.add_stairs(-0.55, 0.55, 2.15, 3.50, -0.42, 0.55, 7, direction=1)            # ladder down
    m.add_box(-2.60, 3.30, -2.60, -1.90, 3.50, -1.90)              # floating float crate
    return m


def build_wetlands_raised_boardwalk() -> MeshBuilder:
    m = MeshBuilder("env.wetlands.raised_boardwalk", "Tideglass raised boardwalk segment on posts (§7.6, REM-E1)")
    m.add_box(-1.10, 1.05, -4.00, 1.10, 1.28, 4.00)                # deck
    for z in (-3.20, -1.60, 0.00, 1.60, 3.20):                     # posts
        for x in (-0.95, 0.95):
            m.add_box(x - 0.12, 0.00, z - 0.12, x + 0.12, 1.05, z + 0.12)
        m.add_box(-1.20, 0.95, z - 0.08, 1.20, 1.05, z + 0.08)     # bearer
    for i in range(11):                                            # plank seams
        z = -4.00 + i * 0.73
        m.add_box(-1.06, 1.28, z, 1.06, 1.33, z + 0.07)
    m.add_railing(-1.05, -3.90, -1.05, 3.90, 1.28, height=0.95, posts=5)
    m.add_railing(1.05, -3.90, 1.05, 3.90, 1.28, height=0.95, posts=5)
    return m


def build_wetlands_beached_boat() -> MeshBuilder:
    m = MeshBuilder("env.wetlands.beached_boat", "Tideglass beached workboat listing on the mud flat (§7.6, REM-E1)")
    m.add_frustum_y(0.00, 0.00, 0.00, 0.75, 2.30, 3.60, 1.90, 3.10, segments=8)   # hull
    m.add_frustum_y(0.00, 0.00, 0.75, 1.05, 1.90, 3.10, 1.60, 2.60, segments=8)   # gunwale
    m.add_box(-0.90, 1.05, -1.20, 0.90, 2.30, 0.60)                # cabin
    m.add_box(-1.05, 2.30, -1.35, 1.05, 2.50, 0.75)                # cabin roof
    m.add_box(-0.30, 2.50, -0.90, 0.30, 3.40, -0.30)               # mast stub
    m.add_beam((-0.05, 3.30, -0.60), (1.55, 1.20, 1.90), 0.10)     # fallen rigging
    m.add_box(-1.60, 0.00, -2.60, 1.60, 0.35, -1.60)               # mud skid / keel scar
    m.add_frustum_y(1.10, 2.30, 0.00, 1.10, 0.45, 0.45, 0.22, 0.22, segments=6)   # mooring bollard
    return m


def build_wetlands_sluice_gate() -> MeshBuilder:
    m = MeshBuilder("env.wetlands.sluice_gate", "Tideglass sluice gate with lifting gear between concrete piers (§7.6, REM-E1)")
    for x in (-3.20, 3.20):                                        # piers
        m.add_box(x - 0.75, 0.00, -1.10, x + 0.75, 4.60, 1.10)
        m.add_box(x - 0.90, 4.60, -1.20, x + 0.90, 4.90, 1.20)     # cap
    m.add_box(-2.45, 1.20, -0.18, 2.45, 4.10, 0.18)                # gate leaf
    m.add_box(-2.45, 0.00, -0.55, 2.45, 1.20, 0.55)                # sill / apron
    m.add_beam((-2.45, 4.10, 0.00), (2.45, 4.10, 0.00), 0.18)      # head beam
    m.add_frustum_y(0.00, -0.80, 4.90, 5.90, 0.85, 0.85, 0.85, 0.85, segments=8)  # winch drum housing
    m.add_beam((-2.30, 4.90, 0.00), (-2.30, 4.10, 0.00), 0.07)     # lifting chains
    m.add_beam((2.30, 4.90, 0.00), (2.30, 4.10, 0.00), 0.07)
    for i in range(4):                                             # walkway rails
        m.add_railing(-3.20 + i * 2.13, 0.90, -3.20 + (i + 1) * 2.13, 0.90, 4.60, height=0.85, posts=2)
    return m


def build_wetlands_reed_cluster() -> MeshBuilder:
    m = MeshBuilder("env.wetlands.reed_cluster", "Tideglass reed cluster with seed heads (§7.6, REM-E1)")
    stalks = [
        (0.00, 0.00, 2.30, 0.06), (0.38, 0.22, 1.85, 0.05), (-0.34, 0.30, 2.05, 0.05),
        (0.20, -0.40, 1.65, 0.045), (-0.45, -0.18, 1.40, 0.04), (0.62, -0.12, 1.20, 0.04),
        (-0.12, 0.55, 1.55, 0.045), (0.45, 0.48, 1.05, 0.035), (-0.58, 0.40, 0.95, 0.035),
    ]
    for x, z, h, r in stalks:
        m.add_frustum_y(x, z, 0.00, h, r, r, r * 0.55, r * 0.55, segments=4, cap_bottom=False, cap_top=False)
        m.add_frustum_y(x + 0.02, z, h, h + 0.22, r * 1.5, r * 1.5, r * 0.5, r * 0.5, segments=4)   # seed head
    m.add_frustum_y(0.00, 0.05, 0.00, 0.18, 0.85, 0.80, 0.55, 0.50, segments=7)    # mud base
    return m


# ---- Frostline Highlands -------------------------------------------------------------

def build_highlands_alpine_shelter() -> MeshBuilder:
    m = MeshBuilder("env.highlands.alpine_shelter", "Frostline alpine shelter with stone plinth and steep roof (§7.6, REM-E1)")
    m.add_box(-3.20, 0.00, -2.60, 3.20, 0.55, 2.60)                # stone plinth
    m.add_box(-2.80, 0.55, -2.20, 2.80, 2.40, 2.20)                # timber walls
    m.add_prism_roof_z(-3.30, 3.30, 2.40, 4.80, -2.70, 2.70)       # steep gable roof
    m.add_box(-0.55, 0.55, 2.20, 0.55, 2.10, 2.26)                 # door
    for x in (-1.95, 1.95):                                        # shuttered windows
        m.add_box(x - 0.45, 1.10, 2.20, x + 0.45, 1.80, 2.25)
    m.add_box(1.60, 2.40, -1.60, 2.30, 5.20, -0.90)                # chimney
    m.add_box(1.45, 5.20, -1.75, 2.45, 5.45, -0.75)                # chimney cap
    m.add_box(-3.60, 0.00, 2.60, 3.60, 0.35, 3.80)                 # entry step slab
    m.add_beam((-2.90, 2.40, 2.30), (-1.90, 0.35, 3.40), 0.12)     # snow ramp beam
    m.add_beam((2.90, 2.40, 2.30), (1.90, 0.35, 3.40), 0.12)
    return m


def build_highlands_weather_radar_dome() -> MeshBuilder:
    m = MeshBuilder("env.highlands.weather_radar_dome", "Frostline weather radar dome on a service block (§7.6, REM-E1)")
    m.add_box(-3.40, 0.00, -3.40, 3.40, 2.20, 3.40)                # service block
    m.add_box(-3.70, 2.20, -3.70, 3.70, 2.50, 3.70)                # parapet
    m.add_frustum_y(0.00, 0.00, 2.50, 4.40, 2.60, 2.60, 2.25, 2.25, segments=10)  # dome skirt
    m.add_frustum_y(0.00, 0.00, 4.40, 6.10, 2.25, 2.25, 1.35, 1.35, segments=10)
    m.add_frustum_y(0.00, 0.00, 6.10, 7.10, 1.35, 1.35, 0.00, 0.00, segments=10, cap_top=False)
    for i in range(5):                                             # dome ribs
        a = math.radians(18.0 + i * 36.0)
        m.add_beam((2.30 * math.cos(a), 2.55, 2.30 * math.sin(a)), (0.35 * math.cos(a), 6.95, 0.35 * math.sin(a)), 0.06)
    m.add_dish(1.90, 3.60, 2.50, 0.95, 0.55, segments=8)            # side dish
    m.add_beam((1.90, 2.50, 3.60), (1.90, 2.05, 3.60), 0.09)
    m.add_box(-4.20, 0.00, -1.20, -3.40, 1.05, 1.20)               # entry porch
    return m


def build_highlands_avalanche_shed() -> MeshBuilder:
    m = MeshBuilder("env.highlands.avalanche_shed", "Frostline avalanche shed: inclined roof deck on the pass (§7.6, REM-E1)")
    # Roof is a long inclined slab of beams between a high back wall and low front columns.
    for i in range(7):
        z = -6.30 + i * 2.10
        m.add_beam((-3.20, 4.60, z), (3.20, 4.60, z), 0.30)         # roof ribs
    m.add_beam((-3.20, 4.75, -6.60), (3.20, 4.75, 6.60), 0.10)      # eave rails
    m.add_beam((-3.20, 4.75, 6.60), (3.20, 4.75, -6.60), 0.10)
    for z in (-6.30, -2.10, 2.10, 6.30):                            # front columns
        for x in (-3.00, 3.00):
            m.add_box(x - 0.20, 0.00, z - 0.20, x + 0.20, 4.60, z + 0.20)
        m.add_beam((-3.00, 0.40, z), (3.00, 4.20, z), 0.10)          # diagonal bracing
    m.add_box(-3.40, 0.00, -6.60, 3.40, 4.90, -6.20)                # back retaining wall
    m.add_box(-3.40, 0.00, 6.20, 3.40, 1.20, 6.60)                  # front kerb
    m.add_box(-2.00, 0.00, -6.10, 2.00, 0.20, 6.10)                 # road slab under the shed
    return m


def build_highlands_ski_lift_pylon() -> MeshBuilder:
    m = MeshBuilder("env.highlands.ski_lift_pylon",
                    "Frostline ski-lift pylon: raked lattice mast, forward crossarm, sheave train and "
                    "haul-rope cables (§7.6, REM-E1)")
    mast_base, mast_top = (0.00, 0.35, 0.00), (-1.05, 8.55, 0.00)      # raked back up the hill
    for dz in (-0.52, 0.52):                                           # twin raked columns
        m.add_beam((mast_base[0], mast_base[1], dz), (mast_top[0], mast_top[1], dz), 0.20)
        for sx in (-1.55, 1.55):                                       # footings
            m.add_box(sx - 0.42, 0.00, dz - 0.34, sx + 0.42, 0.38, dz + 0.34)
            m.add_beam((sx, 0.38, dz), (mast_base[0], 2.20, dz), 0.20)  # splayed lower legs

    # Lattice lacing up the raked column (front and back faces).
    for step in range(4):
        t0, t1 = step / 4.0, (step + 1) / 4.0
        y0 = 1.20 + t0 * 6.60
        y1 = 1.20 + t1 * 6.60
        x0 = -1.05 * (y0 / 8.55)
        x1 = -1.05 * (y1 / 8.55)
        for dz in (-0.52, 0.52):
            m.add_beam((x0, y0, dz), (x1, y1, dz + 0.0), 0.11)
        m.add_beam((x0, y0, -0.52), (x1, y1, 0.52), 0.07)              # X lacing
        m.add_beam((x0, y0, 0.52), (x1, y1, -0.52), 0.07)
        m.add_beam((x1, y1, -0.52), (x1, y1, 0.52), 0.07)              # cross ties

    # Head: crossarm cantilevered downhill (+X), with a king post and two hanger struts.
    m.add_box(-1.30, 8.40, -0.26, -0.80, 8.95, 0.26)                   # head block
    m.add_beam((-1.10, 8.70, 0.00), (3.40, 8.70, 0.00), 0.16)          # crossarm
    m.add_beam((-1.00, 8.70, 0.00), (-0.30, 9.85, 0.00), 0.11)         # king post
    m.add_beam((-0.30, 9.85, 0.00), (2.60, 8.72, 0.00), 0.10)          # hanger strut
    m.add_beam((-0.30, 9.85, 0.00), (0.60, 8.72, 0.00), 0.08)

    # Sheave train: five pulley wheels under the crossarm, in the haul-rope plane.
    for x in (-0.20, 0.85, 1.90, 2.80):
        m.add_beam((x, 8.66, 0.00), (x, 8.34, 0.00), 0.055)            # hanger
        m.add_arch_band(x - 0.10, x + 0.10, 8.18, 0.00, 0.10, 0.26,
                        segments=8, start_deg=0.0, end_deg=360.0)      # sheave wheel
    m.add_box(-0.35, 8.05, -0.28, 3.10, 8.34, 0.28)                    # sheave guard frame

    # Haul rope and return rope running out to the next pylon.
    m.add_beam((-0.30, 8.18, -0.16), (-14.00, 7.90, -0.16), 0.045)
    m.add_beam((-0.30, 8.18, 0.16), (-14.00, 7.90, 0.16), 0.045)
    m.add_beam((3.05, 8.18, -0.16), (14.00, 7.90, -0.16), 0.045)
    m.add_beam((3.05, 8.18, 0.16), (14.00, 7.90, 0.16), 0.045)
    for x in (-8.40, 8.40):                                           # cable sag stubs
        m.add_beam((x - 0.55, 8.02, -0.16), (x + 0.55, 7.98, -0.16), 0.04)

    # Service ladder up the uphill face.
    for step in range(5):
        y = 1.40 + step * 1.35
        x = -1.05 * (y / 8.55) - 0.16
        m.add_box(x - 0.20, y, -0.16, x + 0.20, y + 0.06, 0.16)
    return m


def build_highlands_snow_pine() -> MeshBuilder:
    m = MeshBuilder("env.tree.snow_pine", "Frostline snow-laden spruce with drooping tiers (§7.6, REM-E1)")
    m.add_frustum_y(0.00, 0.00, 0.00, 1.60, 0.30, 0.30, 0.19, 0.19, segments=7)
    tiers = ((1.10, 3.20, 1.85), (2.60, 4.90, 1.50), (4.00, 6.40, 1.10), (5.30, 7.30, 0.70))
    for y0, y1, r in tiers:
        m.add_frustum_y(0.00, 0.00, y0, y1, r, r, r * 0.42, r * 0.40, segments=7)
        m.add_frustum_y(0.00, 0.00, y1 - 0.35, y1 - 0.05, r * 0.86, r * 0.86, r * 0.60, r * 0.56, segments=7)   # snow shelf
    m.add_frustum_y(0.00, 0.00, 7.30, 8.10, 0.34, 0.32, 0.00, 0.00, segments=6, cap_top=False)
    return m


BIOME_ASSET_SPECS = [
    # ---- Meridian Ruins (City) ------------------------------------------------------
    {"id": "env.city.ruined_midrise", "name": "Meridian Ruined Mid-Rise Tower", "category": "building",
     "filename": "city_ruined_midrise.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_city_ruined_midrise},
    {"id": "env.city.gas_station_canopy", "name": "Meridian Derelict Fuel Canopy", "category": "building",
     "filename": "city_gas_station_canopy.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_city_gas_station_canopy},
    {"id": "env.city.rusted_sedan_wreck", "name": "Meridian Rusted Sedan Wreck", "category": "prop",
     "filename": "city_rusted_sedan_wreck.obj", "maxTrianglesLod0": 1200, "pivotConvention": "ground_datum_y0",
     "builder": build_city_rusted_sedan_wreck},
    {"id": "env.city.highway_gantry", "name": "Meridian Overhead Sign Gantry", "category": "prop",
     "filename": "city_highway_gantry.obj", "maxTrianglesLod0": 1500, "pivotConvention": "ground_datum_y0",
     "builder": build_city_highway_gantry},
    {"id": "env.city.bus_shelter", "name": "Meridian Bus Shelter", "category": "prop",
     "filename": "city_bus_shelter.obj", "maxTrianglesLod0": 1200, "pivotConvention": "ground_datum_y0",
     "builder": build_city_bus_shelter},
    {"id": "env.city.concrete_barrier", "name": "Meridian Jersey Barrier Run", "category": "prop",
     "filename": "city_concrete_barrier.obj", "maxTrianglesLod0": 600, "pivotConvention": "ground_datum_y0",
     "builder": build_city_concrete_barrier},
    {"id": "env.city.water_tower", "name": "Meridian Elevated Water Tower", "category": "landmark",
     "filename": "city_water_tower.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_city_water_tower},
    {"id": "env.city.collapsed_billboard", "name": "Meridian Collapsed Billboard", "category": "prop",
     "filename": "city_collapsed_billboard.obj", "maxTrianglesLod0": 1200, "pivotConvention": "ground_datum_y0",
     "builder": build_city_collapsed_billboard},
    # ---- Mosswood Forest ------------------------------------------------------------
    {"id": "env.tree.forest_birch", "name": "Mosswood Birch", "category": "tree",
     "filename": "forest_birch_tree.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_forest_birch},
    {"id": "env.tree.forest_deadwood", "name": "Mosswood Deadwood Snag", "category": "tree",
     "filename": "forest_deadwood_snag.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_forest_deadwood},
    {"id": "env.forest.ranger_cabin", "name": "Mosswood Ranger Cabin", "category": "building",
     "filename": "forest_ranger_cabin.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_forest_ranger_cabin},
    {"id": "env.forest.fallen_log_bridge", "name": "Mosswood Fallen Log Bridge", "category": "landmark",
     "filename": "forest_fallen_log_bridge.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_forest_fallen_log_bridge},
    {"id": "env.forest.timber_dock", "name": "Mosswood Timber Dock", "category": "prop",
     "filename": "forest_timber_dock.obj", "maxTrianglesLod0": 2000, "pivotConvention": "ground_datum_y0",
     "builder": build_forest_timber_dock},
    {"id": "env.rock.mossy_cluster", "name": "Mosswood Mossy Boulder Cluster", "category": "rock",
     "filename": "forest_mossy_rock_cluster.obj", "maxTrianglesLod0": 2000, "pivotConvention": "ground_datum_y0",
     "builder": build_forest_mossy_rock_cluster},
    # ---- Redscar Canyon --------------------------------------------------------------
    {"id": "env.canyon.sandstone_arch", "name": "Redscar Sandstone Arch", "category": "rock",
     "filename": "canyon_sandstone_arch.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_canyon_sandstone_arch},
    {"id": "env.canyon.mesa_spire", "name": "Redscar Layered Mesa Spire", "category": "rock",
     "filename": "canyon_mesa_spire.obj", "maxTrianglesLod0": 2500, "pivotConvention": "ground_datum_y0",
     "builder": build_canyon_mesa_spire},
    {"id": "env.canyon.mine_portal", "name": "Redscar Abandoned Mine Portal", "category": "landmark",
     "filename": "canyon_mine_portal.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_canyon_mine_portal},
    {"id": "env.canyon.wooden_trestle", "name": "Redscar Timber Trestle", "category": "landmark",
     "filename": "canyon_wooden_trestle.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_canyon_wooden_trestle},
    {"id": "env.canyon.drill_rig", "name": "Redscar Abandoned Drill Rig", "category": "prop",
     "filename": "canyon_drill_rig.obj", "maxTrianglesLod0": 2000, "pivotConvention": "ground_datum_y0",
     "builder": build_canyon_drill_rig},
    {"id": "env.canyon.route_signpost", "name": "Redscar Route Signpost", "category": "prop",
     "filename": "canyon_route_signpost.obj", "maxTrianglesLod0": 900, "pivotConvention": "ground_datum_y0",
     "builder": build_canyon_route_signpost},
    # ---- Tideglass Wetlands -----------------------------------------------------------
    {"id": "env.wetlands.stilt_shack", "name": "Tideglass Stilt Fishing Shack", "category": "building",
     "filename": "wetlands_stilt_shack.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_wetlands_stilt_shack},
    {"id": "env.wetlands.raised_boardwalk", "name": "Tideglass Raised Boardwalk", "category": "prop",
     "filename": "wetlands_raised_boardwalk.obj", "maxTrianglesLod0": 2000, "pivotConvention": "ground_datum_y0",
     "builder": build_wetlands_raised_boardwalk},
    {"id": "env.wetlands.beached_boat", "name": "Tideglass Beached Workboat", "category": "prop",
     "filename": "wetlands_beached_boat.obj", "maxTrianglesLod0": 1500, "pivotConvention": "ground_datum_y0",
     "builder": build_wetlands_beached_boat},
    {"id": "env.wetlands.sluice_gate", "name": "Tideglass Sluice Gate", "category": "landmark",
     "filename": "wetlands_sluice_gate.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_wetlands_sluice_gate},
    {"id": "env.wetlands.reed_cluster", "name": "Tideglass Reed Cluster", "category": "prop",
     "filename": "wetlands_reed_cluster.obj", "maxTrianglesLod0": 900, "pivotConvention": "ground_datum_y0",
     "builder": build_wetlands_reed_cluster},
    # ---- Frostline Highlands ----------------------------------------------------------
    {"id": "env.highlands.alpine_shelter", "name": "Frostline Alpine Shelter", "category": "building",
     "filename": "highlands_alpine_shelter.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_highlands_alpine_shelter},
    {"id": "env.highlands.weather_radar_dome", "name": "Frostline Weather Radar Dome", "category": "landmark",
     "filename": "highlands_weather_radar_dome.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_highlands_weather_radar_dome},
    {"id": "env.highlands.avalanche_shed", "name": "Frostline Avalanche Shed", "category": "building",
     "filename": "highlands_avalanche_shed.obj", "maxTrianglesLod0": 3000, "pivotConvention": "ground_datum_y0",
     "builder": build_highlands_avalanche_shed},
    {"id": "env.highlands.ski_lift_pylon", "name": "Frostline Ski-Lift Pylon", "category": "prop",
     "filename": "highlands_ski_lift_pylon.obj", "maxTrianglesLod0": 1500, "pivotConvention": "ground_datum_y0",
     "builder": build_highlands_ski_lift_pylon},
    {"id": "env.tree.snow_pine", "name": "Frostline Snow-Laden Spruce", "category": "tree",
     "filename": "highlands_snow_pine.obj", "maxTrianglesLod0": 4000, "pivotConvention": "ground_datum_y0",
     "builder": build_highlands_snow_pine},
]

ASSET_SPECS = [
    {
        "id": "veh.scout.s1.chassis",
        "name": "Scout S1 Chassis & Cab",
        "category": "vehicle",
        "filename": "scout_s1_chassis.obj",
        "maxTrianglesLod0": 45000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_scout_chassis,
    },
    {
        "id": "veh.scout.s1.wheel",
        "name": "Scout S1 Off-Road Wheel",
        "category": "vehicle_wheel",
        "filename": "scout_s1_wheel.obj",
        "maxTrianglesLod0": 4500,
        "pivotConvention": "axle_center",
        "builder": build_scout_wheel,
    },
    {
        "id": "env.hub.home_garage",
        "name": "Forest Home Garage Bay",
        "category": "building",
        "filename": "home_garage_bay.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_home_garage,
    },
    {
        "id": "env.hub.field_camp",
        "name": "Expedition Field Camp Shelter",
        "category": "camp",
        "filename": "field_camp_shelter.obj",
        "maxTrianglesLod0": 15000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_field_camp,
    },
    {
        "id": "env.landmark.watchtower",
        "name": "Forest Lookout Watchtower",
        "category": "landmark",
        "filename": "landmark_watchtower.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_landmark_watchtower,
    },
    {
        "id": "env.prop.relay_tower",
        "name": "Regional Radio Relay Mast",
        "category": "landmark",
        "filename": "relay_mast_tower.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_relay_tower,
    },
    {
        "id": "env.prop.salvage_cache",
        "name": "Weatherproof Salvage Cache Crate",
        "category": "prop",
        "filename": "salvage_cache_crate.obj",
        "maxTrianglesLod0": 1500,
        "pivotConvention": "ground_datum_y0",
        "builder": build_salvage_cache,
    },
    {
        "id": "env.prop.creek_gauge",
        "name": "Hydrological Creek Depth Gauge",
        "category": "prop",
        "filename": "creek_depth_gauge.obj",
        "maxTrianglesLod0": 1500,
        "pivotConvention": "ground_datum_y0",
        "builder": build_creek_gauge,
    },
    {
        "id": "env.tree.forest_pine",
        "name": "Frontier Conifer Pine Tree",
        "category": "tree",
        "filename": "forest_pine_tree.obj",
        "maxTrianglesLod0": 4000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_forest_pine,
    },
    {
        "id": "env.rock.granite_outcrop",
        "name": "Granite Outcrop Boulder",
        "category": "rock",
        "filename": "granite_boulder_outcrop.obj",
        "maxTrianglesLod0": 2000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_granite_outcrop,
    },
    {
        "id": "veh.mule.m2.chassis",
        "name": "Mule M2 Cargo Hauler Chassis",
        "category": "vehicle",
        "filename": "mule_m2_chassis.obj",
        "maxTrianglesLod0": 45000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_mule_chassis,
    },
    {
        "id": "veh.lynx.l3.chassis",
        "name": "Lynx L3 Crawler Chassis & Roll Cage",
        "category": "vehicle",
        "filename": "lynx_l3_chassis.obj",
        "maxTrianglesLod0": 45000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_lynx_chassis,
    },
    {
        "id": "veh.atlas.a4.chassis",
        "name": "Atlas A4 Expedition Rig Chassis",
        "category": "vehicle",
        "filename": "atlas_a4_chassis.obj",
        "maxTrianglesLod0": 45000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_atlas_chassis,
    },
    {
        "id": "env.landmark.bridge_span",
        "name": "Timber Creek Bridge Span",
        "category": "landmark",
        "filename": "timber_bridge_span.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_timber_bridge_span,
    },
    {
        "id": "env.landmark.city_overpass",
        "name": "Ruined City Concrete Overpass",
        "category": "landmark",
        "filename": "ruined_city_overpass.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_city_overpass,
    },
    {
        "id": "env.prop.fuel_depot_tank",
        "name": "Garage Fuel Reserve Tank",
        "category": "prop",
        "filename": "fuel_depot_tank.obj",
        "maxTrianglesLod0": 1500,
        "pivotConvention": "ground_datum_y0",
        "builder": build_fuel_depot_tank,
    },
    {
        "id": "env.prop.winch_anchor_bollard",
        "name": "Steel Winch Recovery Bollard",
        "category": "prop",
        "filename": "winch_anchor_bollard.obj",
        "maxTrianglesLod0": 1500,
        "pivotConvention": "ground_datum_y0",
        "builder": build_winch_anchor_bollard,
    },
    {
        "id": "env.prop.trail_cairn_marker",
        "name": "Frontier Stacked Stone Cairn",
        "category": "prop",
        "filename": "trail_cairn_marker.obj",
        "maxTrianglesLod0": 1500,
        "pivotConvention": "ground_datum_y0",
        "builder": build_trail_cairn_marker,
    },
    {
        "id": "env.tree.wetland_cypress",
        "name": "Wetlands Buttressed Cypress Tree",
        "category": "tree",
        "filename": "wetland_cypress_tree.obj",
        "maxTrianglesLod0": 4000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_wetland_cypress,
    },
    {
        "id": "env.rock.canyon_hoodoo",
        "name": "Red Canyon Sandstone Hoodoo Spire",
        "category": "rock",
        "filename": "canyon_sandstone_hoodoo.obj",
        "maxTrianglesLod0": 2000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_canyon_hoodoo,
    },
    {
        "id": "veh.mule.m2.wheel",
        "name": "Mule M2 Heavy Cargo Wheel",
        "category": "vehicle_wheel",
        "filename": "mule_m2_wheel.obj",
        "maxTrianglesLod0": 4500,
        "pivotConvention": "axle_center",
        "builder": build_mule_wheel,
    },
    {
        "id": "veh.lynx.l3.wheel",
        "name": "Lynx L3 Beadlock Crawler Wheel",
        "category": "vehicle_wheel",
        "filename": "lynx_l3_wheel.obj",
        "maxTrianglesLod0": 4500,
        "pivotConvention": "axle_center",
        "builder": build_lynx_wheel,
    },
    {
        "id": "veh.atlas.a4.wheel",
        "name": "Atlas A4 Expedition Planetary Wheel",
        "category": "vehicle_wheel",
        "filename": "atlas_a4_wheel.obj",
        "maxTrianglesLod0": 4500,
        "pivotConvention": "axle_center",
        "builder": build_atlas_wheel,
    },
    {
        "id": "env.hub.outpost_garage",
        "name": "Regional Outpost Garage & Dock",
        "category": "building",
        "filename": "outpost_garage_bay.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_outpost_garage,
    },
    {
        "id": "env.landmark.highland_observatory",
        "name": "Highland Weather Observatory Dome",
        "category": "landmark",
        "filename": "highland_weather_dome.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_highland_observatory,
    },
    {
        "id": "env.landmark.wetland_pump_station",
        "name": "Wetlands Sluice & Pump Station",
        "category": "landmark",
        "filename": "wetland_pump_station.obj",
        "maxTrianglesLod0": 25000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_wetland_pump_station,
    },
    {
        "id": "env.prop.solar_beacon_pod",
        "name": "Autonomous Solar Telemetry Pod",
        "category": "prop",
        "filename": "solar_telemetry_pod.obj",
        "maxTrianglesLod0": 1500,
        "pivotConvention": "ground_datum_y0",
        "builder": build_solar_beacon_pod,
    },
    {
        "id": "env.prop.cargo_pallet_stack",
        "name": "Strapped Logistics Cargo Pallet",
        "category": "prop",
        "filename": "cargo_pallet_stack.obj",
        "maxTrianglesLod0": 1500,
        "pivotConvention": "ground_datum_y0",
        "builder": build_cargo_pallet_stack,
    },
    {
        "id": "env.tree.highland_larch",
        "name": "Windswept Subalpine Highland Larch",
        "category": "tree",
        "filename": "highland_windswept_larch.obj",
        "maxTrianglesLod0": 4000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_highland_larch,
    },
    {
        "id": "env.rock.basalt_column_cluster",
        "name": "Hexagonal Basalt Column Cluster",
        "category": "rock",
        "filename": "highland_basalt_columns.obj",
        "maxTrianglesLod0": 2000,
        "pivotConvention": "ground_datum_y0",
        "builder": build_basalt_column_cluster,
    },
]


# Phase E1: the 30 core assets plus the 30 biome set pieces = 60 required models.
ASSET_SPECS = ASSET_SPECS + BIOME_ASSET_SPECS

def verify_on_disk(mirror_resources: bool = False) -> int:
    if not os.path.isfile(MANIFEST_PATH):
        print(f"ERROR: missing streaming manifest {MANIFEST_PATH}", file=sys.stderr)
        return 1

    with open(MANIFEST_PATH, "r", encoding="utf-8") as f:
        rows = json.load(f)

    if len(rows) != len(ASSET_SPECS):
        print(f"ERROR: expected {len(ASSET_SPECS)} entries in {MANIFEST_PATH}, got {len(rows)}", file=sys.stderr)
        return 1

    rows_by_id = {row["id"]: row for row in rows}
    resources_dir = os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "StreamingModels")
    if mirror_resources:
        os.makedirs(resources_dir, exist_ok=True)

    total_tris = 0
    for spec in ASSET_SPECS:
        aid = spec["id"]
        if aid not in rows_by_id:
            print(f"ERROR: missing required 3D asset '{aid}' in {MANIFEST_PATH}", file=sys.stderr)
            return 1
        row = rows_by_id[aid]
        obj_path = os.path.join(ROOT, "Assets", "StreamingAssets", row["relativePath"])
        if not os.path.isfile(obj_path):
            print(f"ERROR: missing .obj file on disk for '{aid}': {obj_path}", file=sys.stderr)
            return 1
        with open(obj_path, "rb") as f:
            raw = f.read()
        if b"\r" in raw:
            print(f"ERROR: CRLF detected in '{obj_path}'; LF line endings required", file=sys.stderr)
            return 1
        digest = hashlib.sha256(raw).hexdigest()
        if digest != row["sha256"]:
            print(f"ERROR: SHA-256 mismatch for '{aid}': manifest={row['sha256']} disk={digest}", file=sys.stderr)
            return 1
        if row["triangleCount"] <= 0 or row["triangleCount"] > row["maxTrianglesLod0"]:
            print(f"ERROR: triangle budget violation for '{aid}': {row['triangleCount']}/{row['maxTrianglesLod0']}", file=sys.stderr)
            return 1
        total_tris += row["triangleCount"]

        if mirror_resources:
            stem = os.path.splitext(os.path.basename(row["relativePath"]))[0]
            dst = os.path.join(resources_dir, f"{stem}.txt")
            with open(dst, "wb") as mf:
                mf.write(raw)

    mode_note = " + mirrored to Assets/Wayfinder/Resources/StreamingModels/" if mirror_resources else ""
    print(f"OK: verified all {len(ASSET_SPECS)}/60 3D streaming assets ({total_tris} total triangles, SHA-256 intact){mode_note}")
    return 0


ASSET_MANIFEST_HEADER = ["asset_id", "kind", "description", "source", "license", "provenance",
                         "status", "notes"]
ASSET_MANIFEST_KIND = "3D Streaming Asset"


def preserved_imports(path=MANIFEST_PATH):
    """Rows a CC0 importer owns: the generator may never rebuild one of these (LEGAL-01).

    Phase M5 imports real CC0 meshes into the same 60-row manifest. Rebuilding one from a
    deterministic builder would silently swap pinned third-party art for project geometry while the
    provenance columns still said CC0, so an imported row is preserved verbatim — bytes, sha256,
    generator string and manifest row all stay exactly as ``Tools/Art/import_cc0_assets.py`` wrote
    them. Delete the row (or flip its license back) to hand the asset back to the builders.
    """
    if not os.path.isfile(path):
        return {}
    with open(path, "r", encoding="utf-8") as f:
        rows = json.load(f)
    return {row["id"]: row for row in rows
            if str(row.get("license") or "").strip() != PROJECT_OWNED_LICENSE}


def update_asset_manifest(mesh_rows, preserved_ids=(), path=None):
    """Refreshes the Docs/ASSET_MANIFEST.csv provenance rows for every streaming mesh.

    The nine non-mesh columns stay hand-curated; this only owns provenance for the deterministic
    meshes (sha256, triangle count, pivot convention), so the manifest cannot drift from the
    generator. The block keeps its original position and order in the file, so a regeneration only
    rewrites the rows that actually changed. Rows in ``preserved_ids`` belong to the CC0 importer
    (they carry their own kind, source URL and pack credit) and are copied through untouched.
    """
    path = path or ASSET_MANIFEST_CSV
    with open(path, newline="", encoding="utf-8") as f:
        existing = list(csv.reader(f))
    header, body = existing[0], existing[1:]
    if header[:8] != ASSET_MANIFEST_HEADER:
        raise SystemExit(f"unexpected ASSET_MANIFEST.csv header: {header}")

    mesh_ids = {row["id"] for row in mesh_rows}
    preserved = set(preserved_ids)
    owned = {row[0]: row for row in body if row[0] in mesh_ids}
    kept, insert_at, seen = [], None, False
    for row in body:
        if row[0] in mesh_ids:
            if not seen:
                insert_at, seen = len(kept), True
            continue
        kept.append(row)
    if insert_at is None:
        insert_at = len(kept)

    rewritten = {}
    for row in mesh_rows:
        if row["id"] in preserved and row["id"] in owned:
            rewritten[row["id"]] = owned[row["id"]]
            continue
        rewritten[row["id"]] = [
            row["id"],
            ASSET_MANIFEST_KIND,
            f"{row['name']} Mesh (Assets/StreamingAssets/{row['relativePath']})",
            "Generated by Tools/Art/generate_streaming_assets.py",
            PROJECT_OWNED_LICENSE,
            f"Generated in-project (sha256 {row['sha256']})",
            "Final for greybox scope",
            f"Required 3D streaming asset ({row['triangleCount']}/{row['maxTrianglesLod0']} tris; "
            f"{row['pivotConvention']})",
        ]

    # Keep the order the file already uses so a regeneration only rewrites the rows that changed.
    fresh = [rewritten[existing_row[0]] for existing_row in body
             if existing_row[0] in rewritten]
    fresh += [row for asset_id, row in rewritten.items()
              if asset_id not in {existing_row[0] for existing_row in body}]
    rebuilt = kept[:insert_at] + fresh + kept[insert_at:]
    with open(path, "w", newline="", encoding="utf-8") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(header)
        writer.writerows(rebuilt)
    return len(fresh)


def main():
    parser = argparse.ArgumentParser(description="Generate or verify the 60 Wayfinder 3D streaming .obj assets (Phase E1).")
    parser.add_argument("--verify", action="store_true", help="Verify all 60 .obj files on disk against streaming_assets.json.")
    parser.add_argument("--mirror-resources", action="store_true", help="Mirror verified .obj files to Assets/Wayfinder/Resources/StreamingModels/*.txt.")
    args = parser.parse_args()

    if args.verify:
        sys.exit(verify_on_disk(mirror_resources=args.mirror_resources))

    preserved = preserved_imports()
    rows, written = generate_assets(preserved)
    print(f"Generated {written} of {len(rows)} 3D streaming assets in {STREAMING_MODELS_DIR} "
          f"({len(preserved)} CC0 import(s) left untouched)")
    for row in rows:
        marker = "preserved" if row["id"] in preserved else "generated"
        print(f"  {row['id']:28s} -> {row['relativePath']:32s} "
              f"tris={row['triangleCount']:3d}/{row['maxTrianglesLod0']:5d} "
              f"{marker} sha256={row['sha256'][:12]}…")


def generate_assets(preserved=None, models_dir=None, manifest_path=None,
                    manifest_csv=None):
    """Writes every spec the CC0 importer does not own. Returns (rows, written_count).

    ``preserved`` maps asset id -> the existing manifest row; those rows are copied through verbatim
    and their .obj files are not touched, so a regeneration can never downgrade imported CC0 art.
    The paths are parameters so the guard is testable without writing into the repository.
    """
    preserved = preserved or {}
    models_dir = models_dir or STREAMING_MODELS_DIR
    manifest_path = manifest_path or MANIFEST_PATH
    os.makedirs(models_dir, exist_ok=True)
    manifest_rows = []
    written = 0

    for spec in ASSET_SPECS:
        existing = preserved.get(spec["id"])
        if existing is not None:
            manifest_rows.append(existing)
            continue

        mesh = spec["builder"]()
        if spec["pivotConvention"] == "ground_datum_y0":
            mesh.snap_ground_datum()
        obj_text = mesh.to_obj()
        obj_bytes = obj_text.encode("utf-8")
        sha256_hex = hashlib.sha256(obj_bytes).hexdigest()
        bmin, bmax = mesh.bounds()

        out_path = os.path.join(models_dir, spec["filename"])
        with open(out_path, "wb") as f:
            f.write(obj_bytes)
        written += 1

        manifest_rows.append({
            "id": spec["id"],
            "name": spec["name"],
            "category": spec["category"],
            "relativePath": f"Models/{spec['filename']}",
            "format": "obj",
            "required": True,
            "pivotConvention": spec["pivotConvention"],
            "vertexCount": len(mesh.vertices),
            "uvCount": len(mesh.uvs),
            "normalCount": len(mesh.normals),
            "triangleCount": len(mesh.faces),
            "maxTrianglesLod0": spec["maxTrianglesLod0"],
            "boundsMin": bmin,
            "boundsMax": bmax,
            "sha256": sha256_hex,
            "license": PROJECT_OWNED_LICENSE,
            "generator": "Tools/Art/generate_streaming_assets.py",
        })

    manifest_json = json.dumps(manifest_rows, indent=2) + "\n"
    with open(manifest_path, "wb") as f:
        f.write(manifest_json.encode("utf-8"))

    update_asset_manifest(manifest_rows, preserved_ids=preserved, path=manifest_csv)
    return manifest_rows, written


if __name__ == "__main__":
    main()
