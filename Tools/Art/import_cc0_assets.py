#!/usr/bin/env python3
"""Deterministic CC0 asset importer for Wayfinder (Phase G1 meshes, Phase M5 audio).

Reads ``Tools/Art/cc0_import_map.json``. Its ``entries`` are meshes: every staged ``.obj``/``.glb`` is
normalised into a clean, pure-ASCII ``.obj`` with a predictable pivot, scale and orientation, then (with
``--apply``) written into the StreamingAssets tree. Its ``audio`` list is clips: each staged ``.ogg``/
``.wav`` is header-checked against ``Assets/Wayfinder/Resources/Audio/README.txt`` and copied verbatim
into ``Resources/Audio/<slot>``. Both halves update ``streaming_assets.json`` (meshes only) and
``Docs/ASSET_MANIFEST.csv`` (both), and both can be satisfied by already-committed output, because CI
has neither the packs nor network access.

Design rules, all of them deliberate:

* **Standard library only.** CI has no pip step, so ``struct`` + ``json`` + math is the whole toolchain.
* **License gate first.** Anything that is not exactly ``CC0 1.0`` aborts with a non-zero exit before a
  single byte is written. LEGAL-01 is not a warning.
* **Deterministic output.** Fixed float formatting, no timestamps, no comments, ASCII only, so the same
  source always produces the same bytes and therefore the same SHA-256.
* **Dry run by default in spirit.** ``--dry-run`` validates everything and writes nothing.

Usage::

    python3 Tools/Art/import_cc0_assets.py --dry-run
    python3 Tools/Art/import_cc0_assets.py --apply
    python3 Tools/Art/import_cc0_assets.py --check-manifest
    python3 Tools/Art/import_cc0_assets.py --apply --staging /path/to/ThirdParty_Staging
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import json
import math
import os
import re
import struct
import sys
import wave

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DEFAULT_MAP = os.path.join(ROOT, "Tools", "Art", "cc0_import_map.json")
DEFAULT_STREAMING_JSON = os.path.join(ROOT, "Assets", "Wayfinder", "Content", "streaming_assets.json")
DEFAULT_MANIFEST = os.path.join(ROOT, "Docs", "ASSET_MANIFEST.csv")
DEFAULT_STAGING = os.path.join(ROOT, "ThirdParty_Staging")

ALLOWED_LICENSE = "CC0 1.0"
PIVOT_MODES = ("ground_datum_y0", "axle_center")
# Mobile budget: nothing over 1K may enter the repository (LEGAL-01 / mobile texture cap).
MAX_TEXTURE_PIXELS = 1024
FLOAT_FORMAT = "{:.5f}"
MANIFEST_HEADER = ["asset_id", "kind", "description", "source", "license", "provenance", "status", "notes"]

# ------------------------------------------------------------------------------ audio slot contract
#
# The 18 slots mirror Assets/Wayfinder/Scripts/Core/AudioClipSlots.cs verbatim; drift is caught by
# Tools/Build/test_cc0_asset_importer.py, which re-parses the C# table and compares.
AUDIO_SLOTS = (
    "engine_idle", "engine_load", "tire_gravel", "tire_mud", "tire_asphalt", "winch_reel",
    "impact_thud", "ui_click", "ui_confirm", "relay_chime", "contract_complete", "horn",
    "ambient_forest", "ambient_wetlands", "ambient_canyon", "ambient_city", "ambient_highlands",
    "ambient_rain")
AMBIENT_SLOTS = tuple(slot for slot in AUDIO_SLOTS if slot.startswith("ambient_"))
AUDIO_EXTENSIONS = (".ogg", ".wav")
# Resources/Audio/README.txt asks for the whole set to stay well under 10 MB in the APK.
AUDIO_TOTAL_BUDGET_BYTES = 10 * 1024 * 1024
# README.txt technical rules: one-shots 0.05-2 s, loops and ambience 10-30 s (10 s floor waived for
# short vehicle loops, which are 2-10 s by nature), ambience stereo.
AUDIO_ONESHOT_SECONDS = (0.05, 2.0)
AUDIO_LOOP_SECONDS = (0.5, 30.0)
AUDIO_MANIFEST_KIND = "Audio Clip"
AUDIO_IGNORED_FILES = ("README.txt", ".gitkeep")


class ImportError_(Exception):
    """A validation failure that must stop the import."""


# --------------------------------------------------------------------------------------- geometry


class Mesh:
    """Minimal triangle mesh: positions, normals, uvs and triangles of vertex indices."""

    def __init__(self):
        self.positions = []      # [(x, y, z)]
        self.normals = []        # [(x, y, z)]
        self.uvs = []            # [(u, v)]
        self.triangles = []      # [(i0, i1, i2)] into positions/normals/uvs
        self.droppedTriangles = 0  # degenerate faces removed by normalize()

    @property
    def triangle_count(self):
        return len(self.triangles)

    def bounds(self):
        if not self.positions:
            return (0.0, 0.0, 0.0), (0.0, 0.0, 0.0)
        xs = [p[0] for p in self.positions]
        ys = [p[1] for p in self.positions]
        zs = [p[2] for p in self.positions]
        return (min(xs), min(ys), min(zs)), (max(xs), max(ys), max(zs))


def _rotate(x, y, z, degrees):
    """Applies an XYZ euler rotation in degrees (Unity's ZXY order is overkill for normalisation)."""
    rx, ry, rz = (math.radians(a) for a in degrees)
    # X
    cy_ = math.cos(rx)
    sy_ = math.sin(rx)
    y, z = y * cy_ - z * sy_, y * sy_ + z * cy_
    # Y
    cx_ = math.cos(ry)
    sx_ = math.sin(ry)
    x, z = x * cx_ + z * sx_, -x * sx_ + z * cx_
    # Z
    cz_ = math.cos(rz)
    sz_ = math.sin(rz)
    x, y = x * cz_ - y * sz_, x * sz_ + y * cz_
    return x, y, z


def _unit(vector):
    """Unit-length copy of a normal; a zero-length normal falls back to +Y rather than NaN."""
    length = math.sqrt(vector[0] * vector[0] + vector[1] * vector[1] + vector[2] * vector[2])
    if length < 1e-9:
        return (0.0, 1.0, 0.0)
    return (vector[0] / length, vector[1] / length, vector[2] / length)


def _degenerate(mesh, triangle):
    """Mirrors StreamingAssetCatalog.VerifyAssetContent: no repeated index, no zero-area face.

    Kenney's exported meshes carry a handful of collapsed quads; the C# verifier rejects them, so the
    importer drops them instead of shipping a file the build gate would refuse.
    """
    a, b, c = triangle
    if a == b or b == c or a == c:
        return True
    p0, p1, p2 = mesh.positions[a], mesh.positions[b], mesh.positions[c]
    ux, uy, uz = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
    wx, wy, wz = p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2]
    cx, cy, cz = uy * wz - uz * wy, uz * wx - ux * wz, ux * wy - uy * wx
    return math.sqrt(cx * cx + cy * cy + cz * cz) < 1e-6


