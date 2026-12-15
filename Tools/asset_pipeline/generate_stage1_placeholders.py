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
    "explorer_ebi": (
        {
            **SPECIES_PALETTES["ebifly"],
            "ribbon": (76, 208, 134, 255),
            "hair": (246, 232, 184, 255),
        },
        (72, 204, 126, 255),   # Emerald explorer compass cap
    ),
    "carrier_ebi": (
        {
            **SPECIES_PALETTES["ebifly"],
            "ribbon": (222, 148, 72, 255),
            "hair": (212, 196, 174, 255),
        },
        (214, 142, 68, 255),   # Ochre heavy carrier headband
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


def generate_decor_sprites(manifest: Dict) -> None:
    bldg_dir = os.path.join(SPRITE_ROOT, "Buildings")
    os.makedirs(bldg_dir, exist_ok=True)

    # 1. bldg_decor_lantern (Koromo Stone Lantern)
    im_l = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    dl = ImageDraw.Draw(im_l)
    dl.ellipse([18, 42, 46, 56], fill=(40, 44, 52, 90))
    dl.rectangle([26, 38, 38, 48], fill=(148, 152, 160, 255), outline=(48, 52, 60, 255))
    dl.rectangle([29, 25, 35, 39], fill=(170, 174, 180, 255), outline=(48, 52, 60, 255))
    dl.rectangle([24, 16, 40, 26], fill=(255, 224, 130, 255), outline=(88, 66, 36, 255))
    dl.polygon([(20, 17), (32, 8), (44, 17)], fill=(120, 126, 136, 255), outline=(44, 48, 56, 255))
    p_l = os.path.join(bldg_dir, "bldg_decor_lantern.png")
    im_l.save(p_l, "PNG")

    # 2. bldg_decor_flowerbed (Waterside Flowerbed)
    im_f = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    df = ImageDraw.Draw(im_f)
    df.polygon([(12, 42), (32, 32), (52, 42), (32, 52)], fill=(142, 92, 58, 255), outline=(66, 42, 26, 255))
    df.polygon([(16, 41), (32, 34), (48, 41), (32, 49)], fill=(66, 148, 72, 255))
    for fx, fy, col in [(24, 38, (255, 132, 168, 255)), (32, 35, (255, 220, 96, 255)), (40, 39, (255, 156, 98, 255)), (32, 43, (150, 210, 255, 255))]:
        df.ellipse([fx - 3, fy - 3, fx + 3, fy + 3], fill=col, outline=(70, 40, 50, 255))
    p_f = os.path.join(bldg_dir, "bldg_decor_flowerbed.png")
    im_f.save(p_f, "PNG")

    # 3. bldg_decor_statue (Golden Shrimp Statue)
    im_s = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    ds = ImageDraw.Draw(im_s)
    ds.ellipse([18, 42, 46, 56], fill=(40, 44, 52, 95))
    ds.rectangle([22, 36, 42, 48], fill=(168, 174, 184, 255), outline=(54, 58, 68, 255))
    ds.ellipse([24, 16, 40, 34], fill=(246, 196, 72, 255), outline=(110, 74, 22, 255))
    ds.polygon([(26, 17), (32, 8), (38, 17)], fill=(255, 228, 128, 255), outline=(110, 74, 22, 255))
    ds.rectangle([28, 32, 36, 37], fill=(238, 154, 64, 255), outline=(110, 74, 22, 255))
    p_s = os.path.join(bldg_dir, "bldg_decor_statue.png")
    im_s.save(p_s, "PNG")

    for lid, fpath in [
        ("bldg_decor_lantern", p_l),
        ("bldg_decor_flowerbed", p_f),
        ("bldg_decor_statue", p_s),
    ]:
        rel = os.path.relpath(fpath, PROJECT_ROOT).replace("\\", "/")
        params = {"bldg_id": lid, "size": [64, 64]}
        upsert_entry(
            manifest,
            {
                "logical_asset_id": lid,
                "category": "building",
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
                "frame_height": 64,
                "resolution": "64x64",
                "pivot": {"x": 0.5, "y": 0.25},
                "file_path": rel,
                "cost_credits": 0,
                "validation_result": "ok",
                "adoption_status": "provisional_placeholder",
                "is_pixellab_generated": False,
            },
        )


def generate_ecosystem_buildings(manifest: Dict) -> None:
    bldg_dir = os.path.join(SPRITE_ROOT, "Buildings")
    os.makedirs(bldg_dir, exist_ok=True)

    specs = [
        ("bldg_bathhouse", (220, 140, 96, 255), (255, 196, 130, 255), "steam"),
        ("bldg_cold_bath", (86, 178, 228, 255), (168, 234, 255, 255), "pool"),
        ("bldg_water_purifier", (72, 196, 178, 255), (144, 240, 226, 255), "tank"),
        ("bldg_waste_station", (134, 142, 120, 255), (190, 196, 164, 255), "bins"),
        ("bldg_compost_works", (118, 164, 82, 255), (174, 214, 118, 255), "leaf"),
        ("bldg_clinic", (242, 244, 248, 255), (232, 86, 94, 255), "cross"),
        ("bldg_waterwheel", (156, 112, 68, 255), (218, 174, 108, 255), "wheel"),
        ("bldg_expedition_port", (128, 156, 206, 255), (242, 204, 102, 255), "sail"),
    ]

    for lid, base_col, accent_col, motif in specs:
        im = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        # Isometric base platform
        d.polygon([(8, 42), (32, 30), (56, 42), (32, 54)], fill=(120, 126, 136, 255), outline=(42, 46, 54, 255))
        # Building body
        d.rectangle([16, 20, 48, 42], fill=base_col, outline=(42, 46, 54, 255))
        d.polygon([(13, 22), (32, 10), (51, 22)], fill=accent_col, outline=(42, 46, 54, 255))
        # Distinct motif icon
        if motif == "cross":
            d.rectangle([29, 25, 35, 37], fill=accent_col)
            d.rectangle([26, 28, 38, 34], fill=accent_col)
        elif motif == "wheel":
            d.ellipse([22, 22, 42, 42], outline=(245, 220, 150, 255), width=2)
            d.line([(32, 22), (32, 42)], fill=(245, 220, 150, 255), width=2)
            d.line([(22, 32), (42, 32)], fill=(245, 220, 150, 255), width=2)
        elif motif == "sail":
            d.polygon([(32, 10), (46, 24), (32, 26)], fill=(255, 250, 232, 255), outline=(72, 62, 44, 255))
        elif motif == "steam":
            d.ellipse([23, 27, 41, 38], fill=(255, 166, 110, 255), outline=(90, 50, 30, 255))
        elif motif == "pool":
            d.ellipse([22, 27, 42, 39], fill=(116, 222, 255, 255), outline=(36, 90, 130, 255))
        elif motif == "tank":
            d.ellipse([25, 23, 39, 39], fill=accent_col, outline=(36, 82, 76, 255))
        else:
            d.rectangle([24, 27, 40, 38], fill=accent_col, outline=(46, 54, 42, 255))

        fpath = os.path.join(bldg_dir, f"{lid}.png")
        im.save(fpath, "PNG")
        rel = os.path.relpath(fpath, PROJECT_ROOT).replace("\\", "/")
        params = {"bldg_id": lid, "size": [64, 64]}
        upsert_entry(
            manifest,
            {
                "logical_asset_id": lid,
                "category": "building",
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
                "frame_height": 64,
                "resolution": "64x64",
                "pivot": {"x": 0.5, "y": 0.25},
                "file_path": rel,
                "cost_credits": 0,
                "validation_result": "ok",
                "adoption_status": "provisional_placeholder",
                "is_pixellab_generated": False,
            },
        )


def generate_cargo(manifest: Dict) -> None:
    template = next(a for a in manifest["assets"] if a["logical_asset_id"] == "res_raw_wood")
    for item in ("organic_waste", "compost", "wild_herb", "sea_salt", "gear"):
        lid = "ui_gear" if item == "gear" else "res_" + item
        if any(a["logical_asset_id"] == lid and a["is_pixellab_generated"] for a in manifest["assets"]):
            continue
        img = Image.new("RGBA", (16, 16))
        d = ImageDraw.Draw(img)
        ink = "#352839"
        if item == "gear":
            d.ellipse((2, 2, 13, 13), "#ffeeae", ink)
            for x, y in ((6, 1), (6, 11), (1, 6), (11, 6), (2, 2), (10, 2), (2, 10), (10, 10)):
                d.rectangle((x, y, x + 3, y + 3), "#ffeeae", ink)
            d.ellipse((3, 3, 12, 12), "#ffdd8c")
            d.ellipse((5, 5, 10, 10), (0, 0, 0, 0), ink)
        elif item == "sea_salt":
            d.polygon([(1, 12), (7, 3), (10, 6), (11, 5), (14, 12), (8, 14)], "#ace7f5", ink)
            d.polygon([(4, 10), (7, 5), (9, 7), (6, 10)], "#ffffff")
            d.rectangle((10, 9, 11, 10), "#ffffff")
        elif item == "wild_herb":
            d.line((5, 14, 10, 4), ink, 2)
            d.ellipse((7, 1, 14, 8), "#96ed68", ink)
            d.ellipse((1, 4, 7, 10), "#52c686", ink)
            d.line((7, 9, 12, 4), "#286342")
        else:
            waste = item == "organic_waste"
            d.polygon([(2, 6), (6, 3), (10, 4), (14, 6), (12, 13), (4, 13)],
                      "#77959d" if waste else "#db9349", ink)
            d.ellipse((1, 4, 14, 8), "#77523a", ink)
            d.line((5, 10, 11, 10), "#e3f5ee" if waste else "#ffeaa3")
            if waste:
                d.polygon([(4, 6), (3, 2), (7, 3), (8, 6)], "#ff9454", ink)
                d.rectangle((9, 4, 11, 6), "#efca6b")
            else:
                d.polygon([(7, 6), (3, 1), (7, 2), (8, 4), (12, 1), (12, 4)], "#a3ed56", "#304733")
        valid, reason = validate_frame(img, 16, 16)
        if not valid:
            raise ValueError(reason)
        path = os.path.join(SPRITE_ROOT, "Props", lid + ".png")
        img.save(path)
        params = dict(template["generation_params"], asset_id=lid, tool="local_provisional_placeholder")
        upsert_entry(manifest, dict(template, logical_asset_id=lid, category="props" if item=="gear" else "resource_icon",
                                    file_path=os.path.relpath(path, PROJECT_ROOT).replace(os.sep, "/"),
                                    generator_tool=params["tool"], generation_params=params, params_hash=compute_params_hash(params),
                                    generated_at=datetime.now(timezone.utc).isoformat(), job_id="prop_" + lid,
                                    adoption_status="provisional_placeholder", is_pixellab_generated=False, cost_credits=0))


def main() -> None:
    manifest = load_manifest()
    generate_cargo(manifest)
    generate_waterway_tiles(manifest)
    generate_stage1_fx(manifest)
    generate_decor_sprites(manifest)
    generate_ecosystem_buildings(manifest)
    generate_role_shrimp(manifest)
    save_manifests(manifest)
    items = manifest.get("assets", [])
    pix_cnt = sum(1 for v in items if v.get("is_pixellab_generated"))
    print(f"Stage 1 placeholders registered. Total entries={len(items)}, PixelLab preserved={pix_cnt}")


if __name__ == "__main__":
    main()
