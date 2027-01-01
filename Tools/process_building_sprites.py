#!/usr/bin/env python3
"""
Tools/process_building_sprites.py

Reusable sprite cutout & manifest updater for 'The War of Logistic'.
Usage (via uv):
  uv run --with pillow --with numpy --with scipy python3 Tools/process_building_sprites.py \
      --src path/to/raw_render.jpg --id bakery --size 640

Automatically:
1. Removes pure-white (#FFFFFF) background and enclosed white gaps with anti-aliased alpha feathering
   and white-halo color decontamination.
2. Tight-crops and scales longest side to 640px (for 2x2 buildings) or 768px (for 3x3 buildings).
3. Saves RGBA PNG to both:
   - Game/public/sprites/buildings/<id>.png
   - Assets/_Project/Resources/Sprites/Buildings/<id>.png (+ generates .png.meta if missing)
4. Updates sprite dimensions & spriteAvailable=true in Game/public/sprites/buildings/manifest.json.
"""
import argparse
import json
import os
import uuid
import numpy as np
from PIL import Image
from scipy import ndimage

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WEB_BUILDINGS_DIR = os.path.join(REPO_ROOT, "Game", "public", "sprites", "buildings")
UNITY_BUILDINGS_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Resources", "Sprites", "Buildings")
MANIFEST_PATH = os.path.join(WEB_BUILDINGS_DIR, "manifest.json")
META_TEMPLATE = os.path.join(UNITY_BUILDINGS_DIR, "woodcutter.png.meta")


def cutout_white_bg(im: Image.Image, target_px: int, pad: int = 6) -> Image.Image:
    rgba = im.convert("RGBA")
    arr = np.array(rgba, dtype=np.float32)
    rgb = arr[:, :, :3]
    orig_a = arr[:, :, 3] / 255.0
    rgb = rgb * orig_a[:, :, None] + 255.0 * (1.0 - orig_a[:, :, None])

    max_c = np.max(rgb, axis=2)
    min_c = np.min(rgb, axis=2)
    sat = max_c - min_c
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]

    bg_loose = (lum > 224.0) & (sat < 16.0) & (min_c > 214.0)
    bg_strict = (lum > 245.0) & (sat < 8.0) & (min_c > 240.0)

    h, w = lum.shape
    seed = np.zeros((h, w), dtype=bool)
    seed[0, :] = bg_loose[0, :]
    seed[-1, :] = bg_loose[-1, :]
    seed[:, 0] = bg_loose[:, 0]
    seed[:, -1] = bg_loose[:, -1]

    struct8 = np.ones((3, 3), dtype=bool)
    ext_bg = ndimage.binary_propagation(seed, mask=bg_loose, structure=struct8)

    labeled_holes, num_holes = ndimage.label(bg_strict & (~ext_bg), structure=struct8)
    if num_holes > 0:
        counts = np.bincount(labeled_holes.ravel())
        big_hole_labels = np.where(counts >= 22)[0]
        big_hole_labels = big_hole_labels[big_hole_labels != 0]
        if len(big_hole_labels) > 0:
            hole_mask = np.isin(labeled_holes, big_hole_labels)
            hole_mask = ndimage.binary_propagation(hole_mask, mask=(lum > 236.0) & (sat < 11.0), structure=struct8)
            ext_bg = ext_bg | hole_mask

    fg_raw = ~ext_bg
    fg_labels, num_fg = ndimage.label(fg_raw, structure=struct8)
    if num_fg > 1:
        fg_counts = np.bincount(fg_labels.ravel())
        fg_counts[0] = 0
        main_label = int(np.argmax(fg_counts))
        keep_labels = np.union1d(np.where(fg_counts >= 120)[0], [main_label])
        ext_bg = ~np.isin(fg_labels, keep_labels)

    dist_to_bg = ndimage.distance_transform_edt(~ext_bg)
    dist_to_fg = ndimage.distance_transform_edt(ext_bg)

    white_dist = np.sqrt(np.sum((255.0 - rgb) ** 2, axis=2)) / 441.673
    edge_band = (~ext_bg) & (dist_to_bg <= 2.2)

    alpha = np.where(ext_bg, 0.0, 1.0).astype(np.float32)
    ramp = np.clip((dist_to_bg - 0.35) / 1.65, 0.0, 1.0)
    color_alpha = np.clip(white_dist * 4.2, 0.0, 1.0)
    alpha = np.where(edge_band, np.minimum(1.0, np.maximum(ramp * 0.85, color_alpha)), alpha)

    blurred_mask = ndimage.gaussian_filter((~ext_bg).astype(np.float32), sigma=0.55)
    alpha = np.where(dist_to_bg <= 1.5, np.minimum(alpha, np.clip(blurred_mask * 1.15, 0.0, 1.0)), alpha)
    alpha[ext_bg & (dist_to_fg > 0.8)] = 0.0
    alpha[alpha < 0.02] = 0.0

    semi = (alpha > 0.02) & (alpha < 0.98)
    a_safe = np.maximum(alpha[:, :, None], 0.12)
    decontam_rgb = np.where(
        semi[:, :, None],
        np.clip((rgb - (1.0 - alpha[:, :, None]) * 255.0) / a_safe, 0.0, 255.0),
        rgb,
    )

    out_arr = np.zeros((h, w, 4), dtype=np.uint8)
    out_arr[:, :, :3] = np.round(decontam_rgb).astype(np.uint8)
    out_arr[:, :, 3] = np.round(alpha * 255.0).astype(np.uint8)

    ys, xs = np.where(out_arr[:, :, 3] > 4)
    if len(xs) == 0:
        raise RuntimeError("Cutout produced empty image!")
    cropped = Image.fromarray(out_arr[int(ys.min()):int(ys.max()) + 1, int(xs.min()):int(xs.max()) + 1], mode="RGBA")

    cw, ch = cropped.size
    scale = (target_px - 2 * pad) / float(max(cw, ch))
    nw = max(1, int(round(cw * scale)))
    nh = max(1, int(round(ch * scale)))
    resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)

    final_im = Image.new("RGBA", (nw + 2 * pad, nh + 2 * pad), (0, 0, 0, 0))
    final_im.paste(resized, (pad, pad))
    return final_im