def normalize(mesh, entry):
    """Applies rotation, pivot and scale to a mesh in place, per the mapping entry.

    Also makes the mesh legal for StreamingAssetCatalog.VerifyAssetContent: unit-length normals and no
    degenerate triangles.
    """
    rx, ry, rz = entry.get("rotateDeg", [0.0, 0.0, 0.0])
    if rx or ry or rz:
        mesh.positions = [_rotate(*p, (rx, ry, rz)) for p in mesh.positions]
        mesh.normals = [_rotate(*n, (rx, ry, rz)) for n in mesh.normals]

    lo, hi = mesh.bounds()
    # nodeName is validated (and applied) earlier: read_mesh filters the glTF nodes, validate_entry
    # rejects a filter on an OBJ or a non-string name, so normalise() has nothing left to check.
    pivot = entry.get("pivotMode", "ground_datum_y0")
    if pivot == "ground_datum_y0":
        # Feet on the ground, centred in X/Z: the convention every streaming asset in the project uses.
        offset = (-(lo[0] + hi[0]) * 0.5, -lo[1], -(lo[2] + hi[2]) * 0.5)
    elif pivot == "axle_center":
        centre = tuple((lo[i] + hi[i]) * 0.5 for i in range(3))
        offset = (-centre[0], -centre[1], -centre[2])
    else:
        raise ImportError_(f"unknown pivotMode '{pivot}' (expected one of {', '.join(PIVOT_MODES)})")
    if offset != (0.0, 0.0, 0.0):
        mesh.positions = [(p[0] + offset[0], p[1] + offset[1], p[2] + offset[2]) for p in mesh.positions]

    scale = _scale_for(entry, mesh)
    if scale != 1.0:
        mesh.positions = [(p[0] * scale, p[1] * scale, p[2] * scale) for p in mesh.positions]

    # Final hygiene, in the same space the C# verifier measures.
    mesh.normals = [_unit(n) for n in mesh.normals]
    kept = [t for t in mesh.triangles if not _degenerate(mesh, t)]
    mesh.droppedTriangles = len(mesh.triangles) - len(kept)
    mesh.triangles = kept
    return mesh


def _scale_for(entry, mesh):
    """Uniform scale from ``targetExtentMeters`` (a list, or a single height/length rule)."""
    target = entry.get("targetExtentMeters")
    if target is None:
        return 1.0
    lo, hi = mesh.bounds()
    extents = (hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2])
    if isinstance(target, (int, float)):
        largest = max(extents)
        if largest <= 0:
            return 1.0
        return float(target) / largest
    if len(target) != 3:
        raise ImportError_("targetExtentMeters must be a number or [widthX, heightY, lengthZ]")
    ratios = []
    for axis in range(3):
        want = float(target[axis])
        if want <= 0:
            continue                      # 0 means "leave this axis alone"
        if extents[axis] <= 0:
            continue
        ratios.append(want / extents[axis])
    if not ratios:
        return 1.0
    if entry.get("preserveAspectRatio", True):
        return min(ratios)                # fit inside the requested box without stretching
    return max(ratios)


# ------------------------------------------------------------------------------------------ readers


def read_obj(path):
    """Reads a wavefront OBJ, triangulating polygons and keeping per-corner uv/normal indices."""
    mesh = Mesh()
    faces = []                            # [((vi, ti, ni), ...)]
    with open(path, "r", encoding="utf-8", errors="replace") as handle:
        for line in handle:
            if not line or line[0] == "#":
                continue
            parts = line.split()
            if not parts:
                continue
            tag = parts[0]
            try:
                if tag == "v":
                    mesh.positions.append((float(parts[1]), float(parts[2]), float(parts[3])))
                elif tag == "vn":
                    mesh.normals.append((float(parts[1]), float(parts[2]), float(parts[3])))
                elif tag == "vt":
                    u = float(parts[1])
                    v = float(parts[2]) if len(parts) > 2 else 0.0
                    mesh.uvs.append((u, v))
                elif tag == "f":
                    corners = []
                    for token in parts[1:]:
                        corner = token.split("/")
                        vi = int(corner[0])
                        ti = int(corner[1]) if len(corner) > 1 and corner[1] else 0
                        ni = int(corner[2]) if len(corner) > 2 and corner[2] else 0
                        corners.append((_resolve(vi, len(mesh.positions)),
                                        _resolve(ti, len(mesh.uvs)),
                                        _resolve(ni, len(mesh.normals))))
                    for i in range(1, len(corners) - 1):
                        faces.append((corners[0], corners[i], corners[i + 1]))
            except (ValueError, IndexError) as exc:
                raise ImportError_(f"{os.path.basename(path)}: cannot parse '{line.strip()}' ({exc})")
    _build_from_faces(mesh, faces)
    return mesh


def _resolve(index, count):
    """OBJ indices are 1-based, negative means relative to the end, 0 means 'none'."""
    if index == 0:
        return 0
    if index < 0:
        return count + index
    return index - 1


def _build_from_faces(mesh, faces):
    """Deduplicates (position, uv, normal) triples so the output has exactly one vertex per corner set."""
    lookup = {}
    positions, uvs, normals = [], [], []
    for face in faces:
        triangle = []
        for vi, ti, ni in face:
            key = (vi, ti, ni)
            slot = lookup.get(key)
            if slot is None:
                slot = len(positions)
                lookup[key] = slot
                positions.append(mesh.positions[vi])
                uvs.append(mesh.uvs[ti] if 0 <= ti < len(mesh.uvs) else (0.0, 0.0))
                normals.append(mesh.normals[ni] if 0 <= ni < len(mesh.normals) else (0.0, 1.0, 0.0))
            triangle.append(slot)
        mesh.triangles.append((triangle[0], triangle[1], triangle[2]))
    mesh.positions, mesh.uvs, mesh.normals = positions, uvs, normals


