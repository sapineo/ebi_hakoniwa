"""Generate Stage 1 placeholder sprites (waterway tiles, role shrimp, status FX) without modifying PixelLab assets."""

from __future__ import annotations

import os
from datetime import datetime, timezone
from typing import Dict, Tuple
from PIL import Image, ImageDraw

from generate_placeholders import (
    DIRECTIONS,
    MOTIONS,
    SPECIES_PALETTES,
    SPRITE_ROOT,
    draw_shrimp_frame,
)
from manifest_manager import (
    PROJECT_ROOT,
    compute_params_hash,
    load_manifest,
    save_manifests,
    upsert_entry,
)
from pixel_processor import align_frames_to_foot_baseline, pack_horizontal_spritesheet, validate_frame

ROLE_SPECIES: Dict[str, Tuple[Dict[str, Tuple[int, int, int, int]], Tuple[int, int, int, int]]] = {
    "commander_ebi": (
        {
            **SPECIES_PALETTES["ebifly"],
            "ribbon": (245, 198, 56, 255),
            "hair": (232, 206, 255, 255),
        },
        (250, 205, 62, 255),  # Gold commander cap badge
    ),
    "traffic_ebi": (
        {
            **SPECIES_PALETTES["ebifly"],
            "ribbon": (56, 204, 240, 255),
            "hair": (178, 224, 250, 255),
        },
        (56, 212, 245, 255),  # Cyan traffic helmet badge
    ),
    "mama_ebi": (
        {
            **SPECIES_PALETTES["ebifly"],
            "ribbon": (248, 122, 168, 255),
            "hair": (245, 194, 226, 255),
        },
        (252, 134, 178, 255),  # Pink mama kerchief badge
    ),
}


def in_iso_diamond(x: int, y: int) -> bool:
    return (abs(x - 31.5) / 32.0 + abs(y - 15.5) / 16.0) <= 1.02


def generate_waterway_tiles(manifest: Dict) -> None:
    out_dir = os.path.join(SPRITE_ROOT, "Terrain", "Waterway")
    os.makedirs(out_dir, exist_ok=True)

    stone = (158, 174, 190, 255)
    stone_hi = (206, 220, 232, 255)
    water_main = (72, 184, 238, 255)
    water_hi = (146, 224, 255, 255)
    water_deep = (52, 152, 214, 255)

    for mask in range(16):
        img = Image.new("RGBA", (64, 32), (0, 0, 0, 0))
        px = img.load()

        for y in range(32):
            for x in range(64):
                if not in_iso_diamond(x, y):
                    continue
                dx = (x - 31.5) / 31.5
                dy = (y - 15.5) / 15.5
                u = 0.5 + 0.5 * (dx + dy)
                v = 0.5 + 0.5 * (dy - dx)

                hub = abs(u - 0.5) <= 0.30 and abs(v - 0.5) <= 0.30
                arm_ne = bool(mask & 1) and v <= 0.5 and abs(u - 0.5) <= 0.30
                arm_se = bool(mask & 2) and u >= 0.5 and abs(v - 0.5) <= 0.30
                arm_sw = bool(mask & 4) and v >= 0.5 and abs(u - 0.5) <= 0.30
                arm_nw = bool(mask & 8) and u <= 0.5 and abs(v - 0.5) <= 0.30

                rim_hub = abs(u - 0.5) <= 0.38 and abs(v - 0.5) <= 0.38
                rim_ne = bool(mask & 1) and v <= 0.5 and abs(u - 0.5) <= 0.38
                rim_se = bool(mask & 2) and u >= 0.5 and abs(v - 0.5) <= 0.38
                rim_sw = bool(mask & 4) and v >= 0.5 and abs(u - 0.5) <= 0.38
                rim_nw = bool(mask & 8) and u <= 0.5 and abs(v - 0.5) <= 0.38

                is_water = hub or arm_ne or arm_se or arm_sw or arm_nw
                is_rim = rim_hub or rim_ne or rim_se or rim_sw or rim_nw

                if is_water:
                    ripple = ((x + y * 2) % 9 == 0)
                    px[x, y] = water_hi if ripple else (water_deep if ((x + y) % 7 == 0) else water_main)
                elif is_rim:
                    px[x, y] = stone_hi if y < 16 else stone

        out_path = os.path.join(out_dir, f"tile_waterway_mask_{mask:02d}.png")
        img.save(out_path, "PNG")
        rel = os.path.relpath(out_path, PROJECT_ROOT).replace("\\", "/")
        lid = f"tile_waterway_mask_{mask:02d}"
        params = {"tile_id": lid, "mask": mask, "size": [64, 32]}
        upsert_entry(
            manifest,
            {
                "logical_asset_id": lid,
                "category": "terrain",
                "prototype_image": None,
                "generator_tool": "local_provisional_placeholder",
                "generation_params": params,
                "params_hash": compute_params_hash(params),
                "generated_at": datetime.now(timezone.utc).isoformat(),
                "job_id": f"placeholder_{lid}",
                "direction": "iso",
                "motion": "static",
                "frame_count": 1,
                "frame_width": 64,
                "frame_height": 32,
                "resolution": "64x32",
                "pivot": {"x": 0.5, "y": 0.5},
                "file_path": rel,
                "cost_credits": 0,
                "validation_result": "ok",
                "adoption_status": "provisional_placeholder",
                "is_pixellab_generated": False,
            },
        )


