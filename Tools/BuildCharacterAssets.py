#!/usr/bin/env python3
"""
Builds clean articulated 3D character meshes (.bytes), multi-view baked RGBA UV
atlases (*_Atlas.png), and clean transparent Lobby portraits (*_Portrait.png)
for all six Riftbound heroes from the approved 8-angle turnaround sheets and
source face studies.

Output goes to Riftbound-Duel/Assets/Resources/Fighters/:
  H01.bytes, H01_Atlas.png, H01_Portrait.png ... H06.*
"""

import io
import math
import os
import struct
import zipfile
from collections import deque
import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PKG_ROOT = os.path.dirname(ROOT)
TURNAROUND_DIR = os.path.join(PKG_ROOT, "Riftbound-Hero-Turnarounds")
SOURCE_ZIP = os.path.join(PKG_ROOT, "Riftbound-Hero-Source-Images.zip")
OUT_DIR = os.path.join(ROOT, "Assets", "Resources", "Fighters")

TURNAROUND_FILES = [
    ("H01", "H01-gravity-hero-8-Angle-Turnaround.png", "H01-gravity-hero/face.jpg"),
    ("H02", "H02-malik-8-Angle-Turnaround.png", "H02-malik/face.jpg"),
    ("H03", "H03-noura-8-Angle-Turnaround.png", "H03-noura/face.jpg"),
    ("H04", "H04-layla-8-Angle-Turnaround.png", "H04-layla/face.jpg"),
    ("H05", "H05-echo-wraith-8-Angle-Turnaround.png", None),
    ("H06", "H06-mirror-mimic-8-Angle-Turnaround.png", None),
]

SCALE = 1.92 / 514.0  # meters per turnaround pixel
ATLAS_SIZE = 2048
HEAD_RECT = (0, 0, 1024, 896)        # head tile (x0, y0, x1, y1) in atlas pixels
PATCH_STRIP = (0, 896, 1024, 1024)   # facial detail patch tiles (lids, brows, jaw, irises)
PREVIEW_DIR = os.environ.get("RB_PREVIEW_DIR", os.path.join(ROOT, "Tools", "previews"))

# Landmarks of the front bust study (first panel of face.jpg), in panel pixels, and the matching rows of the
# turnaround front view. They place a sculpted head under the high-resolution face photo:
#   crown/brow/eye/nose/mouth/chin rows, pupils = (character right eye, character left eye) columns, cx = face midline.
#   t_crown/t_eye/t_chin = the same rows in the turnaround cell (sets the mesh scale and height).
#   lids = which eyes are open and get animated lids/brows (character right, character left).
#   p2/p3 = the 3/4 (character-left side) and near-profile (character-right side) studies in full-image columns:
#   eye row, nose tip column, near pupil column and ear column. They fit each study's yaw and position.
FACE_STUDY = {
    "H01": dict(crown=15, brow=326, eye=347, pupils=(264, 404), nose=454, mouth=493, chin=580, cx=334,
                t_crown=11, t_eye=53, t_chin=80, lids=(True, False), elf=True,
                p2=dict(eye=349, nose=773, pupil=924, ear=1080), p3=dict(eye=349, nose=1797, pupil=1673, ear=1473)),
    "H02": dict(crown=25, brow=208, eye=233, pupils=(307, 420), nose=305, mouth=350, chin=405, cx=363,
                t_crown=12, t_eye=46, t_chin=71, lids=(True, True), elf=False,
                p2=dict(eye=230, nose=903, pupil=1019, ear=1163), p3=dict(eye=230, nose=1994, pupil=1876, ear=1721)),
    "H03": dict(crown=45, brow=265, eye=291, pupils=(308, 424), nose=371, mouth=414, chin=468, cx=366,
                t_crown=10, t_eye=49, t_chin=77, lids=(True, True), elf=False,
                p2=dict(eye=285, nose=909, pupil=1001, ear=1159), p3=dict(eye=285, nose=2004, pupil=1925, ear=1750)),
    "H04": dict(crown=18, brow=227, eye=255, pupils=(332, 440), nose=335, mouth=379, chin=438, cx=386,
                t_crown=11, t_eye=49, t_chin=77, lids=(True, True), elf=False,
                p2=dict(eye=250, nose=948, pupil=1035, ear=1163), p3=dict(eye=250, nose=1985, pupil=1853, ear=None)),
}

# Stylised glowing eyes for the faceless heroes: turnaround cell (x offset from head centre px, row px), radius (m)
GLOW_EYES = {
    "H05": dict(dx=7.0, row=52, rx=0.0105, ry=0.0080),
    "H06": dict(dx=5.5, row=44, rx=0.0100, ry=0.0038),
}

# Per-hero anatomical & signature part configuration in 362x543 turnaround cell coordinates
HERO_CFG = {
    "H01": dict(
        floor_y=526, top_y=12, neck_y=77, shoulder_y=105, chest_y=138, waist_y=198, hip_y=236,
        knee_y=386, ankle_y=492, coat_top_y=188, coat_bot_y=375,
        arm_sh_x=53, arm_sh_y=114, arm_el_x=78, arm_el_y=188, arm_wr_x=94, arm_wr_y=252, arm_tip_y=302,
        leg_hip_x=29, leg_knee_x=42, leg_ank_x=49,
        head_steps=28, head_smooth=True, wraith=False, mirror=False,
        braid=False, cape=False, cowl=False, pauldrons=False, collar=False,
        skirt_mode="split_asym",
    ),
    "H02": dict(
        floor_y=525, top_y=12, neck_y=72, shoulder_y=102, chest_y=138, waist_y=192, hip_y=232,
        knee_y=386, ankle_y=492, coat_top_y=184, coat_bot_y=362,
        arm_sh_x=54, arm_sh_y=114, arm_el_x=80, arm_el_y=188, arm_wr_x=96, arm_wr_y=252, arm_tip_y=302,
        leg_hip_x=29, leg_knee_x=43, leg_ank_x=50,
        head_steps=28, head_smooth=True, wraith=False, mirror=False,
        braid=False, cape=True, cowl=False, pauldrons=False, collar=False,
        skirt_mode="split_sym",
    ),
    "H03": dict(
        floor_y=526, top_y=10, neck_y=80, shoulder_y=103, chest_y=136, waist_y=190, hip_y=228,
        knee_y=386, ankle_y=492, coat_top_y=182, coat_bot_y=368,
        arm_sh_x=49, arm_sh_y=112, arm_el_x=73, arm_el_y=186, arm_wr_x=88, arm_wr_y=250, arm_tip_y=298,
        leg_hip_x=28, leg_knee_x=40, leg_ank_x=47,
        head_steps=28, head_smooth=True, wraith=False, mirror=False,
        braid=True, cape=False, cowl=False, pauldrons=True, collar=False,
        skirt_mode="split_sym",
    ),
    "H04": dict(
        floor_y=527, top_y=11, neck_y=84, shoulder_y=105, chest_y=136, waist_y=192, hip_y=230,
        knee_y=386, ankle_y=492, coat_top_y=184, coat_bot_y=375,
        arm_sh_x=48, arm_sh_y=113, arm_el_x=73, arm_el_y=187, arm_wr_x=89, arm_wr_y=250, arm_tip_y=298,
        leg_hip_x=27, leg_knee_x=40, leg_ank_x=47,
        head_steps=28, head_smooth=True, wraith=False, mirror=False,
        braid=False, cape=False, cowl=True, pauldrons=False, collar=False,
        skirt_mode="split_asym",
    ),
    "H05": dict(
        floor_y=524, top_y=15, neck_y=72, shoulder_y=100, chest_y=140, waist_y=198, hip_y=235,
        knee_y=370, ankle_y=495, coat_top_y=185, coat_bot_y=502,
        arm_sh_x=44, arm_sh_y=112, arm_el_x=63, arm_el_y=184, arm_wr_x=84, arm_wr_y=248, arm_tip_y=296,
        leg_hip_x=22, leg_knee_x=22, leg_ank_x=22,
        head_steps=28, head_smooth=True, wraith=True, mirror=False,
        braid=False, cape=False, cowl=False, pauldrons=False, collar=False,
        skirt_mode="wraith",
    ),
    "H06": dict(
        floor_y=524, top_y=13, neck_y=74, shoulder_y=98, chest_y=132, waist_y=172, hip_y=215,
        knee_y=372, ankle_y=490, coat_top_y=168, coat_bot_y=396,
        arm_sh_x=41, arm_sh_y=112, arm_el_x=57, arm_el_y=182, arm_wr_x=76, arm_wr_y=246, arm_tip_y=298,
        leg_hip_x=21, leg_knee_x=25, leg_ank_x=29,
        head_steps=12, head_smooth=False, wraith=False, mirror=True,
        braid=False, cape=False, cowl=False, pauldrons=False, collar=True,
        skirt_mode="mirror_left",
    ),
}