COMPONENT = {5120: ("b", 1), 5121: ("B", 1), 5122: ("h", 2), 5123: ("H", 2), 5125: ("I", 4), 5126: ("f", 4)}
TYPE_COUNT = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def read_glb(path, node_names=None):
    """Reads a binary glTF 2.0 (.glb): JSON chunk + BIN chunk, POSITION/NORMAL/TEXCOORD_0/indices.

    ``node_names`` (Phase M5B) keeps only the named nodes. Kit cars are one file with a ``body`` node
    plus four ``wheel-*`` nodes, so extracting the chassis without its baked-in wheels is a name
    filter, not a re-export.
    """
    with open(path, "rb") as handle:
        data = handle.read()
    if len(data) < 12 or data[:4] != b"glTF":
        raise ImportError_(f"{os.path.basename(path)}: not a binary glTF container")
    _, _, total = struct.unpack("<III", data[:12])
    if total != len(data):
        raise ImportError_(f"{os.path.basename(path)}: header length {total} != file length {len(data)}")
    offset = 12
    gltf, blob = None, b""
    while offset + 8 <= len(data):
        length, kind = struct.unpack("<II", data[offset:offset + 8])
        chunk = data[offset + 8:offset + 8 + length]
        offset += 8 + length
        if kind == 0x4E4F534A:            # JSON
            gltf = json.loads(chunk.decode("utf-8"))
        elif kind == 0x004E4942:          # BIN
            blob = chunk
    if gltf is None:
        raise ImportError_(f"{os.path.basename(path)}: no JSON chunk")

    wanted = None
    if node_names is not None:
        if isinstance(node_names, str):
            wanted = {node_names}
        elif isinstance(node_names, (list, tuple, set)) and all(isinstance(n, str) for n in node_names):
            wanted = set(node_names)
        else:
            raise ImportError_(f"{os.path.basename(path)}: nodeName must be a string or a list of strings")
        if not wanted or not all(name.strip() for name in wanted):
            raise ImportError_(f"{os.path.basename(path)}: nodeName filter is empty")

    mesh = Mesh()
    matched = set()
    for node in gltf.get("nodes", []) or []:
        if "mesh" not in node:
            continue
        if wanted is not None:
            name = node.get("name") or ""
            if name not in wanted:
                continue
            matched.add(name)
        matrix = _node_matrix(node)
        for primitive in gltf["meshes"][node["mesh"]].get("primitives", []):
            attrs = primitive.get("attributes", {})
            if "POSITION" not in attrs:
                continue
            positions = _accessor(gltf, blob, attrs["POSITION"])
            normals = _accessor(gltf, blob, attrs["NORMAL"]) if "NORMAL" in attrs else []
            uvs = _accessor(gltf, blob, attrs["TEXCOORD_0"]) if "TEXCOORD_0" in attrs else []
            if "indices" in primitive:
                indices = [int(i[0]) for i in _accessor(gltf, blob, primitive["indices"])]
            else:
                indices = list(range(len(positions)))
            base = len(mesh.positions)
            for i, position in enumerate(positions):
                x, y, z = position[0], position[1], position[2]
                if matrix is not None:
                    x, y, z = _transform(matrix, x, y, z)
                mesh.positions.append((x, y, z))
                normal = normals[i] if i < len(normals) else (0.0, 1.0, 0.0)
                mesh.normals.append((normal[0], normal[1], normal[2]))
                uv = uvs[i] if i < len(uvs) else (0.0, 0.0)
                mesh.uvs.append((uv[0], uv[1]))
            for i in range(0, len(indices) - 2, 3):
                mesh.triangles.append((base + indices[i], base + indices[i + 1], base + indices[i + 2]))

    if wanted is not None and matched != wanted:
        missing = ", ".join(sorted(wanted - matched))
        available = ", ".join(sorted({node.get("name") or "" for node in gltf.get("nodes", [])
                                      if "mesh" in node}))
        raise ImportError_(f"{os.path.basename(path)}: nodeName '{missing}' not found "
                           f"(meshes: {available})")
    return mesh


def _node_matrix(node):
    """Returns a row-major 4x4 node transform, or None when the node is at the origin."""
    if "matrix" in node and node["matrix"]:
        m = node["matrix"]                 # glTF stores column-major
        return [[m[0], m[4], m[8], m[12]],
                [m[1], m[5], m[9], m[13]],
                [m[2], m[6], m[10], m[14]],
                [m[3], m[7], m[11], m[15]]]
    translation = node.get("translation")
    rotation = node.get("rotation")
    scale = node.get("scale")
    if not translation and not rotation and not scale:
        return None
    import_math = _quaternion_matrix(rotation) if rotation else _identity()
    if scale:
        for row in range(3):
            for col in range(3):
                import_math[row][col] *= scale[col]
    if translation:
        for row in range(3):
            import_math[row][3] += translation[row]
    return import_math


def _identity():
    return [[1.0 if r == c else 0.0 for c in range(4)] for r in range(4)]


def _quaternion_matrix(q):
    x, y, z, w = q
    n = math.sqrt(x * x + y * y + z * z + w * w) or 1.0
    x, y, z, w = x / n, y / n, z / n, w / n
    return [
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w), 0.0],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w), 0.0],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y), 0.0],
        [0.0, 0.0, 0.0, 1.0],
    ]


def _transform(matrix, x, y, z):
    return (matrix[0][0] * x + matrix[0][1] * y + matrix[0][2] * z + matrix[0][3],
            matrix[1][0] * x + matrix[1][1] * y + matrix[1][2] * z + matrix[1][3],
            matrix[2][0] * x + matrix[2][1] * y + matrix[2][2] * z + matrix[2][3])


def _accessor(gltf, blob, index):
    """Reads a tightly-packed accessor as a list of tuples."""
    accessor = gltf["accessors"][index]
    view = gltf["bufferViews"][accessor["bufferView"]]
    fmt, size = COMPONENT[accessor["componentType"]]
    count = TYPE_COUNT.get(accessor["type"], 1)
    stride = view.get("byteStride") or size * count
    start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
    out = []
    for i in range(accessor["count"]):
        base = start + i * stride
        values = struct.unpack_from("<" + fmt * count, blob, base)
        out.append(tuple(float(v) for v in values))
    return out