def write_unity_meta(meta_path: str, template_meta_path: str) -> None:
    if os.path.exists(meta_path) or not os.path.exists(template_meta_path):
        return
    with open(template_meta_path, "r", encoding="utf-8") as f:
        lines = f.readlines()
    new_guid = uuid.uuid4().hex
    with open(meta_path, "w", encoding="utf-8") as f:
        for line in lines:
            f.write(f"guid: {new_guid}\n" if line.startswith("guid: ") else line)


def update_manifest_for_id(building_id: str, w_px: int, h_px: int) -> None:
    if not os.path.exists(MANIFEST_PATH):
        return
    with open(MANIFEST_PATH, "r", encoding="utf-8") as f:
        manifest = json.load(f)

    for entry in manifest.get("buildings", []):
        if entry["id"] == building_id:
            if entry["status"] != "existing":
                entry["status"] = "generated"
            entry["spriteAvailable"] = True
            sp = entry["sprite"]
            sp["effectiveWebPublicPath"] = sp["webPublicPath"]
            sp["fallbackSpriteId"] = None
            sp["effectiveUnityResourcesLoadPath"] = sp["unityResourcesLoadPath"]
            sp["widthPx"] = w_px
            sp["heightPx"] = h_px
            sp["aspectRatioHOverW"] = round(h_px / float(w_px), 4)
            break

    buildings = manifest.get("buildings", [])
    manifest["readySpritesCount"] = sum(1 for x in buildings if x.get("spriteAvailable"))
    manifest["newlyGeneratedSprites"] = sum(1 for x in buildings if x.get("status") == "generated")
    manifest["pendingQuotaSprites"] = sum(1 for x in buildings if not x.get("spriteAvailable"))

    with open(MANIFEST_PATH, "w", encoding="utf-8") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=2)


def main() -> None:
    parser = argparse.ArgumentParser(description="Cut out white-bg isometric building sprite and sync to Web + Unity.")
    parser.add_argument("--src", required=True, help="Source image path (.jpg/.png)")
    parser.add_argument("--id", required=True, help="Canonical building ID (e.g. bakery, windmill, armory)")
    parser.add_argument("--size", type=int, default=640, help="Max pixel dimension (640 for 2x2, 768 for 3x3)")
    args = parser.parse_args()

    im = Image.open(args.src)
    cut = cutout_white_bg(im, target_px=args.size, pad=6)

    web_dst = os.path.join(WEB_BUILDINGS_DIR, f"{args.id}.png")
    unity_dst = os.path.join(UNITY_BUILDINGS_DIR, f"{args.id}.png")
    os.makedirs(WEB_BUILDINGS_DIR, exist_ok=True)
    os.makedirs(UNITY_BUILDINGS_DIR, exist_ok=True)

    cut.save(web_dst, format="PNG", optimize=True)
    cut.save(unity_dst, format="PNG", optimize=True)
    write_unity_meta(unity_dst + ".meta", META_TEMPLATE)
    update_manifest_for_id(args.id, cut.width, cut.height)

    print(f"Processed '{args.id}' -> {cut.size}, synced Web + Unity + manifest.json")


if __name__ == "__main__":
    main()