def extract_cell_rgba(cell_rgb, shadow_y=510):
    """Key out the studio background & floor shadow cleanly without punching holes in bright armor."""
    h, w, _ = cell_rgb.shape
    rgb = cell_rgb.astype(np.float32)
    border = np.vstack([rgb[:10, :, :].reshape(-1, 3), rgb[:, :8, :].reshape(-1, 3), rgb[:, -8:, :].reshape(-1, 3)])
    bg = np.median(border, axis=0)
    diff = np.linalg.norm(rgb - bg, axis=2)

    gx = np.abs(np.diff(rgb, axis=1, prepend=rgb[:, :1])).max(axis=2)
    gy = np.abs(np.diff(rgb, axis=0, prepend=rgb[:1, :])).max(axis=2)
    grad = np.maximum(gx, gy)

    proj = np.clip((rgb * bg).sum(axis=2) / (np.dot(bg, bg) + 1e-6), 0.30, 1.08)
    chroma_dist = np.linalg.norm(rgb - proj[:, :, None] * bg, axis=2)

    is_shadow = np.zeros((h, w), dtype=bool)
    is_shadow[shadow_y:, :] = (chroma_dist[shadow_y:, :] < 15.0) & (diff[shadow_y:, :] < 85.0)

    # Pure flat studio background (can also appear enclosed between legs/arms)
    pure_bg = ((diff < 12.0) & (grad < 8.0)) | is_shadow

    visited = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        for y in (0, h - 1):
            if pure_bg[y, x] and not visited[y, x]:
                visited[y, x] = True
                q.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if pure_bg[y, x] and not visited[y, x]:
                visited[y, x] = True
                q.append((y, x))

    # Also seed enclosed flat background pockets between legs or arms
    inner_pocket = (diff < 8.5) & (grad < 4.5)
    # Only below armpit level to avoid bright pale faces/chests
    inner_pocket[:145, :] = False
    ys_p, xs_p = np.where(inner_pocket & ~visited)
    # Check 5x5 neighborhood uniformity so smooth armor highlights aren't seeded
    for py, px in zip(ys_p[::4], xs_p[::4]):
        y0, y1 = max(0, py - 3), min(h, py + 4)
        x0, x1 = max(0, px - 3), min(w, px + 4)
        if diff[y0:y1, x0:x1].max() < 9.5 and grad[y0:y1, x0:x1].max() < 5.0:
            if not visited[py, px]:
                visited[py, px] = True
                q.append((py, px))

    while q:
        cy, cx = q.popleft()
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            ny, nx = cy + dy, cx + dx
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and pure_bg[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    fg = ~visited
    # Clean boundary alpha: interior pixels get 255, 1px silhouette edge gets <= 240 so solid sampler skips rim fringe
    fg_img = Image.fromarray((fg * 255).astype(np.uint8), mode="L")
    eroded = np.array(fg_img.filter(ImageFilter.MinFilter(3))) > 128
    dilated = np.array(fg_img.filter(ImageFilter.MaxFilter(3))) > 128
    edge_band = fg & ~eroded

    alpha = np.where(fg, 1.0, 0.0).astype(np.float32)
    edge_alpha = np.clip((diff - 10.0) / 22.0, 0.25, 0.90)
    alpha[edge_band] = np.minimum(0.90, edge_alpha[edge_band])
    alpha[is_shadow] = 0.0

    # Mildly pull boundary color inward from eroded neighbor instead of brightening against bg
    clean_rgb = rgb.copy()
    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
        shifted_eroded = np.roll(np.roll(eroded, dy, axis=0), dx, axis=1)
        shifted_rgb = np.roll(np.roll(rgb, dy, axis=0), dx, axis=1)
        take = edge_band & shifted_eroded
        clean_rgb[take] = 0.75 * shifted_rgb[take] + 0.25 * rgb[take]

    # Also bleed foreground colors 2px outward into zero-alpha fringe so bilinear filtering never pulls bg
    out_rgb = clean_rgb.copy()
    fringe = dilated & ~fg
    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
        shifted_fg = np.roll(np.roll(fg, dy, axis=0), dx, axis=1)
        shifted_rgb = np.roll(np.roll(clean_rgb, dy, axis=0), dx, axis=1)
        take = fringe & shifted_fg
        out_rgb[take] = shifted_rgb[take]

    rgba = np.dstack([np.clip(out_rgb, 0, 255), np.clip(alpha * 255, 0, 255)]).astype(np.uint8)
    return rgba, fg, bg


def calibrate_views(sheet_path, cfg):
    """Load the 8 views from a turnaround sheet and compute exact per-view centerline and scale."""
    im = np.array(Image.open(sheet_path).convert("RGB"))
    views = []
    shadow_y = 496 if cfg["wraith"] else 512
    for idx in range(8):
        r = idx // 4
        c = idx % 4
        y0, y1 = r * 543, (r + 1) * 543
        x0, x1 = c * 362, (c + 1) * 362
        cell = im[y0:y1, x0:x1]
        rgba, fg, bg = extract_cell_rgba(cell, shadow_y=shadow_y)

        # Find vertical bounds of character
        row_sums = fg.sum(axis=1)
        valid_rows = np.where(row_sums > 5)[0]
        v_top = int(valid_rows[0]) if len(valid_rows) else cfg["top_y"]
        v_bot = int(valid_rows[-1]) if len(valid_rows) else cfg["floor_y"]

        # Find true vertical spine/stance centerline cx AND separate head centerline head_cx
        def span_mid(y_start, y_end):
            mids = []
            for yy in range(y_start, y_end):
                xs = np.where(fg[yy, :])[0]
                if len(xs) >= 4:
                    mids.append(0.5 * (xs[0] + xs[-1]))
            return float(np.median(mids)) if mids else 181.0

        hx = span_mid(24, 68)
        if cfg["wraith"]:
            cx = hx
        elif idx in (2, 6):
            # Side profile: shin/calf midline aligns with ankle & spine
            cx = span_mid(380, 485)
        else:
            # Front/Back/3-4: midpoint between left & right ankle/shin outer bounds
            ax = span_mid(430, 505)
            wx = span_mid(165, 205)
            cx = 0.65 * ax + 0.35 * wx

        theta = idx * (math.pi / 4.0)
        # Camera viewDir (from char to camera) and screen right (+u)
        view_dir = np.array([-math.sin(theta), 0.0, math.cos(theta)], dtype=np.float32)
        right_dir = np.array([-math.cos(theta), 0.0, -math.sin(theta)], dtype=np.float32)
        views.append(dict(
            idx=idx, theta=theta, rgba=rgba, fg=fg, cx=cx, head_cx=hx, top_y=v_top, bot_y=v_bot,
            view_dir=view_dir, right_dir=right_dir,
        ))
    return views


def px_to_y(y_px, floor_y):
    return (floor_y - y_px) * SCALE


def y_to_px(y_m, floor_y):
    return floor_y - y_m / SCALE


def measure_view_half_widths(fg, cx, y_px, max_span=120):
    """Return (left_extent, right_extent) in pixels from cx at y_px for the outermost foreground."""
    yi = int(np.clip(round(y_px), 0, fg.shape[0] - 1))
    x_min = max(0, int(round(cx - max_span)))
    x_max = min(fg.shape[1] - 1, int(round(cx + max_span)))
    xs = np.where(fg[yi, x_min:x_max + 1])[0] + x_min
    if len(xs) == 0:
        return 0.0, 0.0
    return float(cx - xs[0]), float(xs[-1] - cx)


def sample_hull_profile(views, floor_y, y_px, steps, smooth_passes=2, y_top_limit=0, y_bot_limit=542,
                        max_r=65, min_r=0.0, use_head_cx=False, max_half_x=None):
    """Compute a 2D closed radial profile [(x, y, z), ...] at height y_px from all 8 view silhouettes."""
    y_m = px_to_y(y_px, floor_y)
    phis = np.linspace(0, 2 * math.pi, steps, endpoint=False)
    radii = np.full(steps, float(max_r), dtype=np.float32)

    view_bounds = []
    for v in views:
        vy = int(np.clip(round(y_px), y_top_limit, y_bot_limit))
        vcx = v["head_cx"] if use_head_cx else v["cx"]
        if max_half_x is not None:
            l_w, r_w = measure_torso_span(v, vy, max_half_x)
            if l_w == 0 and r_w == 0:
                view_bounds.append(None)
            else:
                view_bounds.append((-min(max_half_x, l_w), min(max_half_x, r_w), v["right_dir"]))
        else:
            xs = np.where(v["fg"][vy, :])[0]
            if len(xs) == 0:
                view_bounds.append(None)
            else:
                # For Head, center slice cleanly on its own silhouette bounds so side lean never pinches skull
                local_cx = 0.5 * (xs[0] + xs[-1]) if use_head_cx else vcx
                u_min = xs[0] - local_cx
                u_max = xs[-1] - local_cx
                view_bounds.append((u_min, u_max, v["right_dir"]))

    for i, phi in enumerate(phis):
        dir_xz = np.array([math.sin(phi), 0.0, math.cos(phi)], dtype=np.float32)
        r_bound = float(max_r)
        for b in view_bounds:
            if b is None:
                r_bound = min(r_bound, float(min_r))
                continue
            u_min, u_max, right_dir = b
            proj = float(np.dot(dir_xz, right_dir))
            if proj > 0.05:
                r_bound = min(r_bound, max(float(min_r), u_max / proj))
            elif proj < -0.05:
                r_bound = min(r_bound, max(float(min_r), u_min / proj))
        radii[i] = max(float(min_r), r_bound)

    for _ in range(smooth_passes):
        radii = 0.25 * np.roll(radii, -1) + 0.5 * radii + 0.25 * np.roll(radii, 1)

    pts = []
    for i, phi in enumerate(phis):
        r = float(radii[i]) * SCALE
        pts.append((r * math.sin(phi), y_m, r * math.cos(phi)))
    return pts


def measure_torso_span(v, y_px, prev_half_w=55.0):
    """Extract torso left/right boundary (excluding hanging arms below armpit)."""
    yi = int(np.clip(round(y_px), 0, 542))
    cx = int(round(v["cx"]))
    fg = v["fg"][yi]
    # Walk outward from cx while staying inside the central torso island (allow tiny 1-2px noise)
    left = cx
    gap = 0
    for x in range(cx, max(0, cx - int(prev_half_w + 18)), -1):
        if fg[x]:
            left = x
            gap = 0
        else:
            gap += 1
            if gap >= 3:
                break
    right = cx
    gap = 0
    for x in range(cx, min(361, cx + int(prev_half_w + 18))):
        if fg[x]:
            right = x
            gap = 0
        else:
            gap += 1
            if gap >= 3:
                break
    return cx - left, right - cx


def build_lofted_part(name, rings, pivot_m, closed_top=True, closed_bot=True,
                      part_tag="body", rest_transform=None, rest_z_deg=0.0, alpha_clip=False, metallic=0.0):
    """
    Create a clean closed manifold mesh from a list of rings [(x,y,z), ...].
    All rings must have equal point count N.
    Vertices are stored in bone-local coordinates (relative to pivot_m),
    while `rest_pts` stores character-space rest coordinates for multi-view UV baking!
    """
    n_rings = len(rings)
    n_seg = len(rings[0])
    verts = []
    rest_pts = []
    tris = []

    for r in rings:
        for (x, y, z) in r:
            rx, ry, rz = (x, y, z)
            verts.append((rx - pivot_m[0], ry - pivot_m[1], rz - pivot_m[2]))
            if rest_transform is not None:
                rest_pts.append(rest_transform((rx - pivot_m[0], ry - pivot_m[1], rz - pivot_m[2])))
            else:
                rest_pts.append((rx, ry, rz))

    # Wrap around ring (n_seg points -> n_seg quads)
    for r_idx in range(n_rings - 1):
        base0 = r_idx * n_seg
        base1 = (r_idx + 1) * n_seg
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            a = base0 + i
            b = base0 + ni
            c = base1 + i
            d = base1 + ni
            # Outward winding (top-to-bottom rings, CCW around +Y from outside)
            tris.append((a, c, b))
            tris.append((b, c, d))

    # Optional caps
    if closed_top:
        top_center = np.mean(np.array(rings[0]), axis=0)
        tc_idx = len(verts)
        vx, vy, vz = float(top_center[0]), float(top_center[1]), float(top_center[2])
        verts.append((vx - pivot_m[0], vy - pivot_m[1], vz - pivot_m[2]))
        rest_pts.append(rest_transform((vx - pivot_m[0], vy - pivot_m[1], vz - pivot_m[2])) if rest_transform else (vx, vy, vz))
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            tris.append((tc_idx, i, ni))

    if closed_bot:
        bot_center = np.mean(np.array(rings[-1]), axis=0)
        bc_idx = len(verts)
        vx, vy, vz = float(bot_center[0]), float(bot_center[1]), float(bot_center[2])
        verts.append((vx - pivot_m[0], vy - pivot_m[1], vz - pivot_m[2]))
        rest_pts.append(rest_transform((vx - pivot_m[0], vy - pivot_m[1], vz - pivot_m[2])) if rest_transform else (vx, vy, vz))
        base = (n_rings - 1) * n_seg
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            tris.append((bc_idx, base + ni, base + i))

    verts_arr = np.array(verts, dtype=np.float32)
    rest_arr = np.array(rest_pts, dtype=np.float32)
    tris_arr = np.array(tris, dtype=np.int32)

    # Compute smooth vertex normals in both local & rest space
    normals = compute_vertex_normals(verts_arr, tris_arr)
    rest_normals = compute_vertex_normals(rest_arr, tris_arr)

    return dict(
        name=name,
        part_tag=part_tag,
        pivot=pivot_m,
        rest_z_deg=float(rest_z_deg),
        verts=verts_arr,
        rest_pts=rest_arr,
        normals=normals,
        rest_normals=rest_normals,
        tris=tris_arr,
        rings_shape=(n_rings, n_seg),
        alpha_clip=alpha_clip,
        metallic=metallic,
    )


def compute_vertex_normals(verts, tris):
    normals = np.zeros_like(verts)
    v0 = verts[tris[:, 0]]
    v1 = verts[tris[:, 1]]
    v2 = verts[tris[:, 2]]
    fn = np.cross(v1 - v0, v2 - v0)
    np.add.at(normals, tris[:, 0], fn)
    np.add.at(normals, tris[:, 1], fn)
    np.add.at(normals, tris[:, 2], fn)
    lens = np.linalg.norm(normals, axis=1, keepdims=True)
    normals = np.where(lens > 1e-6, normals / np.maximum(lens, 1e-6), np.array([[0, 1, 0]], dtype=np.float32))
    return normals


def make_ellipse_ring(cx, y_m, cz, rx, rz, steps):
    phis = np.linspace(0, 2 * math.pi, steps, endpoint=False)
    return [(cx + rx * math.sin(p), y_m, cz + rz * math.cos(p)) for p in phis]


def make_rot_z_xform(pivot_m, angle_rad):
    """Returns a function transforming local bone vertex -> character-space rest position (rotated around Z)."""
    c = math.cos(angle_rad)
    s = math.sin(angle_rad)
    px, py, pz = pivot_m

    def xf(v):
        x, y, z = v
        return (px + x * c - y * s, py + x * s + y * c, pz + z)

    return xf


# =====================================================================================================
# Face study + sculpted head
# =====================================================================================================

def smoothstep(e0, e1, x):
    t = np.clip((np.asarray(x, dtype=np.float64) - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def gauss(x, mu, sigma):
    return np.exp(-0.5 * ((x - mu) / sigma) ** 2)


def sample_bilinear(img, u, v):
    """Bilinear sample of an HxWxC float image at float pixel coordinates (arrays of any shape)."""
    h, w = img.shape[:2]
    u = np.clip(u, 0.0, w - 1.001)
    v = np.clip(v, 0.0, h - 1.001)
    x0 = np.floor(u).astype(np.int32)
    y0 = np.floor(v).astype(np.int32)
    fx = (u - x0)[..., None]
    fy = (v - y0)[..., None]
    return (img[y0, x0] * (1 - fx) * (1 - fy) + img[y0, x0 + 1] * fx * (1 - fy)
            + img[y0 + 1, x0] * (1 - fx) * fy + img[y0 + 1, x0 + 1] * fx * fy)


def load_face_study(hero_id, face_zip_path, cfg):
    """Loads the front bust study and its landmarks, mapped into the hero's mesh space (metres)."""
    lm = FACE_STUDY.get(hero_id)
    if lm is None or not face_zip_path or not os.path.exists(SOURCE_ZIP):
        return None
    with zipfile.ZipFile(SOURCE_ZIP) as z:
        raw = z.read(face_zip_path)
    im = np.array(Image.open(io.BytesIO(raw)).convert("RGB"))
    h, w, _ = im.shape
    panel = np.ascontiguousarray(im[:, : w // 3])
    rgba, fg, _ = extract_cell_rgba(panel, shadow_y=h)
    floor_y = cfg["floor_y"]
    s = (lm["chin"] - lm["crown"]) / ((lm["t_chin"] - lm["t_crown"]) * SCALE)   # photo px per metre
    y_eye = px_to_y(lm["t_eye"], floor_y)

    def Y(v):
        return y_eye - (v - lm["eye"]) / s

    def X(u):
        return (lm["cx"] - u) / s

    rows = fg.shape[0]
    wr = np.zeros(rows)
    wl = np.zeros(rows)
    for r in range(rows):
        xs = np.where(fg[r])[0]
        if len(xs) >= 4:
            wr[r] = (lm["cx"] - xs[0]) / s
            wl[r] = (xs[-1] - lm["cx"]) / s
    k = np.ones(9) / 9.0
    wr = np.convolve(wr, k, mode="same")
    wl = np.convolve(wl, k, mode="same")
    xr, xl = X(lm["pupils"][0]), X(lm["pupils"][1])
    # The 3/4 and near-profile studies (fitted to the sculpted head later in fit_side_panels).
    panels = {}
    for key, k in (("p2", 1), ("p3", 2)):
        if key not in lm:
            continue
        x_off = k * w // 3
        sub = np.ascontiguousarray(im[:, x_off:(k + 1) * w // 3])
        sub_rgba, _, _ = extract_cell_rgba(sub, shadow_y=h)
        panels[key] = dict(rgb=sub.astype(np.float32), alpha=sub_rgba[:, :, 3:4].astype(np.float32) / 255.0,
                           x_off=x_off, lm=lm[key])
    return dict(panels=panels, 
        lm=lm, s=s, y_eye=y_eye, rgb=panel.astype(np.float32), full=im, full_rgba=None,
        alpha=(rgba[:, :, 3:4].astype(np.float32) / 255.0), wr=wr, wl=wl,
        ye=y_eye, yb=Y(lm["brow"]), yn=Y(lm["nose"]), ym=Y(lm["mouth"]), yc=Y(lm["chin"]), ycr=Y(lm["crown"]),
        xr=xr, xl=xl, d=abs(xr - xl), lids=lm["lids"], elf=lm["elf"],
    )


def face_px(face, x, y):
    """Mesh (x, y) -> photo pixel (u, v) for the orthographic front study."""
    lm = face["lm"]
    return lm["cx"] - np.asarray(x) * face["s"], lm["eye"] - (np.asarray(y) - face["y_eye"]) * face["s"]


def sample_face(face, x, y):
    u, v = face_px(face, x, y)
    rgb = sample_bilinear(face["rgb"], u, v)
    a = sample_bilinear(face["alpha"], u, v)[..., 0]
    h, w = face["rgb"].shape[:2]
    inside = (u >= 1) & (u < w - 2) & (v >= 1) & (v < h - 2)
    return rgb, a * inside


def fit_side_panels(face, head):
    """Solve each side study's yaw, column and depth scale from its nose tip, near pupil and ear."""
    from scipy.optimize import least_squares
    s = face["s"]
    ye, yn = face["ye"], face["yn"]
    tip_y = yn + 0.14 * (ye - yn)
    zn = float(head.front_z(np.array([0.0]), tip_y)[0])
    y_ear = 0.5 * (ye + yn)
    phis = np.linspace(-math.pi, math.pi, 721)
    ring_x, ring_z = head.ring(y_ear, phis)
    for key, side in (("p2", -1.0), ("p3", 1.0)):
        pnl = face["panels"].get(key)
        if pnl is None:
            continue
        pl = pnl["lm"]
        xe = face["xl"] if side < 0 else face["xr"]
        ze = float(head.front_z(np.array([xe]), ye)[0])
        # The studies are perspective renders, so only the nose tip and the ear (the extremes the side texture
        # must hit) are fitted; the face centre always comes from the front study.
        obs = [(0.0, zn, pl["nose"])]
        if pl.get("ear"):
            i = int(np.argmax(side * ring_x))
            obs.append((float(ring_x[i]), float(ring_z[i]), pl["ear"]))
        else:
            obs.append((xe, ze, pl["pupil"]))
        free_k = False

        def resid(q):
            psi, cu = q[0], q[1]
            kap = q[2] if free_k else 1.0
            return [cu - s * (x * math.cos(psi) + kap * z * math.sin(psi)) - u for x, z, u in obs]

        psi0 = -side * 0.8
        q0 = [psi0, pl["nose"] + s * zn * math.sin(psi0)] + ([1.0] if free_k else [])
        lo = [-1.5, -1e5] + ([0.7] if free_k else [])
        hi = [1.5, 1e5] + ([1.5] if free_k else [])
        sol = least_squares(resid, q0, bounds=(lo, hi))
        pnl["psi"] = float(sol.x[0])
        pnl["cu"] = float(sol.x[1])
        pnl["kap"] = float(sol.x[2]) if free_k else 1.0
        print(f"    {key}: yaw {math.degrees(pnl['psi']):.1f} deg, depth x{pnl['kap']:.2f}, "
              f"residual {np.abs(sol.fun).max():.1f} px")


def sample_side_panel(face, pnl, pts, nrm):
    psi, cu, kap = pnl["psi"], pnl["cu"], pnl["kap"]
    x, y, z = pts[..., 0], pts[..., 1], pts[..., 2]
    u = cu - face["s"] * (x * math.cos(psi) + kap * z * math.sin(psi)) - pnl["x_off"]
    v = pnl["lm"]["eye"] - (y - face["y_eye"]) * face["s"]
    rgb = sample_bilinear(pnl["rgb"], u, v)
    a = sample_bilinear(pnl["alpha"], u, v)[..., 0]
    h, w = pnl["rgb"].shape[:2]
    a = a * ((u >= 1) & (u < w - 2) & (v >= 1) & (v < h - 2))
    facing = nrm[..., 0] * (-math.sin(psi)) + nrm[..., 2] * math.cos(psi)
    return rgb, a, facing


class SculptedHead:
    """
    Analytic anatomical head fitted to the bust study: a superellipse skull (flat face, round back) whose width
    follows the photo silhouette and whose depth follows the turnaround profile, plus brow ridge, eye sockets,
    eyeballs, nose bridge/tip/alae, cheekbones, lips, chin, a tapering jawline, ears and a neck.
    Everything is measured in interocular distances (d) so every hero gets plausible proportions.
    """

    def __init__(self, cfg, views, face):
        self.cfg = cfg
        self.f = face
        floor_y = cfg["floor_y"]
        self.floor_y = floor_y
        self.y_top = px_to_y(cfg["top_y"] + 1, floor_y)
        self.y_bot = px_to_y(cfg["neck_y"] + 10, floor_y)
        d = face["d"]
        self.d = d
        self.y_dome = face["ye"] + 0.45 * (self.y_top - face["ye"])
        # Back-of-head depth from the side turnaround views (V2 faces screen-left, V6 screen-right).
        back = np.zeros(543)
        for r in range(543):
            vals = []
            for vi, sign in ((2, 1), (6, -1)):
                v = views[vi]
                xs = np.where(v["fg"][r])[0]
                if len(xs) >= 4:
                    vals.append((xs[-1] - v["head_cx"]) if sign > 0 else (v["head_cx"] - xs[0]))
            back[r] = np.mean(vals) * SCALE if vals else 0.0
        self.back = np.convolve(back, np.ones(5) / 5.0, mode="same")
        self.back_max = (1.62 if cfg["braid"] else 1.9) * d

    # ---- profiles -------------------------------------------------------------------------------
    def _base(self, y):
        f, d = self.f, self.d
        ye, yb, yn, ym, yc = f["ye"], f["yb"], f["yn"], f["ym"], f["yc"]
        anat = np.interp(y, [yc - 0.05, yc - 0.01, yc, ym, yn, ye, yb],
                         [0.84 * d, 0.86 * d, 0.88 * d, 0.98 * d, 1.08 * d, 1.15 * d, 1.17 * d])
        wr = wl = anat
        if y > yb:
            v = int(np.clip(round(face_px(f, 0.0, y)[1]), 0, len(f["wr"]) - 1))
            m = float(smoothstep(yb, yb + 0.6 * (self.y_dome - yb), y))
            top = 1.85 * d
            wr = anat + m * max(0.0, min(top, f["wr"][v]) - anat)
            wl = anat + m * max(0.0, min(top, f["wl"][v]) - anat)
        F = np.interp(y, [yc - 0.03, yc - 0.012, yc, ym, yn, ye, yb, yb + 0.5 * (self.y_dome - yb), self.y_dome],
                      [0.74 * d, 0.90 * d, 1.26 * d, 1.43 * d, 1.46 * d, 1.40 * d, 1.52 * d, 1.48 * d, 1.40 * d])
        r = int(np.clip(round(y_to_px(y, self.floor_y)), 0, 542))
        B = float(np.clip(self.back[r], 1.15 * d, self.back_max))
        B = B + (0.92 * d - B) * float(smoothstep(ym, yc - 0.012, y))
        k = np.interp(y, [yc - 0.02, yc, ym, yn, ye], [0.15, 0.5, 0.3, 0.08, 0.0])
        return float(wr), float(wl), float(F), float(B), float(k)

    def params(self, y):
        if y <= self.y_dome:
            return self._base(y)
        wr, wl, F, B, _ = self._base(self.y_dome)
        t = (y - self.y_dome) / max(1e-4, self.y_top - self.y_dome)
        cap = math.sqrt(max(0.0025, 1.0 - t * t))
        return wr * cap, wl * cap, F * cap, B * cap, 0.0

    # ---- surface details ------------------------------------------------------------------------
    def features(self, x, y):
        f, d = self.f, self.d
        ye, yb, yn, ym, yc = f["ye"], f["yb"], f["yn"], f["ym"], f["yc"]
        dz = 0.10 * d * np.exp(-(x / (1.25 * d)) ** 4) * gauss(y, yb + 0.03 * d, 0.12 * d)     # brow ridge
        for xe in (f["xr"], f["xl"]):
            dz = dz - 0.12 * d * gauss(x, xe, 0.30 * d) * gauss(y, ye + 0.05 * d, 0.15 * d)      # orbit
            dz = dz + 0.06 * d * gauss(x, xe, 0.18 * d) * gauss(y, ye - 0.01 * d, 0.085 * d)     # eyeball
            dz = dz + 0.06 * d * gauss(x, xe * 1.65, 0.28 * d) * gauss(y, ye - 0.28 * d, 0.18 * d)  # cheekbone
        ytip = yn + 0.14 * (ye - yn)
        prof = np.interp(y, [yn - 0.06 * d, yn, ytip, yn + 0.55 * (ye - yn), ye, 0.5 * (ye + yb), yb, yb + 0.12 * d],
                         [0.0, 0.17 * d, 0.36 * d, 0.22 * d, 0.11 * d, 0.06 * d, 0.04 * d, 0.0])
        width = np.interp(y, [yn, ytip, ye], [0.22 * d, 0.16 * d, 0.12 * d])
        dz = dz + prof * gauss(x, 0.0, width)                                                  # nose
        dz = dz + 0.09 * d * (gauss(x, 0.26 * d, 0.09 * d) + gauss(x, -0.26 * d, 0.09 * d)) * gauss(y, yn + 0.05 * d, 0.075 * d)
        dz = dz + 0.075 * d * np.exp(-(x / (0.52 * d)) ** 4) * gauss(y, ym + 0.07 * d, 0.065 * d)   # upper lip
        dz = dz + 0.07 * d * np.exp(-(x / (0.45 * d)) ** 4) * gauss(y, ym - 0.08 * d, 0.065 * d)    # lower lip
        dz = dz - 0.025 * d * np.exp(-(x / (0.5 * d)) ** 4) * gauss(y, ym, 0.022 * d)              # lip line
        dz = dz - 0.03 * d * gauss(x, 0.0, 0.4 * d) * gauss(y, ym - 0.21 * d, 0.05 * d)            # mentolabial groove
        dz = dz + 0.09 * d * gauss(x, 0.0, 0.33 * d) * gauss(y, yc + 0.13 * d, 0.12 * d)           # chin
        return dz

    def ear(self, y, z):
        f, d = self.f, self.d
        if f["elf"]:
            a = (f["yn"] - 0.02 * d, -0.12 * d, 0.14 * d)
            b = (f["ye"] + 0.75 * d, -0.50 * d, 0.24 * d)
        else:
            a = (f["yn"] - 0.04 * d, -0.10 * d, 0.13 * d)
            b = (f["ye"] + 0.12 * d, -0.22 * d, 0.16 * d)
        e = np.zeros_like(z)
        for t in np.linspace(0.0, 1.0, 6):
            yy = a[0] + (b[0] - a[0]) * t
            zz = a[1] + (b[1] - a[1]) * t
            amp = a[2] + (b[2] - a[2]) * t
            e = np.maximum(e, amp * gauss(y, yy, 0.16 * d) * gauss(z, zz, 0.2 * d))
        return e

    def ring(self, y, phi):
        wr, wl, F, B, k = self.params(y)
        s = np.sin(phi)
        c = np.cos(phi)
        a = np.where(s >= 0, wr, wl)
        b = np.where(c >= 0, F, B)
        n = np.where(c >= 0, 2.6, 2.2)
        r = 1.0 / ((np.abs(s) / a) ** n + (np.abs(c) / b) ** n) ** (1.0 / n)
        x = r * s
        z = r * c
        x = x * (1.0 - k * np.maximum(c, 0.0) ** 2)
        z = z + self.features(x, y) * smoothstep(0.0, 0.45, c)
        x = x + np.sign(s) * self.ear(y, z) * smoothstep(0.55, 0.92, np.abs(s))
        return x, z

    def front_z(self, x, y):
        """Depth of the face surface at lateral x for a scalar height y."""
        phis = np.linspace(-1.4, 1.4, 281)
        rx, rz = self.ring(y, phis)
        rx = np.maximum.accumulate(rx)
        return np.interp(x, rx, rz)

    def surface_grid(self, xs, ys, offset):
        """Surface points on an (ny, nx) grid offset along the normal; xs, ys are 1-D arrays."""
        eps = 0.0015
        z = np.array([self.front_z(xs, y) for y in ys])
        zx = np.array([(self.front_z(xs + eps, y) - self.front_z(xs - eps, y)) / (2 * eps) for y in ys])
        zy = np.array([(self.front_z(xs, y + eps) - self.front_z(xs, y - eps)) / (2 * eps) for y in ys])
        n = np.dstack([-zx, -zy, np.ones_like(z)])
        n /= np.linalg.norm(n, axis=2, keepdims=True)
        X, Yg = np.meshgrid(xs, ys)
        pts = np.dstack([X, Yg, z]) + n * offset
        return pts

    def mesh_rings(self, n_rings=56, n_seg=72, warp=0.6):
        theta = -math.pi + 2.0 * math.pi * np.arange(n_seg) / n_seg
        phis = theta - warp * np.sin(theta)       # denser segments across the face
        rings = []
        for y in np.linspace(self.y_top, self.y_bot, n_rings):
            x, z = self.ring(float(y), phis)
            rings.append([(float(px), float(y), float(pz)) for px, pz in zip(x, z)])
        return rings


def build_grid_part(name, pts, pivot, rect, tag, alpha_clip=False, metallic=0.0):
    """An open (ny, nx) surface patch with its own atlas tile `rect` (x0, y0, x1, y1 pixels)."""
    ny, nx, _ = pts.shape
    verts = (pts.reshape(-1, 3) - np.array(pivot)[None, :]).astype(np.float32)
    rest = pts.reshape(-1, 3).astype(np.float32)
    tris = []
    for j in range(ny - 1):
        for i in range(nx - 1):
            a = j * nx + i
            b = a + 1
            c = a + nx
            d = c + 1
            tris.append((a, c, b))
            tris.append((b, c, d))
    tris = np.array(tris, dtype=np.int32)
    x0, y0, x1, y1 = rect
    pad = 2
    uvs = []
    for j in range(ny):
        for i in range(nx):
            u = (x0 + pad + (i / (nx - 1)) * (x1 - x0 - 2 * pad)) / ATLAS_SIZE
            v = (y0 + pad + (j / (ny - 1)) * (y1 - y0 - 2 * pad)) / ATLAS_SIZE
            uvs.append((u, 1.0 - v))
    normals = compute_vertex_normals(verts, tris)
    return dict(
        name=name, part_tag=tag, pivot=tuple(float(p) for p in pivot), rest_z_deg=0.0,
        verts=verts, rest_pts=rest, normals=normals, rest_normals=normals.copy(), tris=tris,
        rings_shape=None, alpha_clip=alpha_clip, metallic=metallic, uvs=np.array(uvs, dtype=np.float32),
        prebaked=True, tile=rect,
    )


def build_face_patches(head, face, head_pivot):
    """
    Animated facial detail: upper eyelids (blink/squint), brows (frown/raise), irises (gaze) and a lower-jaw
    plate (mouth open). Each patch floats a few millimetres above the head and carries its own texture tile, so
    the head underneath can hold the closed-mouth interior.
    """
    d = face["d"]
    ye, yb, ym, yc = face["ye"], face["yb"], face["ym"], face["yc"]
    sx0, sy0, _, _ = PATCH_STRIP
    patches = []
    for side_idx, (xe, open_eye, suffix) in enumerate(((face["xr"], face["lids"][0], "R"), (face["xl"], face["lids"][1], "L"))):
        if not open_eye:
            continue
        sg = 1.0 if xe > 0 else -1.0
        row = sy0 + 64 * side_idx
        # Brow: inner end toward the nose, outer end toward the temple.
        bx = np.sort(np.array([xe - sg * 0.34 * d, xe + sg * 0.40 * d]))
        xs = np.linspace(bx[0], bx[1], 9)
        ys = np.linspace(yb + 0.14 * d, yb - 0.12 * d, 4)
        pts = head.surface_grid(xs, ys, 0.0016)
        pv = (xe, yb, float(head.front_z(np.array([xe]), yb)[0]) + 0.0016)
        p = build_grid_part(f"Brow{suffix}", pts, pv, (sx0, row, sx0 + 160, row + 64), "face_brow")
        p["src"] = (xs, ys, None)
        patches.append(p)
        # Upper lid: hidden at rest (collapsed to the crease); scaled down over the eye to blink.
        xs = np.linspace(xe - 0.38 * d, xe + 0.38 * d, 9)
        ys = np.linspace(ye + 0.17 * d, ye - 0.12 * d, 6)
        pts = head.surface_grid(xs, ys, 0.0028)
        top = pts[0, 4]
        p = build_grid_part(f"Lid{suffix}", pts, (float(top[0]), float(top[1]), float(top[2])),
                            (sx0 + 160, row, sx0 + 288, row + 64), "face_lid")
        p["src"] = (xs, np.linspace(ye + 0.17 * d, ye + 0.07 * d, 6), "lid")
        patches.append(p)
        # Iris disc (cutout) for darting gaze.
        xs = np.linspace(xe - 0.11 * d, xe + 0.11 * d, 5)
        ys = np.linspace(ye + 0.11 * d, ye - 0.11 * d, 5)
        pts = head.surface_grid(xs, ys, 0.0012)
        c = pts[2, 2]
        p = build_grid_part(f"Iris{suffix}", pts, (float(c[0]), float(c[1]), float(c[2])),
                            (sx0 + 288, row, sx0 + 352, row + 64), "face_iris", alpha_clip=True)
        p["src"] = (xs, ys, ("iris", xe, ye, 0.092 * d))
        patches.append(p)
    # Lower jaw plate: lower lip + chin, pivoting at the lip line.
    xs = np.linspace(-0.66 * d, 0.66 * d, 11)
    ys = np.linspace(ym + 0.012 * d, yc + 0.03 * d, 7)
    pts = head.surface_grid(xs, ys, 0.0018)
    pv = (0.0, ym, float(head.front_z(np.array([0.0]), ym)[0]) + 0.0018)
    p = build_grid_part("Jaw", pts, pv, (sx0 + 352, sy0, sx0 + 544, sy0 + 128), "face_jaw")
    p["src"] = (xs, ys, None)
    patches.append(p)
    return patches


def bake_face_patches(parts, atlas_f, face):
    for p in parts:
        if "src" not in p or face is None:
            continue
        xs, ys, mode = p["src"]
        x0, y0, x1, y1 = p["tile"]
        W, H = x1 - x0, y1 - y0
        a = (np.arange(W) + 0.5 - 2) / max(1, W - 4)
        b = (np.arange(H) + 0.5 - 2) / max(1, H - 4)
        a = np.clip(a, 0, 1)
        b = np.clip(b, 0, 1)
        X = xs[0] + (xs[-1] - xs[0]) * a[None, :] + 0 * b[:, None]
        Y = ys[0] + (ys[-1] - ys[0]) * b[:, None] + 0 * a[None, :]
        rgb, _ = sample_face(face, X, Y)
        alpha = np.ones((H, W), dtype=np.float32)
        if mode == "lid":
            # The lid's lash line darkens its lower edge (visible when it closes).
            lash = smoothstep(0.84, 0.98, b)[:, None] * np.ones((1, W))
            rgb = rgb * (1.0 - 0.7 * lash[..., None])
        elif isinstance(mode, tuple) and mode[0] == "iris":
            _, xe, ye, rad = mode
            dist = np.sqrt((X - xe) ** 2 + (Y - ye) ** 2)
            alpha = (dist < rad).astype(np.float32)
        atlas_f[y0:y1, x0:x1, :3] = rgb
        atlas_f[y0:y1, x0:x1, 3] = alpha * 255.0


def paint_mouth_interior(rgb, pts, face):
    """Dark mouth (with an upper-teeth line) under the jaw plate: revealed only when the jaw drops."""
    d, ym = face["d"], face["ym"]
    x = pts[..., 0]
    y = pts[..., 1]
    depth = 0.24 * d
    t = np.clip((ym - y) / depth, -1.0, 2.0)
    half = 0.46 * d * np.sqrt(np.clip(1.0 - t * t, 0.0, 1.0))
    inside = (y <= ym - 0.001) & (t <= 1.0) & (np.abs(x) < half)
    edge = smoothstep(0.0, 0.25 * d, half - np.abs(x)) * inside
    mouth = np.array([38.0, 15.0, 16.0])
    teeth = np.array([196.0, 186.0, 170.0])
    teeth_w = ((ym - y) < 0.05 * d) & (np.abs(x) < 0.30 * d)
    col = np.where(teeth_w[..., None], teeth[None, None, :], mouth[None, None, :])
    return rgb * (1.0 - edge[..., None]) + col * edge[..., None]


def build_hero_parts(hero_id, views, cfg, face=None):
    """Construct all articulated 3D sub-meshes for a hero matching its 8 turnaround views."""
    floor_y = cfg["floor_y"]
    parts = []
    hip_y_m = px_to_y(cfg["hip_y"], floor_y)
    waist_y_m = px_to_y(cfg["waist_y"], floor_y)
    neck_y_m = px_to_y(cfg["neck_y"], floor_y)

    # ---------------------------------------------------------
    # 1. HEAD (smooth anatomical cranium/jaw from V0 width & V2/V6 depth; faceted for H06)
    # ---------------------------------------------------------
    head_ys = np.linspace(cfg["top_y"] + 1, cfg["neck_y"] + 10, 18)
    head_rings = []
    v0_h, v2_h, v6_h = views[0], views[2], views[6]
    for y_px in head_ys:
        if cfg["mirror"]:
            min_head_r = 11.0 if (cfg["top_y"] + 10 <= y_px <= cfg["neck_y"] - 8) else 6.0
            ring = sample_hull_profile(
                views, floor_y, y_px, cfg["head_steps"], smooth_passes=0,
                max_r=30, min_r=min_head_r, use_head_cx=True
            )
        else:
            y_m = px_to_y(y_px, floor_y)
            yi = int(np.clip(round(y_px), 0, 542))
            xs0 = np.where(v0_h["fg"][yi])[0]
            xs2 = np.where(v2_h["fg"][yi])[0]
            xs6 = np.where(v6_h["fg"][yi])[0]
            rx = 0.5 * (xs0[-1] - xs0[0]) if len(xs0) >= 4 else 14.0
            rz2 = 0.5 * (xs2[-1] - xs2[0]) if len(xs2) >= 4 else rx
            rz6 = 0.5 * (xs6[-1] - xs6[0]) if len(xs6) >= 4 else rx
            rz = 0.5 * (rz2 + rz6)
            if cfg["braid"] and y_px > 55:
                rz = min(rz, 21.0)
            rx = max(10.0, min(36.0, rx))
            rz = max(10.0, min(36.0, rz))
            if y_px < cfg["top_y"] + 8:
                t_top = (y_px - cfg["top_y"]) / 8.0
                s_top = max(0.25, math.sin(max(0.15, t_top) * math.pi * 0.5))
                rx *= s_top
                rz *= s_top
            if y_px > cfg["neck_y"] + 2:
                t = (y_px - cfg["neck_y"] - 2) / 8.0
                s = max(0.58, 1.0 - 0.30 * t)
                rx *= s
                rz *= s
            ring = make_ellipse_ring(0.0, y_m, 0.0, rx * SCALE, rz * SCALE, cfg["head_steps"])
        head_rings.append(ring)

    head_pivot = (0.0, neck_y_m, 0.0)
    sculpt = None
    if face is not None:
        # Sculpted anatomical head fitted to the high-resolution bust study.
        sculpt = SculptedHead(cfg, views, face)
        fit_side_panels(face, sculpt)
        head_rings = sculpt.mesh_rings()
    head_part = build_lofted_part(
        "Head", head_rings, head_pivot, closed_top=True, closed_bot=True,
        part_tag="head", metallic=0.55 if cfg["mirror"] else 0.0
    )
    parts.append(head_part)
    if sculpt is not None:
        parts.extend(build_face_patches(sculpt, face, head_pivot))

    glow = GLOW_EYES.get(hero_id)
    if glow:
        # Faceless heroes: emissive eyes on the mask / visor (they blink and flare in the rig).
        ey = px_to_y(glow["row"], floor_y)
        ring = np.array(min(head_rings, key=lambda r: abs(r[0][1] - ey)))
        front = ring[ring[:, 2] > 0]
        order = np.argsort(front[:, 0])
        for suffix, sgn in (("R", 1.0), ("L", -1.0)):
            ex = sgn * glow["dx"] * SCALE
            ez = float(np.interp(ex, front[order, 0], front[order, 2])) + 0.0015
            e_rings = []
            for t in np.linspace(-1.0, 1.0, 7):
                k = math.sqrt(max(0.0, 1.0 - t * t))
                e_rings.append(make_ellipse_ring(ex, ey - t * glow["ry"], ez, max(1e-4, glow["rx"] * k),
                                                 max(1e-4, 0.0035 * k), 12))
            p = build_lofted_part(f"EyeGlow{suffix}", e_rings, (ex, ey, ez), closed_top=True, closed_bot=True,
                                  part_tag="glow")
            p["glow"] = True
            p["prebaked"] = True
            p["uvs"] = np.tile(np.array([[0.999, 0.001]], dtype=np.float32), (len(p["verts"]), 1))
            parts.append(p)

    # ---------------------------------------------------------
    # 2. NOURA'S BRAID (H03)
    # ---------------------------------------------------------
    if cfg["braid"]:
        braid_ys = np.linspace(22, 178, 14)
        braid_rings = []
        v4 = views[4]  # Back view
        v2 = views[2]  # Side L
        for y_px in braid_ys:
            y_m = px_to_y(y_px, floor_y)
            # Braid thickness from back view & z position behind skull/back
            t = (y_px - 22) / (178 - 22)
            r_x = (9.5 * (1.0 - 0.45 * t) if y_px > 42 else 8.0) * SCALE
            r_z = r_x * 0.85
            # Side profile Z offset: starts at back of crown (-28px) and hangs down at ~-24px..-28px
            z_c = (-20 - 11 * math.sin(min(1.0, t * 1.6) * math.pi * 0.7)) * SCALE
            braid_rings.append(make_ellipse_ring(0.0, y_m, z_c, r_x, r_z, 12))
        parts.append(build_lofted_part(
            "HairTail", braid_rings, head_pivot, closed_top=True, closed_bot=True,
            part_tag="braid"
        ))

    # ---------------------------------------------------------
    # 3. TORSO (spine from pelvis/waist up to neck base)
    # ---------------------------------------------------------
    torso_ys = np.linspace(cfg["neck_y"] - 3, cfg["hip_y"] + 10, 18)
    torso_rings = []
    v0, v4, v2, v6 = views[0], views[4], views[2], views[6]
    prev_w = 24.0
    for idx_t, y_px in enumerate(torso_ys):
        y_m = px_to_y(y_px, floor_y)
        # Estimate torso width from front & back excluding outer arm silhouette
        if y_px < cfg["shoulder_y"]:
            # Neck -> collar transition
            t = max(0.0, (y_px - cfg["neck_y"]) / max(1.0, cfg["shoulder_y"] - cfg["neck_y"]))
            cap = 15 + 32 * (t ** 0.7)
        elif y_px < cfg["chest_y"] + 8:
            cap = cfg["arm_sh_x"] - 4
        else:
            # Waist/ribcage area inside armpit gap
            t = (y_px - cfg["chest_y"]) / max(1.0, cfg["hip_y"] - cfg["chest_y"])
            cap = (cfg["arm_sh_x"] - 10) * (1.0 - 0.15 * math.sin(t * math.pi))

        lf0, rf0 = measure_torso_span(v0, y_px, cap)
        lb4, rb4 = measure_torso_span(v4, y_px, cap)
        # Note: in V4 (back), left on screen is -X (character left), right on screen is +X (character right).
        # In V0 (front), left on screen is +X (character right), right on screen is -X (character left).
        half_l = min(cap, 0.5 * (rf0 + lb4))  # -X character left
        half_r = min(cap, 0.5 * (lf0 + rb4))  # +X character right
        if cfg["mirror"]:
            half_l = min(half_l, 33 if y_px < 145 else 21)
            half_r = min(half_r, 33 if y_px < 145 else 21)
        prev_w = max(half_l, half_r)

        # Depth from side views (clamped sensibly to human/construct anatomy since arm covers mid-torso in V2/V6)
        l2, r2 = measure_view_half_widths(v2["fg"], v2["cx"], y_px, max_span=42)
        depth_px = min(30.0 if not cfg["mirror"] else 22.0, max(12.0, 0.45 * (l2 + r2)))
        if y_px < cfg["shoulder_y"]:
            depth_px = min(depth_px, 16.0 + 10.0 * (y_px - cfg["neck_y"]) / max(1.0, cfg["shoulder_y"] - cfg["neck_y"]))

        rx_l = half_l * SCALE
        rx_r = half_r * SCALE
        rz = depth_px * SCALE
        phis = np.linspace(0, 2 * math.pi, 24, endpoint=False)
        ring = []
        for p in phis:
            sx = math.sin(p)
            cz = math.cos(p)
            rx = rx_r if sx >= 0 else rx_l
            ring.append((rx * sx, y_m, rz * cz))
        torso_rings.append(ring)

    torso_pivot = (0.0, waist_y_m, 0.0)
    parts.append(build_lofted_part(
        "Torso", torso_rings, torso_pivot, closed_top=True, closed_bot=True,
        part_tag="torso", metallic=0.45 if cfg["mirror"] else 0.0
    ))

    # ---------------------------------------------------------
    # 4. HERO-SPECIFIC UPPER ATTACHMENTS (Collar, Cape, Cowl, Pauldrons)
    # ---------------------------------------------------------
    if cfg["collar"]:
        # H06 Mirror Mimic sweeping asymmetrical left-shoulder collar!
        # Carve directly from foreground pixels around her left shoulder & neck (y=46..118, x_char < 0)
        collar_ys = np.linspace(48, 114, 14)
        collar_rings = []
        for y_px in collar_ys:
            y_m = px_to_y(y_px, floor_y)
            # In V0 front, collar wing is on viewer's right (u > cx+16) at y=48..95, wrapping across chest at y=95..114
            t = (y_px - 48) / (114 - 48)
            x_center_px = -38 * (1 - t) + (-10) * t
            rx_px = 7 * (1 - t) + 39 * t
            z_center_px = -4 * (1 - t) + 2 * t
            rz_px = 6 * (1 - t) + 24 * t
            collar_rings.append(make_ellipse_ring(x_center_px * SCALE, y_m, z_center_px * SCALE, rx_px * SCALE, rz_px * SCALE, 18))
        parts.append(build_lofted_part(
            "Collar", collar_rings, torso_pivot, closed_top=True, closed_bot=True,
            part_tag="collar", alpha_clip=True, metallic=0.25
        ))

    if cfg["cape"]:
        # H02 Malik left-shoulder asymmetrical cape (covers -X shoulder and drapes down upper back)
        cape_ys = np.linspace(84, 212, 12)
        cape_rings = []
        for y_px in cape_ys:
            y_m = px_to_y(y_px, floor_y)
            t = (y_px - 84) / (212 - 84)
            xc = -28 * (1 - 0.3 * t) * SCALE
            rx = (24 + 14 * math.sin(t * math.pi)) * SCALE
            zc = (-10 - 6 * t) * SCALE
            rz = (22 + 8 * math.sin(t * math.pi)) * SCALE
            cape_rings.append(make_ellipse_ring(xc, y_m, zc, rx, rz, 16))
        parts.append(build_lofted_part(
            "Cape", cape_rings, torso_pivot, closed_top=True, closed_bot=True,
            part_tag="cape", alpha_clip=True
        ))

    if cfg["cowl"]:
        # H04 Layla purple draped shoulder cowl
        cowl_ys = np.linspace(86, 164, 10)
        cowl_rings = []
        for y_px in cowl_ys:
            y_m = px_to_y(y_px, floor_y)
            t = (y_px - 86) / (164 - 86)
            rx = (24 + 34 * math.sin(min(1.0, t * 1.4) * math.pi * 0.5)) * SCALE
            rz = (20 + 16 * math.sin(min(1.0, t * 1.4) * math.pi * 0.5)) * SCALE
            cowl_rings.append(make_ellipse_ring(0.0, y_m, -2 * SCALE, rx, rz, 20))
        parts.append(build_lofted_part(
            "Cowl", cowl_rings, torso_pivot, closed_top=True, closed_bot=True,
            part_tag="cowl", alpha_clip=True
        ))

    if cfg["pauldrons"]:
        # H03 Noura faceted green crystal shoulder pauldrons
        for side_idx, side_name in enumerate(("PauldronL", "PauldronR")):
            s = -1 if side_idx == 0 else 1  # -X is Left, +X is Right
            p_pivot = (s * cfg["arm_sh_x"] * SCALE, px_to_y(cfg["arm_sh_y"], floor_y), 0.0)
            p_ys = np.linspace(92, 134, 6)
            p_rings = []
            for y_px in p_ys:
                y_m = px_to_y(y_px, floor_y)
                t = (y_px - 92) / (134 - 92)
                xc = s * (46 + 14 * t) * SCALE
                rx = (16 * math.sin(max(0.1, t) * math.pi * 0.85)) * SCALE
                rz = (19 * math.sin(max(0.1, t) * math.pi * 0.85)) * SCALE
                p_rings.append(make_ellipse_ring(xc, y_m, 0.0, rx, rz, 8))
            parts.append(build_lofted_part(
                side_name, p_rings, p_pivot, closed_top=True, closed_bot=True,
                part_tag="pauldron", metallic=0.15
            ))

    # ---------------------------------------------------------
    # 5. COAT / SKIRT / WRAITH LOWER BODY
    # ---------------------------------------------------------
    if cfg["skirt_mode"] == "wraith":
        # H05 Echo Wraith: central flowing spectral robe & tapering misty tail (excluding wide side sleeves)
        w_ys = np.linspace(180, 502, 24)
        w_rings = []
        for y_px in w_ys:
            t = (y_px - 180) / (502 - 180)
            # Waist starts around 30px, billows softly to ~56px at y=300, then tapers to misty tail at y=502
            cap_r = 32 + 28 * math.sin(min(1.0, t * 1.35) * math.pi) if t < 0.75 else max(6.0, 52 * (1.0 - t) * 4.0)
            ring = sample_hull_profile(
                views, floor_y, y_px, 28, smooth_passes=2, max_r=cap_r, max_half_x=cap_r
            )
            w_rings.append(ring)
        parts.append(build_lofted_part(
            "LowerBody", w_rings, (0.0, hip_y_m, 0.0), closed_top=True, closed_bot=True,
            part_tag="wraith_body", alpha_clip=True
        ))
    elif cfg["skirt_mode"] == "mirror_left":
        # H06 Mirror Mimic: asymmetrical dark-violet waist sash on her LEFT hip (-X) only
        s_ys = np.linspace(cfg["coat_top_y"], cfg["coat_bot_y"], 16)
        s_rings = []
        for y_px in s_ys:
            y_m = px_to_y(y_px, floor_y)
            t = (y_px - cfg["coat_top_y"]) / max(1.0, cfg["coat_bot_y"] - cfg["coat_top_y"])
            # Upper wrap encircles waist (y=168..225), lower drape hangs on her left leg (-X) down to y=396
            if y_px < 225:
                wt = (y_px - 168) / (225 - 168)
                xc = -6 * wt * SCALE
                rx = (21 + 14 * wt) * SCALE
                rz = (17 + 9 * wt) * SCALE
            else:
                lt = (y_px - 225) / max(1.0, cfg["coat_bot_y"] - 225)
                xc = (-16 - 10 * math.sin(lt * 1.4)) * SCALE
                rx = max(4.0, 26 * (1.0 - 0.68 * lt)) * SCALE
                rz = max(4.0, 25 * (1.0 - 0.55 * lt)) * SCALE
            s_rings.append(make_ellipse_ring(xc, y_m, 0.0, rx, rz, 18))
        parts.append(build_lofted_part(
            "SkirtL", s_rings, (0.0, hip_y_m, 0.0), closed_top=True, closed_bot=True,
            part_tag="skirt_l", alpha_clip=True
        ))
    else:
        # H01, H02, H03, H04: Split Left / Right / Back coat panels so legs never clip through a rigid barrel!
        # Left & Right hip skirt flaps + Back coat tail
        coat_ys = np.linspace(cfg["coat_top_y"], cfg["coat_bot_y"], 14)
        for panel_name, x_sign, tag in (("SkirtL", -1, "skirt_l"), ("SkirtR", 1, "skirt_r"), ("CoatBack", 0, "coat_back")):
            p_rings = []
            for y_px in coat_ys:
                y_m = px_to_y(y_px, floor_y)
                t = (y_px - cfg["coat_top_y"]) / max(1.0, cfg["coat_bot_y"] - cfg["coat_top_y"])
                if x_sign != 0:
                    # Side-front flap covering left or right leg
                    xc = x_sign * (18 + 20 * t) * SCALE
                    zc = (3 - 4 * t) * SCALE
                    rx = (18 + 12 * t) * SCALE
                    rz = (24 + 6 * t) * SCALE
                else:
                    # Back coat tail
                    xc = 0.0
                    zc = (-18 - 10 * t) * SCALE
                    rx = (26 + 22 * t) * SCALE
                    rz = (14 + 4 * t) * SCALE
                p_rings.append(make_ellipse_ring(xc, y_m, zc, rx, rz, 14))
            parts.append(build_lofted_part(
                panel_name, p_rings, (0.0, hip_y_m, 0.0), closed_top=True, closed_bot=True,
                part_tag=tag, alpha_clip=True
            ))

    # ---------------------------------------------------------
    # 6. ARMS & FOREARMS (Straight bone-aligned local space!)
    # ---------------------------------------------------------
    for side_idx, suffix in enumerate(("L", "R")):
        s = -1 if side_idx == 0 else 1  # -X = Left, +X = Right
        # Tuck shoulder pivot slightly inward so upper arm joins torso cleanly without a shoulder step
        tuck = 6 if cfg["mirror"] else 4
        sh_x_in = max(22, cfg["arm_sh_x"] - tuck)
        sh_pos = (s * sh_x_in * SCALE, px_to_y(cfg["arm_sh_y"] - 4, floor_y), 0.0)
        el_pos = (s * cfg["arm_el_x"] * SCALE, px_to_y(cfg["arm_el_y"], floor_y), 0.0)
        wr_pos = (s * cfg["arm_wr_x"] * SCALE, px_to_y(cfg["arm_wr_y"], floor_y), 0.0)
        tip_y = px_to_y(cfg["arm_tip_y"], floor_y)

        upper_dx = el_pos[0] - sh_pos[0]
        upper_dy = el_pos[1] - sh_pos[1]
        upper_len = math.hypot(upper_dx, upper_dy)
        # Rest A-pose Z rotation around shoulder so local -Y points from shoulder toward elbow:
        # Rotating (0, -L, 0) by angle_z gives (L*sin(a), -L*cos(a), 0)
        sh_angle_z = math.atan2(upper_dx, -upper_dy)

        lower_dx = wr_pos[0] - el_pos[0]
        lower_dy = wr_pos[1] - el_pos[1]
        fore_len = math.hypot(lower_dx, lower_dy)
        hand_len = abs(wr_pos[1] - tip_y)
        el_angle_z = math.atan2(lower_dx, -lower_dy)

        # Build UpperArm straight along local -Y from y=0 down to y=-upper_len
        u_rings = []
        n_u = 8
        for i in range(n_u):
            t = i / (n_u - 1)
            local_y = sh_pos[1] - t * upper_len
            if cfg["mirror"]:
                r_x = (10.5 - 2.0 * t if t < 0.7 else 8.5 - 2.0 * (t - 0.7)) * SCALE
                r_z = r_x * 0.95
            elif cfg["wraith"]:
                # Wide hanging sleeve
                r_x = (13.0 + 18.0 * t) * SCALE
                r_z = (13.0 + 14.0 * t) * SCALE
            else:
                r_x = (15.5 - 3.0 * t) * SCALE
                r_z = (14.5 - 2.5 * t) * SCALE
            u_rings.append(make_ellipse_ring(sh_pos[0], local_y, 0.0, r_x, r_z, 14))

        parts.append(build_lofted_part(
            f"UpperArm{suffix}", u_rings, sh_pos, closed_top=True, closed_bot=True,
            part_tag=f"arm_{suffix.lower()}",
            rest_transform=make_rot_z_xform(sh_pos, sh_angle_z),
            rest_z_deg=math.degrees(sh_angle_z),
            alpha_clip=cfg["wraith"],
            metallic=0.35 if cfg["mirror"] else 0.0
        ))

        # Build Forearm + Hand straight along local -Y from y=0 down to y=-(fore_len + hand_len)
        f_rings = []
        # Forearm segment (8 rings, slight top overlap into elbow for seamless sleeve) + Hand/Fist segment (5 rings)
        for i in range(8):
            t = i / 7.0
            overlap = (1.0 - t) * (10 * SCALE if cfg["wraith"] else 4 * SCALE)
            local_y = el_pos[1] + overlap - t * fore_len
            if cfg["mirror"]:
                r_x = (8.0 + 1.5 * math.sin(t * math.pi) - 2.0 * t) * SCALE
                r_z = r_x * 0.95
            elif cfg["wraith"]:
                r_x = (28.0 - 19.0 * (t ** 1.3)) * SCALE
                r_z = (22.0 - 14.0 * (t ** 1.3)) * SCALE
            else:
                r_x = (12.5 + 1.5 * math.sin(t * math.pi) - 3.5 * t) * SCALE
                r_z = r_x * 0.92
            f_rings.append(make_ellipse_ring(el_pos[0], local_y, 0.0, r_x, r_z, 14))

        # Hand (wrist -> palm -> fingers)
        hand_profile = [(8.0, 6.5), (10.5, 8.0), (10.0, 7.5), (8.0, 6.0), (4.5, 4.0)]
        for i, (hx_r, hz_r) in enumerate(hand_profile):
            t = (i + 1) / len(hand_profile)
            local_y = el_pos[1] - fore_len - t * hand_len
            if cfg["mirror"] or cfg["wraith"]:
                hx_r *= 0.8
                hz_r *= 0.8
            f_rings.append(make_ellipse_ring(el_pos[0], local_y, 0.015 * t, hx_r * SCALE, hz_r * SCALE, 14))

        parts.append(build_lofted_part(
            f"Forearm{suffix}", f_rings, el_pos, closed_top=True, closed_bot=True,
            part_tag=f"forearm_{suffix.lower()}",
            rest_transform=make_rot_z_xform(el_pos, el_angle_z),
            rest_z_deg=math.degrees(el_angle_z),
            alpha_clip=cfg["wraith"],
            metallic=0.35 if cfg["mirror"] else 0.0
        ))

    # ---------------------------------------------------------
    # 7. LEGS & 3D BOOTS (All except Echo Wraith)
    # ---------------------------------------------------------
    if not cfg["wraith"]:
        for side_idx, suffix in enumerate(("L", "R")):
            s = -1 if side_idx == 0 else 1
            hip_pos = (s * cfg["leg_hip_x"] * SCALE, px_to_y(cfg["hip_y"], floor_y), 0.0)
            knee_pos = (s * cfg["leg_knee_x"] * SCALE, px_to_y(cfg["knee_y"], floor_y), 0.0)
            ank_pos = (s * cfg["leg_ank_x"] * SCALE, px_to_y(cfg["ankle_y"], floor_y), 0.0)
            sole_y = 0.0

            th_dx = knee_pos[0] - hip_pos[0]
            th_dy = knee_pos[1] - hip_pos[1]
            th_len = math.hypot(th_dx, th_dy)
            th_angle_z = math.atan2(th_dx, -th_dy)

            sh_dx = ank_pos[0] - knee_pos[0]
            sh_dy = ank_pos[1] - knee_pos[1]
            shin_len = math.hypot(sh_dx, sh_dy)
            foot_h = ank_pos[1] - sole_y
            sh_angle_z = math.atan2(sh_dx, -sh_dy)

            # Thigh (hip -> knee)
            th_rings = []
            for i in range(8):
                t = i / 7.0
                local_y = hip_pos[1] - t * th_len
                if cfg["mirror"]:
                    r_x = (12.5 - 3.5 * t) * SCALE
                    r_z = (13.0 - 3.5 * t) * SCALE
                else:
                    r_x = (22.0 + 3.0 * math.sin(t * math.pi) - 5.5 * t) * SCALE
                    r_z = (23.0 + 3.0 * math.sin(t * math.pi) - 5.5 * t) * SCALE
                th_rings.append(make_ellipse_ring(hip_pos[0], local_y, 0.0, r_x, r_z, 16))

            parts.append(build_lofted_part(
                f"Thigh{suffix}", th_rings, hip_pos, closed_top=True, closed_bot=True,
                part_tag=f"thigh_{suffix.lower()}",
                rest_transform=make_rot_z_xform(hip_pos, th_angle_z),
                rest_z_deg=math.degrees(th_angle_z),
                metallic=0.25 if cfg["mirror"] else 0.0
            ))

            # Shin + 3D sculpted Boot/Foot (knee -> ankle -> sole resting at Y=0!)
            sh_rings = []
            for i in range(7):
                t = i / 6.0
                local_y = knee_pos[1] - t * shin_len
                if cfg["mirror"]:
                    r_x = (9.0 - 4.0 * t) * SCALE
                    r_z = (9.5 - 4.0 * t) * SCALE
                else:
                    r_x = (16.5 + 1.5 * math.sin(t * math.pi) - 3.5 * t) * SCALE
                    r_z = (17.5 + 1.5 * math.sin(t * math.pi) - 3.5 * t) * SCALE
                sh_rings.append(make_ellipse_ring(knee_pos[0], local_y, 0.0, r_x, r_z, 16))

            parts.append(build_lofted_part(
                f"Shin{suffix}", sh_rings, knee_pos, closed_top=True, closed_bot=True,
                part_tag=f"shin_{suffix.lower()}",
                rest_transform=make_rot_z_xform(knee_pos, sh_angle_z),
                rest_z_deg=math.degrees(sh_angle_z),
                metallic=0.25 if cfg["mirror"] else 0.0
            ))

            # Separate 3D boot / foot hinged at the ankle (heel strike, toe-off and pointed kicks).
            # Ring list: (fraction of ankle height below the ankle, x radius px, z radius px, forward offset m)
            boot_steps = [
                (-0.16, 12.0, 13.0, 0.0),
                (0.00, 13.0, 15.5, 0.008),
                (0.25, 13.5, 22.0, 0.025),
                (0.55, 15.0, 29.0, 0.045),
                (0.85, 15.5, 32.0, 0.055),
                (1.00, 14.5, 31.0, 0.055),
            ]
            f_rings = []
            for bt, bx_r, bz_r, bz_off in boot_steps:
                local_y = ank_pos[1] - bt * foot_h
                if cfg["mirror"]:
                    bx_r *= 0.55
                    bz_r *= 0.70
                f_rings.append(make_ellipse_ring(ank_pos[0], local_y, bz_off, bx_r * SCALE, bz_r * SCALE, 16))
            parts.append(build_lofted_part(
                f"Foot{suffix}", f_rings, ank_pos, closed_top=True, closed_bot=True,
                part_tag=f"foot_{suffix.lower()}",
                metallic=0.25 if cfg["mirror"] else 0.0
            ))

    return parts


def allowed_views_for_part(part_tag):
    """Prevent arm/torso/opposite-leg occlusion and 3/4 face double-ghosting during UV projection."""
    if part_tag == "head":
        # Orthogonal 4 views (Front, Side-L, Back, Side-R) prevent 3/4 perspective double-eye ghosting
        return [0, 2, 4, 6]
    if part_tag in ("braid", "collar", "wraith_body", "cowl"):
        return [0, 1, 2, 3, 4, 5, 6, 7]
    if part_tag == "torso":
        # Exclude exact 90/270 side views where hanging arm occludes the ribcage
        return [0, 1, 3, 4, 5, 7]
    if part_tag == "cape":
        return [0, 1, 2, 3, 4]
    if part_tag in ("arm_l", "forearm_l", "pauldron"):
        return [0, 1, 2, 3, 4]
    if part_tag in ("arm_r", "forearm_r"):
        return [0, 4, 5, 6, 7]
    if part_tag in ("thigh_l", "shin_l", "skirt_l", "foot_l"):
        return [0, 1, 2, 3, 4]
    if part_tag in ("thigh_r", "shin_r", "skirt_r", "foot_r"):
        return [0, 4, 5, 6, 7]
    if part_tag == "coat_back":
        return [2, 3, 4, 5, 6]
    return [0, 1, 2, 3, 4, 5, 6, 7]


def project_point_into_view(pt, view, floor_y):
    """Map 3D rest point (X, Y, Z) -> floating-point (u_px, v_px) in view cell (362x543)."""
    u_px = view["cx"] + float(np.dot(pt, view["right_dir"])) / SCALE
    v_px = y_to_px(pt[1], floor_y)
    return u_px, v_px


def sample_view_nearest_fg(view, u_px, v_px, max_search=28, x_side_filter=0):
    """Sample RGBA from view at (u_px, v_px); if outside foreground, walk inward toward cx along scanline."""
    rgba = view["rgba"]
    h, w, _ = rgba.shape
    yi = int(np.clip(round(v_px), 0, h - 1))
    ui = int(np.clip(round(u_px), 0, w - 1))

    # Optional left/right half-plane check to stop left leg sampling right leg in front/back views
    def ok_side(x):
        if x_side_filter == 0 or view["idx"] in (2, 6):
            return True
        # In front (0,1,7): -X (left limb, filter=-1) is on viewer's right (x >= cx - 4)
        # In back (3,4,5): -X (left limb, filter=-1) is on viewer's left (x <= cx + 4)
        front_half = view["idx"] in (0, 1, 7)
        if x_side_filter < 0:
            return x >= view["cx"] - 4 if front_half else x <= view["cx"] + 4
        return x <= view["cx"] + 4 if front_half else x >= view["cx"] - 4

    if rgba[yi, ui, 3] >= 245 and ok_side(ui):
        return rgba[yi, ui].astype(np.float32)

    # Search horizontally toward part side / view cx for solid interior pixel
    step = 1 if view["cx"] > ui else -1
    for d in range(1, max_search + 1):
        nx = ui + step * d
        if 0 <= nx < w and rgba[yi, nx, 3] >= 245 and ok_side(nx):
            return rgba[yi, nx].astype(np.float32)
    for d in range(1, max_search + 1):
        nx = ui - step * d
        if 0 <= nx < w and rgba[yi, nx, 3] >= 245 and ok_side(nx):
            return rgba[yi, nx].astype(np.float32)
    return None


def nearest_fill(view, side):
    """Cached nearest-solid-pixel lookup for a view (optionally limited to one body half)."""
    cache = view.setdefault("_near", {})
    if side in cache:
        return cache[side]
    from scipy import ndimage
    solid = view["rgba"][:, :, 3] >= 245
    if side != 0 and view["idx"] not in (2, 6):
        xs = np.arange(solid.shape[1])[None, :]
        front_half = view["idx"] in (0, 1, 7)
        if side < 0:
            ok = (xs >= view["cx"] - 4) if front_half else (xs <= view["cx"] + 4)
        else:
            ok = (xs <= view["cx"] + 4) if front_half else (xs >= view["cx"] - 4)
        solid = solid & ok
    if not solid.any():
        solid = view["rgba"][:, :, 3] >= 245
    dist, (iy, ix) = ndimage.distance_transform_edt(~solid, return_indices=True)
    cache[side] = (iy, ix, dist)
    return cache[side]


def atlas_layout(parts):
    """Head gets a 1024x896 tile (face detail); every other part shares 512-wide slots."""
    rects = {}
    others = []
    for i, p in enumerate(parts):
        if p.get("prebaked"):
            continue
        if p["part_tag"] == "head":
            rects[i] = HEAD_RECT
        else:
            others.append(i)
    rows = max(1, int(math.ceil(len(others) / 6.0)))
    th = 1024 // rows
    slots = []
    for r in range(rows):
        for c in range(2):
            slots.append((1024 + c * 512, r * th, 1024 + (c + 1) * 512, (r + 1) * th))
    for r in range(rows):
        for c in range(4):
            slots.append((c * 512, 1024 + r * th, (c + 1) * 512, 1024 + (r + 1) * th))
    for k, i in enumerate(others):
        rects[i] = slots[k]
    return rects


def project_views(part, pts_tile, nrm_tile, views, cfg, allowed, x_side, is_head_part, fill_missing=True):
    """Multi-view projection of the turnaround sheets onto a tile of 3D surface points."""
    floor_y = cfg["floor_y"]
    H, W = pts_tile.shape[:2]
    acc_rgb = np.zeros((H, W, 3), dtype=np.float32)
    acc_w = np.zeros((H, W), dtype=np.float32)
    acc_alpha = np.zeros((H, W), dtype=np.float32)
    for v_idx in allowed:
        v = views[v_idx]
        vcx = v["head_cx"] if is_head_part else v["cx"]
        dots = np.sum(nrm_tile * v["view_dir"][None, None, :], axis=2)
        exp = 3.2 if part["part_tag"] == "head" else 2.8
        w_view = np.maximum(0.0, dots) ** exp
        if part["part_tag"] == "head":
            if v_idx == 0:
                w_view *= np.where(dots > 0.25, 6.0, 0.0)
            elif v_idx in (2, 6):
                w_view *= np.where(dots > 0.52, 1.0, 0.0)
        valid = w_view > 0.01
        u_px = vcx + np.sum(pts_tile * v["right_dir"][None, None, :], axis=2) / SCALE
        v_px = y_to_px(pts_tile[:, :, 1], floor_y)
        ui = np.clip(np.round(u_px).astype(int), 0, 361)
        vi = np.clip(np.round(v_px).astype(int), 0, 542)
        sampled = v["rgba"][vi, ui].astype(np.float32)
        if x_side != 0 and v_idx not in (2, 6):
            front_half = v_idx in (0, 1, 7)
            if x_side < 0:
                side_ok = (ui >= vcx - 4) if front_half else (ui <= vcx + 4)
            else:
                side_ok = (ui <= vcx + 4) if front_half else (ui >= vcx - 4)
            valid = valid & side_ok
        if part["alpha_clip"]:
            fg_ok = valid
            acc_rgb += sampled[:, :, :3] * w_view[:, :, None] * fg_ok[:, :, None]
            acc_alpha += (sampled[:, :, 3] / 255.0) * w_view * fg_ok
            acc_w += w_view * fg_ok
        else:
            fg_ok = valid & (sampled[:, :, 3] >= 245)
            acc_rgb += sampled[:, :, :3] * w_view[:, :, None] * fg_ok[:, :, None]
            acc_alpha += w_view * fg_ok
            acc_w += w_view * fg_ok

    if not part["alpha_clip"] and fill_missing:
        # Texels no view sees directly (inner legs, under the chin): nearest solid pixel of the best view.
        miss = acc_w < 1e-4
        if miss.any():
            best_w = np.full((H, W), -1.0, dtype=np.float32)
            best_rgb = np.zeros((H, W, 3), dtype=np.float32)
            for pass_idx, cand in ((0, allowed), (1, [0, 4, 1, 7, 3, 5])):
                todo = miss & (best_w < 0) if pass_idx == 1 else miss
                if not todo.any():
                    break
                for v_idx in cand:
                    v = views[v_idx]
                    dot = np.sum(nrm_tile * v["view_dir"][None, None, :], axis=2)
                    wv = np.maximum(0.0, dot) ** 2.0 if pass_idx == 0 else 0.1 + np.abs(dot)
                    vcx = v["head_cx"] if is_head_part else v["cx"]
                    u_px = vcx + np.sum(pts_tile * v["right_dir"][None, None, :], axis=2) / SCALE
                    v_px = y_to_px(pts_tile[:, :, 1], floor_y)
                    ui = np.clip(np.round(u_px).astype(int), 0, 361)
                    vi = np.clip(np.round(v_px).astype(int), 0, 542)
                    iy, ix, dist = nearest_fill(v, x_side)
                    ok = todo & (wv > 0.01) & (wv > best_w) & (dist[vi, ui] <= 40)
                    if ok.any():
                        rgb = v["rgba"][iy[vi, ui], ix[vi, ui], :3].astype(np.float32)
                        best_rgb[ok] = rgb[ok]
                        best_w[ok] = wv[ok]
            got = miss & (best_w >= 0)
            acc_rgb[got] = best_rgb[got]
            acc_w[got] = 1.0
            acc_alpha[got] = 1.0
    elif part["alpha_clip"]:
        acc_alpha = np.where(acc_w > 1e-4, acc_alpha / np.maximum(acc_w, 1e-4), 0.0)

    rgb = np.where(acc_w[:, :, None] > 1e-4, acc_rgb / np.maximum(acc_w[:, :, None], 1e-4), 0.0)
    return rgb, acc_w, acc_alpha


def bake_face_head(part, pts_tile, nrm_tile, views, cfg, face):
    """
    High-resolution head texture: the front, 3/4 and near-profile bust studies, each weighted by how squarely it
    sees the surface (steep exponent, so features never double), with the colour-matched turnaround on the back.
    """
    T, Tw, _ = project_views(part, pts_tile, nrm_tile, views, cfg, [0, 2, 4, 6], 0, True)
    P, A = sample_face(face, pts_tile[..., 0], pts_tile[..., 1])
    nz = nrm_tile[..., 2]
    wsum = 3.0 * np.maximum(nz, 0.0) ** 6 * smoothstep(0.55, 0.95, A)
    acc = P * wsum[..., None]
    for key in ("p2", "p3"):
        pnl = face["panels"].get(key)
        if pnl is None or "psi" not in pnl:
            continue
        Pk, Ak, facing = sample_side_panel(face, pnl, pts_tile, nrm_tile)
        wk = np.maximum(facing, 0.0) ** 6 * smoothstep(0.55, 0.95, Ak) * smoothstep(0.78, 0.5, nz)
        acc += Pk * wk[..., None]
        wsum = wsum + wk
    photo = acc / np.maximum(wsum, 1e-6)[..., None]
    cover = smoothstep(0.01, 0.12, wsum)
    band = (cover > 0.9) & (Tw > 1e-4)
    gain = np.ones(3, dtype=np.float32)
    if band.sum() > 200:
        gain = np.clip(photo[band].mean(axis=0) / np.maximum(T[band].mean(axis=0), 1.0), 0.6, 1.7)
    rgb = cover[..., None] * photo + (1.0 - cover[..., None]) * np.clip(T * gain[None, None, :], 0, 255)
    return paint_mouth_interior(rgb, pts_tile, face)


def pack_uvs_and_bake_atlas(parts, views, cfg, face=None):
    """
    Assign cylindrical UVs per part, pack them into a 2048 atlas (large head tile + 512-wide slots) and bake each
    texel from the turnaround views (and, for the head, the high-resolution bust study).
    """
    atlas_size = ATLAS_SIZE
    rects = atlas_layout(parts)
    pad = 6
    atlas_f = np.zeros((atlas_size, atlas_size, 4), dtype=np.float32)

    for p_idx, part in enumerate(parts):
        if part.get("prebaked"):
            continue
        n_rings, n_seg = part["rings_shape"]
        verts = part["verts"]
        rest_pts = part["rest_pts"]
        rest_normals = part["rest_normals"]
        rx0, ry0, rx1, ry1 = rects[p_idx]

        new_verts, new_normals, new_rest_pts, new_rest_norms, new_uvs = [], [], [], [], []
        u0 = (rx0 + pad) / atlas_size
        u1 = (rx1 - pad) / atlas_size
        v0 = (ry0 + pad) / atlas_size
        v1 = (ry1 - pad) / atlas_size

        for r_idx in range(n_rings):
            tv = r_idx / max(1, n_rings - 1)
            v_img = v0 + tv * (v1 - v0)
            v_unity = 1.0 - v_img
            for s_idx in range(n_seg + 1):
                src_s = s_idx % n_seg
                idx = r_idx * n_seg + src_s
                tu = s_idx / float(n_seg)
                u_img = u0 + tu * (u1 - u0)
                new_verts.append(verts[idx])
                new_normals.append(part["normals"][idx])
                new_rest_pts.append(rest_pts[idx])
                new_rest_norms.append(rest_normals[idx])
                new_uvs.append((u_img, v_unity))

        new_tris = []
        stride = n_seg + 1
        for r_idx in range(n_rings - 1):
            b0 = r_idx * stride
            b1 = (r_idx + 1) * stride
            for s_idx in range(n_seg):
                a, b, c, d = b0 + s_idx, b0 + s_idx + 1, b1 + s_idx, b1 + s_idx + 1
                new_tris.append((a, c, b))
                new_tris.append((b, c, d))

        ring_v_count = n_rings * n_seg
        cap_offset = len(new_verts)
        for ci in range(ring_v_count, len(verts)):
            is_top = (ci == ring_v_count)
            v_img = v0 if is_top else v1
            new_verts.append(verts[ci])
            new_normals.append(part["normals"][ci])
            new_rest_pts.append(rest_pts[ci])
            new_rest_norms.append(rest_normals[ci])
            new_uvs.append((0.5 * (u0 + u1), 1.0 - v_img))

        def remap(vi):
            if vi >= ring_v_count:
                return cap_offset + (vi - ring_v_count)
            return (vi // n_seg) * stride + (vi % n_seg)

        for t0, t1, t2 in part["tris"]:
            if t0 >= ring_v_count or t1 >= ring_v_count or t2 >= ring_v_count:
                new_tris.append((remap(t0), remap(t1), remap(t2)))

        part["verts"] = np.array(new_verts, dtype=np.float32)
        part["rest_pts"] = np.array(new_rest_pts, dtype=np.float32)
        part["normals"] = np.array(new_normals, dtype=np.float32)
        part["rest_normals"] = np.array(new_rest_norms, dtype=np.float32)
        part["uvs"] = np.array(new_uvs, dtype=np.float32)
        part["tris"] = np.array(new_tris, dtype=np.int32)

        px0, px1 = rx0 + pad, rx1 - pad
        py0, py1 = ry0 + pad, ry1 - pad
        rest_grid_p = np.array(new_rest_pts[:n_rings * stride], dtype=np.float32).reshape(n_rings, stride, 3)
        rest_grid_n = np.array(new_rest_norms[:n_rings * stride], dtype=np.float32).reshape(n_rings, stride, 3)

        xs_tile = np.arange(px0, px1 + 1) + 0.5
        ys_tile = np.arange(py0, py1 + 1) + 0.5
        tu_arr = np.clip((xs_tile / atlas_size - u0) / max(1e-6, u1 - u0), 0.0, 1.0) * n_seg
        tv_arr = np.clip((ys_tile / atlas_size - v0) / max(1e-6, v1 - v0), 0.0, 1.0) * (n_rings - 1)
        s0 = np.clip(np.floor(tu_arr).astype(int), 0, n_seg - 1)
        sf = tu_arr - s0
        r0 = np.clip(np.floor(tv_arr).astype(int), 0, n_rings - 2)
        rf = tv_arr - r0

        def bilerp(grid):
            g00 = grid[r0[:, None], s0[None, :]]
            g01 = grid[r0[:, None], s0[None, :] + 1]
            g10 = grid[r0[:, None] + 1, s0[None, :]]
            g11 = grid[r0[:, None] + 1, s0[None, :] + 1]
            return ((1 - rf[:, None, None]) * ((1 - sf[None, :, None]) * g00 + sf[None, :, None] * g01)
                    + rf[:, None, None] * ((1 - sf[None, :, None]) * g10 + sf[None, :, None] * g11))

        pts_tile = bilerp(rest_grid_p)
        nrm_tile = bilerp(rest_grid_n)
        nrm_tile = nrm_tile / np.maximum(np.linalg.norm(nrm_tile, axis=2, keepdims=True), 1e-6)

        x_side = -1 if part["part_tag"].endswith("_l") else (1 if part["part_tag"].endswith("_r") else 0)
        is_head_part = part["part_tag"] in ("head", "braid")
        if part["part_tag"] == "head" and face is not None:
            tile_rgb = bake_face_head(part, pts_tile, nrm_tile, views, cfg, face)
            tile_a = 1.0
        else:
            tile_rgb, _, acc_alpha = project_views(part, pts_tile, nrm_tile, views, cfg,
                                                  allowed_views_for_part(part["part_tag"]), x_side, is_head_part)
            tile_a = 1.0 if not part["alpha_clip"] else np.clip(acc_alpha, 0.0, 1.0)

        atlas_f[py0:py1 + 1, px0:px1 + 1, :3] = tile_rgb
        atlas_f[py0:py1 + 1, px0:px1 + 1, 3] = tile_a * 255.0
        for d in range(1, pad):
            atlas_f[py0 - d, px0:px1 + 1] = atlas_f[py0, px0:px1 + 1]
            atlas_f[py1 + d, px0:px1 + 1] = atlas_f[py1, px0:px1 + 1]
            atlas_f[py0 - d:py1 + d + 1, px0 - d] = atlas_f[py0 - d:py1 + d + 1, px0]
            atlas_f[py0 - d:py1 + d + 1, px1 + d] = atlas_f[py0 - d:py1 + d + 1, px1]

    bake_face_patches(parts, atlas_f, face)
    # Glow parts sample this corner texel: keep it white.
    atlas_f[atlas_size - 4:, atlas_size - 4:, :] = 255.0
    return np.clip(atlas_f, 0, 255).astype(np.uint8)


def build_portrait(hero_id, views, face_zip_path):
    """Build a crisp transparent 330x420 (exact 165:210 ratio) Hero Card portrait."""
    target_w, target_h = 330, 420
    if face_zip_path and os.path.exists(SOURCE_ZIP):
        with zipfile.ZipFile(SOURCE_ZIP) as z:
            raw = z.read(face_zip_path)
        im = np.array(Image.open(io.BytesIO(raw)).convert("RGB"))
        h, w, _ = im.shape
        # The face.jpg images have 3 head/bust studies side-by-side; first panel is front view
        panel = im[:, :w // 3 - 42]
        # Key out background cleanly
        rgba, fg, _ = extract_cell_rgba(panel, shadow_y=h)
        ys, xs = np.where(rgba[:, :, 3] > 128)
        if len(ys):
            # Crop tightly around bust with pleasant headroom
            y0 = max(0, int(ys.min() - (ys.max() - ys.min()) * 0.08))
            y1 = min(h, int(ys.max()))
            cx = int(0.5 * (xs.min() + xs.max()))
            crop_h = y1 - y0
            crop_w = int(round(crop_h * target_w / target_h))
            x0 = max(0, cx - crop_w // 2)
            x1 = x0 + crop_w
            if x1 > panel.shape[1]:
                x1 = panel.shape[1]
                x0 = max(0, x1 - crop_w)
            cropped = Image.fromarray(rgba[y0:y1, x0:x1], mode="RGBA")
            return cropped.resize((target_w, target_h), Image.Resampling.LANCZOS)

    # For H05 and H06, crop upper torso & head from high-res V0 front view
    v0 = views[0]["rgba"]
    ys, xs = np.where(v0[:310, :, 3] > 128)
    y0 = max(0, int(ys.min()) - 8)
    y1 = min(543, y0 + 280)
    cx = int(round(views[0]["cx"]))
    crop_w = int(round((y1 - y0) * target_w / target_h))
    x0 = max(0, cx - crop_w // 2)
    x1 = min(362, x0 + crop_w)
    cropped = Image.fromarray(v0[y0:y1, x0:x1], mode="RGBA")
    return cropped.resize((target_w, target_h), Image.Resampling.LANCZOS)


def write_hero_binary(out_path, parts):
    """
    Binary format (little-endian):
      4B magic 'RBM2'
      int32 part_count
      Per part:
        string (uint8 len + utf8) name
        float32[3] pivot (x, y, z)
        float32 rest_z_deg
        uint8 flags (bit 0 = alpha_clip, bit 1 = emissive glow)
        float32 metallic
        int32 vertex_count
        float32[vertex_count * 3] positions
        float32[vertex_count * 3] normals
        float32[vertex_count * 2] uvs
        int32 index_count
        int32[index_count] triangles
    """
    with open(out_path, "wb") as f:
        f.write(b"RBM2")
        f.write(struct.pack("<i", len(parts)))
        for p in parts:
            nb = p["name"].encode("utf-8")
            f.write(struct.pack("<B", len(nb)))
            f.write(nb)
            f.write(struct.pack("<3f", *p["pivot"]))
            f.write(struct.pack("<f", float(p.get("rest_z_deg", 0.0))))
            flags = (1 if p["alpha_clip"] else 0) | (2 if p.get("glow") else 0)
            f.write(struct.pack("<Bf", flags, float(p["metallic"])))
            v = p["verts"]
            n = p["normals"]
            uv = p["uvs"]
            t = p["tris"].reshape(-1)
            f.write(struct.pack("<i", len(v)))
            f.write(v.astype("<f4").tobytes())
            f.write(n.astype("<f4").tobytes())
            f.write(uv.astype("<f4").tobytes())
            f.write(struct.pack("<i", len(t)))
            f.write(t.astype("<i4").tobytes())


# Facial patches sit inside the head at rest except these; lids are collapsed (eyes open) in previews.
def _preview_points(p):
    pts = p["rest_pts"]
    if p["part_tag"] == "face_lid":
        piv = np.array(p["pivot"], dtype=np.float32)
        q = pts - piv
        q[:, 1] *= 0.03
        return q + piv
    return pts


def render_view(parts, atlas, yaw, w, h, scale, center, bg=(22, 31, 46), part_filter=None):
    """Software Z-buffered orthographic render of the rest pose (texture + simple key/fill light)."""
    color_buf = np.full((h, w, 3), bg, dtype=np.float32)
    z_buf = np.full((h, w), -1e9, dtype=np.float32)
    ah, aw, _ = atlas.shape
    cy, sy = math.cos(yaw), math.sin(yaw)
    for p in parts:
        if part_filter is not None and not part_filter(p):
            continue
        pts = _preview_points(p)
        vx, vy, vz = pts[:, 0] - center[0], pts[:, 1] - center[1], pts[:, 2] - center[2]
        rx = vx * cy + vz * sy
        ry = vy
        rz = -vx * sy + vz * cy
        nx = p["rest_normals"][:, 0] * cy + p["rest_normals"][:, 2] * sy
        ny = p["rest_normals"][:, 1]
        nz = -p["rest_normals"][:, 0] * sy + p["rest_normals"][:, 2] * cy
        sx = w * 0.5 - rx * scale      # viewed from +Z: character right (+X) is screen left
        sy_scr = h * 0.5 - ry * scale
        glow = p.get("glow", False)
        for tri in p["tris"]:
            i0, i1, i2 = tri
            ex1, ey1 = sx[i1] - sx[i0], sy_scr[i1] - sy_scr[i0]
            ex2, ey2 = sx[i2] - sx[i0], sy_scr[i2] - sy_scr[i0]
            area = ex1 * ey2 - ey1 * ex2
            if not p["alpha_clip"] and area <= 0:
                continue
            if abs(area) < 1e-4:
                continue
            minx = max(0, int(math.floor(min(sx[i0], sx[i1], sx[i2]))))
            maxx = min(w - 1, int(math.ceil(max(sx[i0], sx[i1], sx[i2]))))
            miny = max(0, int(math.floor(min(sy_scr[i0], sy_scr[i1], sy_scr[i2]))))
            maxy = min(h - 1, int(math.ceil(max(sy_scr[i0], sy_scr[i1], sy_scr[i2]))))
            if minx > maxx or miny > maxy:
                continue
            xs_g, ys_g = np.meshgrid(np.arange(minx, maxx + 1) + 0.5, np.arange(miny, maxy + 1) + 0.5)
            w0 = ((sx[i1] - xs_g) * (sy_scr[i2] - ys_g) - (sy_scr[i1] - ys_g) * (sx[i2] - xs_g)) / area
            w1 = ((sx[i2] - xs_g) * (sy_scr[i0] - ys_g) - (sy_scr[i2] - ys_g) * (sx[i0] - xs_g)) / area
            w2 = 1.0 - w0 - w1
            inside = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
            if not np.any(inside):
                continue
            z_val = w0 * rz[i0] + w1 * rz[i1] + w2 * rz[i2]
            z_ok = inside & (z_val > z_buf[miny:maxy + 1, minx:maxx + 1])
            if not np.any(z_ok):
                continue
            if glow:
                shaded = np.ones(z_val.shape + (3,), dtype=np.float32) * np.array([255, 170, 80], dtype=np.float32)
            else:
                u_val = w0 * p["uvs"][i0, 0] + w1 * p["uvs"][i1, 0] + w2 * p["uvs"][i2, 0]
                v_val = w0 * p["uvs"][i0, 1] + w1 * p["uvs"][i1, 1] + w2 * p["uvs"][i2, 1]
                tx = np.clip(np.round(u_val * aw - 0.5).astype(int), 0, aw - 1)
                ty = np.clip(np.round((1.0 - v_val) * ah - 0.5).astype(int), 0, ah - 1)
                tex = atlas[ty, tx].astype(np.float32)
                if p["alpha_clip"]:
                    z_ok = z_ok & (tex[:, :, 3] >= 110)
                    if not np.any(z_ok):
                        continue
                ln = w0 * nz[i0] + w1 * nz[i1] + w2 * nz[i2]
                ly = w0 * ny[i0] + w1 * ny[i1] + w2 * ny[i2]
                lx = w0 * nx[i0] + w1 * nx[i1] + w2 * nx[i2]
                shade = 0.62 + 0.45 * np.maximum(0.0, 0.45 * lx + 0.5 * ly + 0.74 * ln)
                shaded = np.clip(tex[:, :, :3] * shade[:, :, None], 0, 255)
            yy, xx = np.where(z_ok)
            z_buf[miny + yy, minx + xx] = z_val[yy, xx]
            color_buf[miny + yy, minx + xx] = shaded[yy, xx]
    return Image.fromarray(color_buf.astype(np.uint8))


def render_preview_turntable(parts, atlas, out_path):
    """Full-body rest pose from 4 angles, plus a head close-up row (front, 3/4 both sides, profile)."""
    w, h = 240, 320
    sheet = Image.new("RGB", (w * 4, h + 300), (22, 31, 46))
    for a_idx, yaw in enumerate((0.0, math.pi * 0.25, math.pi * 0.5, math.pi)):
        sheet.paste(render_view(parts, atlas, yaw, w, h, 130.0, (0.0, 1.13, 0.0)), (a_idx * w, 0))
    head = next((p for p in parts if p["part_tag"] == "head"), None)
    if head is not None:
        hc = head["rest_pts"].mean(axis=0)
        hc = (0.0, float(hc[1]) - 0.01, 0.0)
        for a_idx, yaw in enumerate((0.0, -math.pi * 0.22, math.pi * 0.3, math.pi * 0.5)):
            img = render_view(parts, atlas, yaw, w, 300, 900.0, hc,
                              part_filter=lambda p: p["part_tag"] in ("head", "braid", "glow", "collar", "cowl", "torso")
                              or p["part_tag"].startswith("face_"))
            sheet.paste(img, (a_idx * w, h))
    sheet.save(out_path)


def main():
    out_dir = os.environ.get("RB_OUT_DIR", OUT_DIR)
    only = [h for h in os.environ.get("RB_HEROES", "").split(",") if h]
    os.makedirs(out_dir, exist_ok=True)
    os.makedirs(PREVIEW_DIR, exist_ok=True)

    for hero_id, sheet_name, face_zip in TURNAROUND_FILES:
        if only and hero_id not in only:
            continue
        sheet_path = os.path.join(TURNAROUND_DIR, sheet_name)
        cfg = HERO_CFG[hero_id]
        print(f"Building {hero_id} from {sheet_name}...")
        views = calibrate_views(sheet_path, cfg)
        face = load_face_study(hero_id, face_zip, cfg)
        parts = build_hero_parts(hero_id, views, cfg, face)
        atlas = pack_uvs_and_bake_atlas(parts, views, cfg, face)
        portrait = build_portrait(hero_id, views, face_zip)

        Image.fromarray(atlas, mode="RGBA").save(os.path.join(out_dir, f"{hero_id}_Atlas.png"))
        portrait.save(os.path.join(out_dir, f"{hero_id}_Portrait.png"))
        write_hero_binary(os.path.join(out_dir, f"{hero_id}.bytes"), parts)

        render_preview_turntable(parts, atlas, os.path.join(PREVIEW_DIR, f"{hero_id}_3D_Preview.png"))
        total_tris = sum(len(p["tris"]) for p in parts)
        print(f"  -> {len(parts)} parts, {total_tris} tris | face study: {'yes' if face else 'no'}")


if __name__ == "__main__":
    main()