def read_mesh(path, node_names=None):
    suffix = os.path.splitext(path)[1].lower()
    if suffix == ".obj":
        if node_names is not None:
            raise ImportError_(f"{os.path.basename(path)}: nodeName needs a .glb (an OBJ has no nodes)")
        return read_obj(path)
    if suffix == ".glb":
        return read_glb(path, node_names)
    raise ImportError_(f"{os.path.basename(path)}: only .obj and .glb are supported")


# ------------------------------------------------------------------------------------------ writers


def write_obj(mesh, path, object_name=None):
    """Writes a deterministic, pure-ASCII OBJ. Identical input always yields identical bytes."""
    lines = ["# Wayfinder normalized asset (Tools/Art/import_cc0_assets.py)",
             "# units: metres, +Y up, +Z forward"]
    if object_name:
        # StreamingAssetCatalog.VerifyAssetContent requires 'o' to equal the manifest asset id.
        lines.append("o " + object_name)
    for (x, y, z) in mesh.positions:
        lines.append("v " + " ".join(FLOAT_FORMAT.format(v) for v in (x, y, z)))
    for (u, v) in mesh.uvs:
        lines.append("vt " + " ".join(FLOAT_FORMAT.format(c) for c in (u, v)))
    for (x, y, z) in mesh.normals:
        lines.append("vn " + " ".join(FLOAT_FORMAT.format(v) for v in (x, y, z)))
    for (a, b, c) in mesh.triangles:
        lines.append(f"f {a + 1}/{a + 1}/{a + 1} {b + 1}/{b + 1}/{b + 1} {c + 1}/{c + 1}/{c + 1}")
    text = "\n".join(lines) + "\n"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="ascii", newline="\n") as handle:
        handle.write(text)
    return text


def sha256_of(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(65536), b""):
            digest.update(chunk)
    return digest.hexdigest()


def sha256_bytes(data):
    return hashlib.sha256(data).hexdigest()


# ------------------------------------------------------------------------------------------ mapping


def load_map(path=DEFAULT_MAP, staging=None):
    if not os.path.exists(path):
        raise ImportError_(f"mapping file not found: {os.path.relpath(path, ROOT)}")
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    entries = data.get("entries", []) if isinstance(data, dict) else data
    if not isinstance(entries, list):
        raise ImportError_("mapping 'entries' must be a list")
    resolved = []
    for raw in entries:
        if raw is None:
            continue
        entry = dict(raw)
        entry.setdefault("enabled", True)
        if not entry.get("enabled", True):
            continue
        entry["_stagingRoot"] = staging or entry.get("stagingDir") or DEFAULT_STAGING
        resolved.append(entry)
    return resolved


def validate_entry(entry, asset_ids):
    """Everything that can be rejected before touching the filesystem, in the order a human reads it."""
    asset_id = (entry.get("assetId") or "").strip()
    if not asset_id:
        raise ImportError_("an entry is missing 'assetId'")
    if asset_ids is not None and asset_id not in asset_ids:
        raise ImportError_(f"{asset_id}: not present in streaming_assets.json")

    license_text = (entry.get("license") or "").strip()
    if license_text != ALLOWED_LICENSE:
        raise ImportError_(
            f"{asset_id}: license '{license_text or '(missing)'}' rejected — only '{ALLOWED_LICENSE}' is allowed (LEGAL-01)")

    source_url = (entry.get("sourceUrl") or "").strip()
    if not source_url.startswith(("http://", "https://")):
        raise ImportError_(f"{asset_id}: sourceUrl must be an absolute http(s) URL")

    source_path = (entry.get("sourcePath") or "").strip()
    if not source_path:
        raise ImportError_(f"{asset_id}: missing sourcePath")

    node_name = entry.get("nodeName")
    if node_name is not None:
        if isinstance(node_name, str):
            names = [node_name]
        elif isinstance(node_name, list) and all(isinstance(item, str) for item in node_name):
            names = node_name
        else:
            raise ImportError_(f"{asset_id}: nodeName must be a string or a list of strings")
        if not names or not all(name.strip() for name in names):
            raise ImportError_(f"{asset_id}: nodeName cannot be empty")
        if os.path.splitext(source_path)[1].lower() != ".glb":
            raise ImportError_(f"{asset_id}: nodeName needs a .glb source (an OBJ has no nodes)")

    pivot = entry.get("pivotMode", "ground_datum_y0")
    if pivot not in PIVOT_MODES:
        raise ImportError_(f"{asset_id}: pivotMode '{pivot}' is not one of {', '.join(PIVOT_MODES)}")

    budget = entry.get("maxTrianglesLod0")
    if budget is not None and (not isinstance(budget, int) or budget <= 0):
        raise ImportError_(f"{asset_id}: maxTrianglesLod0 must be a positive integer")

    texture = entry.get("textureMaxPixels")
    if texture is not None and int(texture) > MAX_TEXTURE_PIXELS:
        raise ImportError_(
            f"{asset_id}: texture {texture}px exceeds the {MAX_TEXTURE_PIXELS}px mobile cap")
    return asset_id


def prepare(entry, asset_ids, staging=None):
    """Validates and normalises one entry. Returns (entry, mesh, destination path)."""
    asset_id = validate_entry(entry, asset_ids)
    staging_root = staging or entry["_stagingRoot"]
    source = entry["sourcePath"]
    source_abs = source if os.path.isabs(source) else os.path.join(staging_root, source)
    if not os.path.exists(source_abs):
        raise ImportError_(f"{asset_id}: staged source not found at {os.path.relpath(source_abs, ROOT)}")

    mesh = normalize(read_mesh(source_abs, entry.get("nodeName")), entry)
    if mesh.triangle_count <= 0:
        raise ImportError_(f"{asset_id}: the source has no triangles")

    budget = entry.get("maxTrianglesLod0")
    if budget is not None and mesh.triangle_count > budget:
        raise ImportError_(
            f"{asset_id}: {mesh.triangle_count} triangles exceeds the {budget} LOD0 budget")

    destination = entry.get("destination")
    if not destination:
        raise ImportError_(f"{asset_id}: missing 'destination' (path under Assets/StreamingAssets)")
    destination_abs = destination if os.path.isabs(destination) else os.path.join(ROOT, destination)
    return entry, mesh, destination_abs