def generate_stage1_fx(manifest: Dict) -> None:
    out_dir = os.path.join(SPRITE_ROOT, "Props")
    os.makedirs(out_dir, exist_ok=True)

    # fx_immobilized: dizzy amber/white swirl icon (24x24)
    im_imm = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    d1 = ImageDraw.Draw(im_imm)
    d1.ellipse([2, 2, 21, 21], fill=(56, 46, 68, 220), outline=(255, 224, 108, 255), width=2)
    d1.arc([6, 6, 17, 17], start=20, end=290, fill=(255, 242, 168, 255), width=2)
    d1.ellipse([10, 10, 13, 13], fill=(255, 132, 120, 255))
    p1 = os.path.join(out_dir, "fx_immobilized.png")
    im_imm.save(p1, "PNG")

    # fx_jam: red/orange traffic alert triangle (24x24)
    im_jam = Image.new("RGBA", (24, 24), (0, 0, 0, 0))
    d2 = ImageDraw.Draw(im_jam)
    d2.polygon([(12, 2), (22, 20), (2, 20)], fill=(238, 76, 64, 245), outline=(64, 20, 20, 255))
    d2.rectangle([11, 8, 13, 14], fill=(255, 248, 224, 255))
    d2.rectangle([11, 16, 13, 18], fill=(255, 248, 224, 255))
    p2 = os.path.join(out_dir, "fx_jam.png")
    im_jam.save(p2, "PNG")

    for lid, fpath in [("fx_immobilized", p1), ("fx_jam", p2)]:
        rel = os.path.relpath(fpath, PROJECT_ROOT).replace("\\", "/")
        params = {"prop_id": lid, "size": [24, 24]}
        upsert_entry(
            manifest,
            {
                "logical_asset_id": lid,
                "category": "props",
                "prototype_image": None,
                "generator_tool": "local_procedural_prop",
                "generation_params": params,
                "params_hash": compute_params_hash(params),
                "generated_at": datetime.now(timezone.utc).isoformat(),
                "job_id": f"procedural_{lid}",
                "direction": "iso",
                "motion": "static",
                "frame_count": 1,
                "frame_width": 24,
                "frame_height": 24,
                "resolution": "24x24",
                "pivot": {"x": 0.5, "y": 0.5},
                "file_path": rel,
                "cost_credits": 0,
                "validation_result": "ok",
                "adoption_status": "procedural_prop",
                "is_pixellab_generated": False,
            },
        )


def generate_role_shrimp(manifest: Dict) -> None:
    for sp_id, (pal, badge_col) in ROLE_SPECIES.items():
        out_dir = os.path.join(SPRITE_ROOT, "Shrimp", sp_id)
        os.makedirs(out_dir, exist_ok=True)
        for direction in DIRECTIONS:
            for motion in MOTIONS:
                raw_frames = []
                for fi in range(4):
                    fr = draw_shrimp_frame(pal, "ebifly", direction, motion, fi, size=64)
                    # Draw distinct role headwear emblem on top of head so roles are instantly readable
                    d = ImageDraw.Draw(fr)
                    bob = -1 if fi in (1, 3) else 0
                    cx = 26 if direction in ("SW", "NW") else 38
                    d.rectangle([cx - 6, 8 + bob, cx + 6, 13 + bob], fill=badge_col, outline=pal["outline"])
                    d.rectangle([cx - 3, 5 + bob, cx + 3, 8 + bob], fill=badge_col, outline=pal["outline"])
                    ok, msg = validate_frame(fr, 64, 64)
                    if not ok:
                        raise RuntimeError(f"Validation failed for {sp_id}: {msg}")
                    raw_frames.append(fr)

                aligned = align_frames_to_foot_baseline(raw_frames, target_foot_y_from_bottom=7)
                sheet = pack_horizontal_spritesheet(aligned)
                sheet_path = os.path.join(out_dir, f"{sp_id}_{direction}_{motion}.png")
                sheet.save(sheet_path, "PNG")
                rel = os.path.relpath(sheet_path, PROJECT_ROOT).replace("\\", "/")
                lid = f"shrimp_{sp_id}_{direction}_{motion}"
                params = {
                    "species_id": sp_id,
                    "direction": direction,
                    "motion": motion,
                    "frames": 4,
                    "size": [64, 64],
                    "stage": "stage1_placeholder",
                }
                upsert_entry(
                    manifest,
                    {
                        "logical_asset_id": lid,
                        "category": "shrimp",
                        "prototype_image": "ArtSource/Prototypes/ebifly.webp",
                        "generator_tool": "local_provisional_placeholder",
                        "generation_params": params,
                        "params_hash": compute_params_hash(params),
                        "generated_at": datetime.now(timezone.utc).isoformat(),
                        "job_id": f"placeholder_{lid}",
                        "direction": direction,
                        "motion": motion,
                        "frame_count": 4,
                        "frame_width": 64,
                        "frame_height": 64,
                        "resolution": "64x64",
                        "pivot": {"x": 0.5, "y": 0.12},
                        "file_path": rel,
                        "cost_credits": 0,
                        "validation_result": "ok",
                        "adoption_status": "provisional_placeholder",
                        "is_pixellab_generated": False,
                    },
                )


def main() -> None:
    manifest = load_manifest()
    generate_waterway_tiles(manifest)
    generate_stage1_fx(manifest)
    generate_role_shrimp(manifest)
    save_manifests(manifest)
    items = manifest.get("assets", [])
    pix_cnt = sum(1 for v in items if v.get("is_pixellab_generated"))
    print(f"Stage 1 placeholders registered. Total entries={len(items)}, PixelLab preserved={pix_cnt}")


if __name__ == "__main__":
    main()