def apply_entry(entry, mesh, destination_abs):
    """Writes the OBJ, then returns its hash and triangle count for the metadata updates."""
    write_obj(mesh, destination_abs, object_name=entry["assetId"])
    return sha256_of(destination_abs), mesh.triangle_count


# ------------------------------------------------------------------------------------------- audio


def read_audio_info(path):
    """Reads codec, channels, sample rate and duration straight from an .ogg or .wav header.

    Standard library only (CI has no pip step, and ``ffprobe`` is not on the build image). The Ogg
    reader walks the page headers for the identification packet and the final granule position, which
    is where Vorbis and Opus both record the exact sample count.
    """
    suffix = os.path.splitext(path)[1].lower()
    if suffix == ".wav":
        with wave.open(path, "rb") as handle:
            frames = handle.getnframes()
            rate = handle.getframerate()
            channels = handle.getnchannels()
        return {"codec": "pcm", "channels": channels, "sample_rate": rate,
                "duration": frames / float(rate) if rate else 0.0}
    if suffix != ".ogg":
        raise ImportError_(f"{os.path.basename(path)}: only .ogg and .wav are supported")

    with open(path, "rb") as handle:
        data = handle.read()
    if len(data) < 28 or data[:4] != b"OggS":
        raise ImportError_(f"{os.path.basename(path)}: not an Ogg container")

    offset, packet, packet_head, last_granule = 0, b"", None, 0
    while offset + 27 <= len(data):
        if data[offset:offset + 4] != b"OggS":
            raise ImportError_(f"{os.path.basename(path)}: bad Ogg page at byte {offset}")
        granule, = struct.unpack("<q", data[offset + 6:offset + 14])
        if granule > 0:
            last_granule = granule
        segment_count = data[offset + 26]
        segments = data[offset + 27:offset + 27 + segment_count]
        body_start = offset + 27 + segment_count
        body = data[body_start:body_start + sum(segments)]
        if packet_head is None:
            cursor = 0
            for size in segments:
                packet += body[cursor:cursor + size]
                cursor += size
                if size < 255:
                    packet_head, packet = packet, b""
                    break
        offset = body_start + sum(segments)

    if packet_head is None:
        raise ImportError_(f"{os.path.basename(path)}: no Ogg identification packet")
    if packet_head.startswith(b"\x01vorbis"):
        channels = packet_head[11]
        sample_rate, = struct.unpack("<I", packet_head[12:16])
        codec = "vorbis"
    elif packet_head.startswith(b"OpusHead"):
        channels = packet_head[9]
        sample_rate = 48000                     # Opus granule positions are always 48 kHz based
        codec = "opus"
    else:
        raise ImportError_(f"{os.path.basename(path)}: unsupported Ogg codec "
                           f"({packet_head[:8].hex()}); Vorbis or Opus required")
    return {"codec": codec, "channels": channels, "sample_rate": sample_rate,
            "duration": last_granule / float(sample_rate) if sample_rate else 0.0}


def load_audio_map(path=DEFAULT_MAP, staging=None):
    """Returns the enabled entries of the mapping file's ``audio`` list."""
    if not os.path.exists(path):
        raise ImportError_(f"mapping file not found: {os.path.relpath(path, ROOT)}")
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    raw_entries = data.get("audio", []) if isinstance(data, dict) else []
    if not isinstance(raw_entries, list):
        raise ImportError_("mapping 'audio' must be a list")
    resolved = []
    for raw in raw_entries:
        if raw is None:
            continue
        entry = dict(raw)
        entry.setdefault("enabled", True)
        if not entry.get("enabled", True):
            continue
        entry["_stagingRoot"] = staging or entry.get("stagingDir") or DEFAULT_STAGING
        resolved.append(entry)
    return resolved


def audio_asset_id(entry):
    return "audio." + entry["slot"]


def validate_audio_entry(entry):
    """The audio equivalent of ``validate_entry``: slot, licence, URL and file type, before any copy."""
    slot = (entry.get("slot") or "").strip()
    if not slot:
        raise ImportError_("an audio entry is missing 'slot'")
    if slot not in AUDIO_SLOTS:
        raise ImportError_(f"audio slot '{slot}' is not one of the {len(AUDIO_SLOTS)} slots in "
                           f"AudioClipSlots.cs")

    license_text = (entry.get("license") or "").strip()
    if license_text != ALLOWED_LICENSE:
        raise ImportError_(
            f"audio.{slot}: license '{license_text or '(missing)'}' rejected — only "
            f"'{ALLOWED_LICENSE}' may cover shipped art (LEGAL-01)")

    source_url = (entry.get("sourceUrl") or "").strip()
    if not source_url.startswith(("http://", "https://")):
        raise ImportError_(f"audio.{slot}: sourceUrl must be an absolute http(s) URL")

    source_path = (entry.get("sourcePath") or "").strip()
    if not source_path:
        raise ImportError_(f"audio.{slot}: missing sourcePath")
    if os.path.splitext(source_path)[1].lower() not in AUDIO_EXTENSIONS:
        raise ImportError_(f"audio.{slot}: sourcePath must be "
                           f"{' or '.join(AUDIO_EXTENSIONS)}")
    return slot


def audio_destination(entry, audio_dir=None):
    folder = audio_dir or os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Audio")
    suffix = os.path.splitext(entry["sourcePath"])[1].lower()
    return os.path.join(folder, entry["slot"] + suffix)


def prepare_audio(entry, staging=None, audio_dir=None):
    """Validates one audio entry and reads its header. Returns (entry, info, destination path)."""
    slot = validate_audio_entry(entry)
    staging_root = staging or entry["_stagingRoot"]
    source = entry["sourcePath"]
    source_abs = source if os.path.isabs(source) else os.path.join(staging_root, source)
    if not os.path.exists(source_abs):
        raise ImportError_(f"audio.{slot}: staged source not found at "
                           f"{os.path.relpath(source_abs, ROOT)}")
    info = read_audio_info(source_abs)

    loop = bool(entry.get("loop", False))
    low, high = AUDIO_LOOP_SECONDS if loop else AUDIO_ONESHOT_SECONDS
    if not low <= info["duration"] <= high:
        raise ImportError_(f"audio.{slot}: {info['duration']:.2f} s is outside the "
                           f"{low}-{high} s {'loop' if loop else 'one-shot'} window (Resources/Audio/README.txt)")
    if slot in AMBIENT_SLOTS and info["channels"] < 2:
        raise ImportError_(f"audio.{slot}: ambience beds must be stereo (README.txt), got "
                           f"{info['channels']} channel(s)")
    return entry, info, audio_destination(entry, audio_dir)


def apply_audio(entry, info, destination_abs):
    """Copies the staged bytes verbatim (no re-encode, so the SHA-256 is the pack's own bytes)."""
    staging_root = entry["_stagingRoot"]
    source = entry["sourcePath"]
    source_abs = source if os.path.isabs(source) else os.path.join(staging_root, source)
    os.makedirs(os.path.dirname(destination_abs), exist_ok=True)
    for suffix in AUDIO_EXTENSIONS:              # one file per slot: drop a stale other-format clip
        stale = os.path.splitext(destination_abs)[0] + suffix
        if stale != destination_abs and os.path.exists(stale):
            os.remove(stale)
    with open(source_abs, "rb") as handle:
        payload = handle.read()
    with open(destination_abs, "wb") as handle:
        handle.write(payload)
    return sha256_bytes(payload)


def describe_audio(info):
    """Human-readable provenance: duration, rate, channel layout and codec."""
    layout = "mono" if info["channels"] == 1 else ("stereo" if info["channels"] == 2
                                                   else f"{info['channels']}ch")
    return (f"{info['duration']:.2f} s · {info['sample_rate'] / 1000.0:.1f} kHz {layout} · "
            f"{info['codec']}")


def upsert_audio_manifest(path, entry, sha256, info, destination_rel):
    """Writes the audio row: exact URL, CC0 1.0, header facts and the SHA-256 of the copied bytes."""
    return _manifest_upsert(path, audio_asset_id(entry), {
        "kind": AUDIO_MANIFEST_KIND,
        "description": entry.get("description") or entry["slot"],
        "source": entry["sourceUrl"],
        "license": ALLOWED_LICENSE,
        "provenance": f"{entry.get('packName', 'CC0 pack')} · {describe_audio(info)} · sha256 {sha256}",
        "status": "Imported",
        "notes": destination_rel,
    })


def audio_imported(entry, manifest_path=DEFAULT_MANIFEST, audio_dir=None):
    """True when the slot is already shipped with exactly these bytes and this source URL.

    Lets ``--dry-run`` (and CI, which has no staging directory and no network) validate the committed
    state instead of demanding the pack it was imported from.
    """
    destination = audio_destination(entry, audio_dir)
    if not os.path.exists(destination):
        return False
    rows, _ = load_manifest(manifest_path)
    asset_id = audio_asset_id(entry)
    digest = sha256_of(destination)
    for row in rows:
        if row.get("asset_id") != asset_id:
            continue
        blob = " ".join(str(value or "") for value in row.values())
        if (row.get("license") == ALLOWED_LICENSE
                and row.get("source") == entry["sourceUrl"]
                and digest in blob):
            return True
    return False


def check_audio(manifest_path=DEFAULT_MANIFEST, audio_dir=None):
    """Verifies the shipped audio: known slots, one file per slot, manifest row, hash, total size."""
    folder = audio_dir or os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Audio")
    problems = []
    rows, _ = load_manifest(manifest_path)
    rows_by_id = {row.get("asset_id"): row for row in rows}

    shipped = {}
    if os.path.isdir(folder):
        for name in sorted(os.listdir(folder)):
            if name in AUDIO_IGNORED_FILES or name.endswith(".meta"):
                continue
            path = os.path.join(folder, name)
            if not os.path.isfile(path):
                continue
            slot, suffix = os.path.splitext(name)
            if suffix.lower() not in AUDIO_EXTENSIONS:
                problems.append(f"audio: '{name}' is not an .ogg/.wav clip")
                continue
            if slot not in AUDIO_SLOTS:
                problems.append(f"audio: '{name}' does not match a slot in AudioClipSlots.cs")
                continue
            if slot in shipped:
                problems.append(f"audio: two files claim slot '{slot}' "
                                f"({os.path.basename(shipped[slot])}, {name})")
                continue
            shipped[slot] = path

    total = 0
    for slot, path in shipped.items():
        name = os.path.basename(path)
        total += os.path.getsize(path)
        asset_id = "audio." + slot
        row = rows_by_id.get(asset_id)
        digest = sha256_of(path)
        if row is None:
            problems.append(f"{asset_id}: shipped {name} has no ASSET_MANIFEST.csv row")
            continue
        if row.get("license") != ALLOWED_LICENSE:
            problems.append(f"{asset_id}: license must be exactly '{ALLOWED_LICENSE}' (LEGAL-01)")
        if not (row.get("source") or "").startswith(("http://", "https://")):
            problems.append(f"{asset_id}: a CC0 audio row needs its exact download URL as source")
        if digest not in " ".join(str(value or "") for value in row.values()):
            problems.append(f"{asset_id}: sha256 {digest[:12]}… does not match the manifest row")
        try:
            read_audio_info(path)
        except ImportError_ as exc:
            problems.append(f"{asset_id}: {exc}")

    broken = [row.get("asset_id") for row in rows
              if row.get("kind") == AUDIO_MANIFEST_KIND
              and (row.get("asset_id") or "").replace("audio.", "") not in shipped]
    for asset_id in broken:
        problems.append(f"{asset_id}: manifest row has no clip in Resources/Audio/")

    if total > AUDIO_TOTAL_BUDGET_BYTES:
        problems.append(f"audio: {total / 1024.0 / 1024.0:.2f} MB exceeds the "
                        f"{AUDIO_TOTAL_BUDGET_BYTES / 1024 / 1024:.0f} MB APK budget")
    return problems


# --------------------------------------------------------------------------------- metadata updates


def update_streaming_assets(path, updates):
    """Recomputes sha256 / triangleCount / vertexCount / bounds for the touched asset ids."""
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    by_id = {row.get("id"): row for row in data if isinstance(row, dict)}
    missing = [asset_id for asset_id in updates if asset_id not in by_id]
    if missing:
        raise ImportError_("streaming_assets.json is missing: " + ", ".join(missing))
    for asset_id, payload in updates.items():
        row = by_id[asset_id]
        row["sha256"] = payload["sha256"]
        row["triangleCount"] = payload["triangles"]
        row["vertexCount"] = payload["vertices"]
        row["uvCount"] = payload["vertices"]
        row["normalCount"] = payload["vertices"]
        row["boundsMin"] = [round(v, 5) for v in payload["boundsMin"]]
        row["boundsMax"] = [round(v, 5) for v in payload["boundsMax"]]
        row["format"] = "obj"
        row["license"] = payload["license"]
        row["generator"] = "Tools/Art/import_cc0_assets.py"
        row["sourceUrl"] = payload["sourceUrl"]
        row["packName"] = payload["packName"]
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(data, handle, indent=2)
        handle.write("\n")
    return data


def load_manifest(path):
    if not os.path.exists(path):
        return [], list(MANIFEST_HEADER)
    with open(path, "r", encoding="utf-8", newline="") as handle:
        reader = csv.DictReader(handle)
        header = reader.fieldnames or list(MANIFEST_HEADER)
        rows = [dict(row) for row in reader]
    return rows, header


def _manifest_upsert(path, asset_id, values):
    """Adds or refreshes one manifest row in place, keeping every other row byte-for-byte."""
    rows, header = load_manifest(path)
    row = None
    for existing in rows:
        if existing.get("asset_id") == asset_id:
            row = existing
            break
    if row is None:
        row = {"asset_id": asset_id}
        rows.append(row)
    row.update(values)
    row["asset_id"] = asset_id
    os.makedirs(os.path.dirname(path) or ".", exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=header, lineterminator="\n")
        writer.writeheader()
        for existing in rows:
            writer.writerow({key: existing.get(key, "") for key in header})
    return rows


def upsert_manifest(path, entry, sha256, triangles):
    """Adds or refreshes one row. Rows that already exist keep their original description."""
    return _manifest_upsert(path, entry["assetId"], {
        "kind": entry.get("kind", "Model"),
        "description": entry.get("description") or entry.get("packName", ""),
        "source": entry["sourceUrl"],
        "license": ALLOWED_LICENSE,
        "provenance": (f"{entry.get('packName', 'CC0 pack')} · {triangles} tris · sha256 {sha256}"
                       + (f" · {entry['licenseEvidence']}" if entry.get("licenseEvidence") else "")),
        "status": "Imported",
        "notes": entry.get("sourcePath", ""),
    })


HASH_RE = re.compile(r"\b[0-9a-f]{64}\b")
# Licenses that can never cover a shipped art asset (LEGAL-01). Code dependencies are separate rows and
# carry MIT/Apache-style licenses, so the check looks for the art-restricting families by name.
RESTRICTED_LICENSE_MARKERS = ("CC-BY", "CCBY", "GPL", "NONCOMMERCIAL", "NON-COMMERCIAL", "CC-ND", "CC-ND")


def check_manifest(manifest_path=DEFAULT_MANIFEST, root=ROOT):
    """Verifies the license and source columns, and the CC0 rules, for every manifest row.

    The repository ships many kinds of row — project-generated meshes, MIT toolchain libraries, an
    owner-supplied brief — so the check is not "everything is CC0". It is: every row says where it came
    from, and any row that claims CC0 must be exactly `CC0 1.0`, link to its download URL, and record a
    SHA-256 so a later tamper is detectable.
    """
    rows, _ = load_manifest(manifest_path)
    problems = []
    for row in rows:
        asset_id = (row.get("asset_id") or "").strip()
        if not asset_id:
            problems.append("a manifest row has no asset_id")
            continue
        license_text = (row.get("license") or "").strip()
        if not license_text:
            problems.append(f"{asset_id}: no license recorded")
        source = (row.get("source") or "").strip()
        if not source:
            problems.append(f"{asset_id}: no source recorded")

        squashed = license_text.upper().replace(" ", "").replace("_", "-")
        if any(marker in squashed for marker in RESTRICTED_LICENSE_MARKERS):
            problems.append(
                f"{asset_id}: license '{license_text}' is rejected — only '{ALLOWED_LICENSE}' may cover shipped art (LEGAL-01)")

        if "CC0" in license_text:
            if license_text != ALLOWED_LICENSE:
                problems.append(
                    f"{asset_id}: license '{license_text}' must be exactly '{ALLOWED_LICENSE}' (LEGAL-01)")
            if not source.startswith(("http://", "https://")):
                problems.append(f"{asset_id}: a CC0 row needs its exact download URL as source")
            blob = " ".join(str(value or "") for value in row.values())
            if not HASH_RE.search(blob):
                problems.append(f"{asset_id}: a CC0 row must record the file SHA-256")
    return problems


def verify_manifest_hashes(manifest_path, streaming_json, assets_root=None):
    """Cross-checks recorded SHA-256 values against streaming_assets.json and the files on disk."""
    rows, _ = load_manifest(manifest_path)
    root = assets_root or os.path.join(ROOT, "Assets", "StreamingAssets")
    with open(streaming_json, "r", encoding="utf-8") as handle:
        assets = {row.get("id"): row for row in json.load(handle)}
    problems = []
    for row in rows:
        asset_id = row.get("asset_id")
        asset = assets.get(asset_id)
        if asset is None:
            continue
        recorded = asset.get("sha256")
        relative = asset.get("relativePath")
        if not recorded or not relative:
            continue
        path = os.path.join(root, relative)
        if not os.path.exists(path):
            problems.append(f"{asset_id}: {relative} is missing on disk")
            continue
        actual = sha256_of(path)
        if actual != recorded:
            problems.append(f"{asset_id}: sha256 on disk {actual[:12]}… != streaming_assets.json {recorded[:12]}…")
    return problems


# ------------------------------------------------------------------------------------------------ main


def model_imported(entry, streaming_json=DEFAULT_STREAMING_JSON):
    """True when the asset already carries this exact CC0 import (URL, pack and file hash).

    The repository commits the imported results, not the packs, so CI has neither a staging directory
    nor network access. ``--dry-run`` therefore validates committed state instead of failing on a
    staging path that only exists on the machine that ran the import.
    """
    destination = entry.get("destination")
    if not destination:
        return False
    destination_abs = destination if os.path.isabs(destination) else os.path.join(ROOT, destination)
    if not os.path.exists(destination_abs) or not os.path.exists(streaming_json):
        return False
    with open(streaming_json, "r", encoding="utf-8") as handle:
        rows = {row.get("id"): row for row in json.load(handle) if isinstance(row, dict)}
    row = rows.get(entry.get("assetId"))
    if row is None:
        return False
    return (row.get("license") == ALLOWED_LICENSE
            and row.get("sourceUrl") == entry.get("sourceUrl")
            and row.get("packName") == entry.get("packName", "")
            and row.get("sha256") == sha256_of(destination_abs))


def run(apply=False, map_path=DEFAULT_MAP, streaming_json=DEFAULT_STREAMING_JSON,
        manifest=DEFAULT_MANIFEST, staging=None, assets=None, audio_dir=None):
    """Runs the whole pipeline and returns a report dict. ``apply=False`` is a full dry run."""
    entries = load_map(map_path, staging)
    audio_entries = load_audio_map(map_path, staging)
    asset_ids = None
    if os.path.exists(streaming_json):
        with open(streaming_json, "r", encoding="utf-8") as handle:
            asset_ids = {row.get("id") for row in json.load(handle) if isinstance(row, dict)}

    report = {"applied": [], "validated": [], "skipped": [], "errors": [],
              "satisfied": [], "audioApplied": [], "audioValidated": [], "audioSatisfied": [],
              "droppedTriangles": {}}
    updates = {}
    for entry in entries:
        try:
            asset_id = validate_entry(entry, asset_ids)
            source = entry["sourcePath"]
            source_abs = source if os.path.isabs(source) else os.path.join(
                staging or entry["_stagingRoot"], source)
            if not os.path.exists(source_abs):
                if model_imported(entry, streaming_json):
                    report["validated"].append(asset_id)
                    report["satisfied"].append(asset_id)
                    continue
                raise ImportError_(f"{asset_id}: staged source not found at "
                                   f"{os.path.relpath(source_abs, ROOT)}")
            entry, mesh, destination = prepare(entry, asset_ids, staging)
            report["validated"].append(entry["assetId"])
            if not apply:
                continue
            sha256, triangles = apply_entry(entry, mesh, destination)
            if mesh.droppedTriangles:
                report["droppedTriangles"][entry["assetId"]] = mesh.droppedTriangles
            lo, hi = mesh.bounds()
            updates[entry["assetId"]] = {
                "sha256": sha256,
                "triangles": triangles,
                "vertices": len(mesh.positions),
                "boundsMin": lo,
                "boundsMax": hi,
                "license": ALLOWED_LICENSE,
                "sourceUrl": entry["sourceUrl"],
                "packName": entry.get("packName", ""),
            }
            upsert_manifest(manifest, entry, sha256, triangles)
            report["applied"].append(entry["assetId"])
            if assets is not None:
                assets.append(entry["assetId"])
        except ImportError_ as exc:
            report["errors"].append(str(exc))

    if apply and updates and os.path.exists(streaming_json):
        update_streaming_assets(streaming_json, updates)

    for entry in audio_entries:
        try:
            slot = validate_audio_entry(entry)
            source = entry["sourcePath"]
            source_abs = source if os.path.isabs(source) else os.path.join(
                staging or entry["_stagingRoot"], source)
            if not os.path.exists(source_abs):
                if audio_imported(entry, manifest, audio_dir):
                    report["audioValidated"].append(slot)
                    report["audioSatisfied"].append(slot)
                    continue
                raise ImportError_(f"audio.{slot}: staged source not found at "
                                   f"{os.path.relpath(source_abs, ROOT)}")
            entry, info, destination = prepare_audio(entry, staging, audio_dir)
            report["audioValidated"].append(slot)
            if not apply:
                continue
            sha256 = apply_audio(entry, info, destination)
            destination_rel = os.path.relpath(destination, ROOT).replace(os.sep, "/")
            upsert_audio_manifest(manifest, entry, sha256, info, destination_rel)
            report["audioApplied"].append(slot)
        except ImportError_ as exc:
            report["errors"].append(str(exc))
    return report


def main(argv=None):
    parser = argparse.ArgumentParser(description="Deterministic CC0 asset importer (Phase G1).")
    parser.add_argument("--dry-run", action="store_true", help="validate only, write nothing")
    parser.add_argument("--apply", action="store_true", help="write normalized OBJ + metadata")
    parser.add_argument("--check-manifest", action="store_true", help="verify the manifest and hashes")
    parser.add_argument("--staging", default=None, help="staging directory holding the CC0 sources")
    parser.add_argument("--map", default=DEFAULT_MAP)
    parser.add_argument("--streaming-json", default=DEFAULT_STREAMING_JSON)
    parser.add_argument("--manifest", default=DEFAULT_MANIFEST)
    parser.add_argument("--audio-dir", default=None,
                        help="Resources/Audio directory (defaults to the shipped one)")
    args = parser.parse_args(argv)

    if args.check_manifest:
        problems = check_manifest(args.manifest) + verify_manifest_hashes(args.manifest, args.streaming_json)
        problems += check_audio(args.manifest, args.audio_dir)
        for problem in problems:
            print(f"manifest: {problem}")
        print(f"check-manifest: {'FAILED' if problems else 'OK'} ({len(problems)} problem(s))")
        return 1 if problems else 0

    apply = args.apply and not args.dry_run
    report = run(apply=apply, map_path=args.map, streaming_json=args.streaming_json,
                 manifest=args.manifest, staging=args.staging, audio_dir=args.audio_dir)

    for asset_id in report["validated"]:
        if asset_id not in report["satisfied"]:
            print(f"validated  {asset_id}")
    for asset_id in report["satisfied"]:
        print(f"satisfied  {asset_id} (already imported, pack not staged)")
    for asset_id in report["applied"]:
        print(f"imported   {asset_id}")
    for slot in report["audioValidated"]:
        if slot not in report["audioSatisfied"]:
            print(f"validated  audio.{slot}")
    for slot in report["audioSatisfied"]:
        print(f"satisfied  audio.{slot} (already imported, pack not staged)")
    for slot in report["audioApplied"]:
        print(f"imported   audio.{slot}")
    for asset_id, dropped in report["droppedTriangles"].items():
        print(f"cleaned    {asset_id}: dropped {dropped} degenerate triangle(s)")
    for error in report["errors"]:
        print(f"error      {error}")
    mode = "apply" if apply else "dry-run"
    print(f"{mode}: {len(report['validated'])} + {len(report['audioValidated'])} validated, "
          f"{len(report['applied'])} + {len(report['audioApplied'])} written, "
          f"{len(report['errors'])} error(s)")
    return 1 if report["errors"] else 0


if __name__ == "__main__":
    sys.exit(main())
