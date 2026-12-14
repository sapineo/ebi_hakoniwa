"""Download, clean, pivot-align, derive variants, and register PixelLab buildings, nature, and procedural props."""

from __future__ import annotations

import os
import urllib.request
from datetime import datetime, timezone
from PIL import Image, ImageDraw

from import_pixellab import remove_stray_exterior_dust
from manifest_manager import (
    PROJECT_ROOT,
    compute_params_hash,
    load_manifest,
    save_manifests,
    upsert_entry,
)
from process_phase1_pixellab import get_font

RAW_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "PixelLabRaw", "buildings_nature")
PROC_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Processed", "buildings_nature")
OUT_BLDG = os.path.join(PROJECT_ROOT, "Assets", "Resources", "Sprites", "PixelLab", "Buildings")
OUT_NAT = os.path.join(PROJECT_ROOT, "Assets", "Resources", "Sprites", "PixelLab", "Nature")
OUT_PROPS = os.path.join(PROJECT_ROOT, "Assets", "Resources", "Sprites", "Props")
PREVIEW_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Previews")

ITEMS = {
    "bldg_factory": ("5b1b6ee7-3284-43b0-9397-3d1ad0d236e3", "building", (2, 2), 3001),
    "bldg_house": ("5f773187-6b14-4555-a9c1-75b132e01c50", "building", (1, 1), 3002),
    "bldg_warehouse": ("b07285c7-c32b-44b2-8342-85e1a8cb7635", "building", (2, 2), 3003),
    "bldg_lumbermill": ("d344f59f-dae0-4140-b507-b8d903220d8b", "building", (2, 1), 3004),
    "bldg_farm": ("4b4cc7dc-2ea1-4328-b382-6f78ce3b55a5", "building", (2, 2), 3005),
    "bldg_mill": ("23b14642-4704-43b8-bf93-054a69ff56d3", "building", (1, 1), 3006),
    "nat_tree": ("6dbfe08e-1e76-4296-9c83-1fb0dfc5f9e6", "nature", (1, 1), 3007),
    "nat_rock": ("96afb700-fd82-4f30-b6ab-9c86bc2d7385", "nature", (1, 1), 3008),
}


def compute_iso_base_pivot(im: Image.Image, tiles: tuple[int, int]) -> tuple[float, float]:
    """Compute pivot (x, y) in Unity bottom-up UV coordinates centered on the sprite's isometric base."""
    bbox = im.getchannel("A").getbbox()
    if not bbox:
        return 0.5, 0.25
    _, top_y, _, bot_y = bbox
    w, h = im.size
    cx = (bbox[0] + bbox[2]) * 0.5 / w
    # Bottom tip sits at bot_y; base diamond center is ~half of visible footprint height above bot_y
    wt, ht = tiles
    # Estimate footprint diamond height proportionally to visible sprite width
    vis_w = max(24, bbox[2] - bbox[0])
    diamond_half_h = (vis_w * 0.25)  # 2:1 iso -> half-height is 1/4 of diamond width
    center_y_from_top = bot_y - diamond_half_h
    pivot_y_from_bottom = max(0.05, min(0.55, (h - center_y_from_top) / h))
    return round(cx, 4), round(pivot_y_from_bottom, 4)


def register_static(
    manifest: dict,
    lid: str,
    cat: str,
    path: str,
    fw: int,
    fh: int,
    pivot: tuple[float, float],
    job_id: str,
    tool: str,
    is_pixellab: bool,
    cost: float,
) -> None:
    rel = os.path.relpath(path, PROJECT_ROOT).replace("\\", "/")
    params = {"asset_id": lid, "size": [fw, fh], "tool": tool}
    upsert_entry(
        manifest,
        {
            "logical_asset_id": lid,
            "category": cat,
            "prototype_image": None,
            "generator_tool": tool,
            "generation_params": params,
            "params_hash": compute_params_hash(params),
            "generated_at": datetime.now(timezone.utc).isoformat(),
            "job_id": job_id,
            "direction": "iso",
            "motion": "static",
            "frame_count": 1,
            "frame_width": fw,
            "frame_height": fh,
            "resolution": f"{fw}x{fh}",
            "pivot": {"x": pivot[0], "y": pivot[1]},
            "file_path": rel,
            "cost_credits": cost,
            "validation_result": "ok",
            "adoption_status": "adopted" if is_pixellab else "procedural_prop",
            "is_pixellab_generated": is_pixellab,
        },
    )


def build_nature_variants(manifest: dict, tree: Image.Image, rock: Image.Image) -> None:
    # 1. Tree depleted (cut stump): keep bottom trunk portion + draw clean cut wood top
    stump = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    # Copy base grass/roots below y=40
    stump.paste(tree.crop((0, 40, 64, 64)), (0, 40))
    d = ImageDraw.Draw(stump)
    d.ellipse([24, 37, 40, 45], fill=(224, 186, 128, 255), outline=(78, 42, 36, 255))
    d.ellipse([27, 39, 37, 43], fill=(196, 152, 96, 255))
    p = os.path.join(OUT_NAT, "nat_tree_depleted.png")
    stump.save(p, "PNG")
    register_static(manifest, "nat_tree_depleted", "nature", p, 64, 64, (0.5, 0.25), ITEMS["nat_tree"][0], "pixellab_mcp_derived", True, 0.0)

    # 2. Tree sprout (regenerating sapling): scaled 60% crown + small trunk
    sprout = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    mini = tree.resize((40, 40), Image.Resampling.NEAREST)
    sprout.paste(mini, (12, 20), mini)
    p = os.path.join(OUT_NAT, "nat_tree_sprout.png")
    sprout.save(p, "PNG")
    register_static(manifest, "nat_tree_sprout", "nature", p, 64, 64, (0.5, 0.25), ITEMS["nat_tree"][0], "pixellab_mcp_derived", True, 0.0)

    # 3. Bush (canopy crop grounded on grass)
    bush = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    canopy = tree.crop((10, 4, 54, 38)).resize((38, 30), Image.Resampling.NEAREST)
    bush.paste(canopy, (13, 28), canopy)
    p = os.path.join(OUT_NAT, "nat_bush.png")
    bush.save(p, "PNG")
    register_static(manifest, "nat_bush", "nature", p, 64, 64, (0.5, 0.25), ITEMS["nat_tree"][0], "pixellab_mcp_derived", True, 0.0)

    # 4. Rock depleted (rubble base)
    rubble = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    rubble.paste(rock.crop((0, 40, 64, 64)), (0, 40))
    rd = ImageDraw.Draw(rubble)
    rd.ellipse([22, 38, 32, 46], fill=(138, 148, 160, 255), outline=(62, 68, 78, 255))
    rd.ellipse([34, 40, 43, 47], fill=(122, 132, 144, 255), outline=(62, 68, 78, 255))
    p = os.path.join(OUT_NAT, "nat_rock_depleted.png")
    rubble.save(p, "PNG")
    register_static(manifest, "nat_rock_depleted", "nature", p, 64, 64, (0.5, 0.25), ITEMS["nat_rock"][0], "pixellab_mcp_derived", True, 0.0)

    # 5. Rock regenerating
    r_regen = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    mini_r = rock.resize((44, 44), Image.Resampling.NEAREST)
    r_regen.paste(mini_r, (10, 17), mini_r)
    p = os.path.join(OUT_NAT, "nat_rock_regen.png")
    r_regen.save(p, "PNG")
    register_static(manifest, "nat_rock_regen", "nature", p, 64, 64, (0.5, 0.25), ITEMS["nat_rock"][0], "pixellab_mcp_derived", True, 0.0)


def build_procedural_props(manifest: dict) -> None:
    os.makedirs(OUT_PROPS, exist_ok=True)
    ol = (78, 42, 36, 255)

    # 8 Resource 16x16 icons
    def save_icon(lid: str, draw_fn) -> None:
        im = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
        draw_fn(ImageDraw.Draw(im))
        p = os.path.join(OUT_PROPS, f"{lid}.png")
        im.save(p, "PNG")
        register_static(manifest, lid, "resource_icon", p, 16, 16, (0.5, 0.5), f"prop_{lid}", "local_procedural_prop", False, 0.0)

    save_icon("res_raw_wood", lambda d: (
        d.rectangle([2, 6, 13, 12], fill=(156, 98, 54, 255), outline=ol),
        d.ellipse([2, 6, 6, 12], fill=(224, 184, 128, 255), outline=ol),
        d.line([(6, 8), (12, 8)], fill=(116, 68, 36, 255)),
    ))
    save_icon("res_lumber", lambda d: (
        d.rectangle([2, 8, 13, 12], fill=(226, 178, 112, 255), outline=ol),
        d.rectangle([3, 4, 14, 8], fill=(242, 198, 132, 255), outline=ol),
    ))
    save_icon("res_koromo_wheat", lambda d: (
        d.line([(4, 13), (11, 3)], fill=(238, 194, 62, 255), width=2),
        d.ellipse([8, 2, 13, 7], fill=(252, 218, 96, 255), outline=ol),
        d.ellipse([5, 5, 10, 10], fill=(244, 196, 66, 255), outline=ol),
    ))
    save_icon("res_koromo_flour", lambda d: (
        d.polygon([(4, 13), (3, 7), (6, 4), (10, 4), (13, 7), (12, 13)], fill=(255, 244, 206, 255), outline=ol),
        d.line([(5, 6), (11, 6)], fill=(222, 172, 104, 255)),
    ))
    save_icon("res_raw_water", lambda d: (
        d.polygon([(8, 2), (12, 8), (11, 13), (5, 13), (4, 8)], fill=(76, 176, 232, 255), outline=ol),
        d.point((7, 7), fill=(210, 246, 255, 255)),
    ))
    save_icon("res_purupuru_water", lambda d: (
        d.rectangle([4, 5, 11, 13], fill=(136, 234, 252, 255), outline=ol),
        d.rectangle([6, 2, 9, 5], fill=(236, 176, 112, 255), outline=ol),
        d.rectangle([5, 7, 7, 10], fill=(228, 252, 255, 255)),
    ))
    save_icon("res_raw_stone", lambda d: (
        d.polygon([(3, 12), (4, 6), (9, 4), (13, 7), (12, 13)], fill=(146, 156, 168, 255), outline=ol),
        d.polygon([(5, 6), (9, 5), (10, 8), (6, 9)], fill=(184, 194, 206, 255)),
    ))
    save_icon("res_life_crystal", lambda d: (
        d.polygon([(8, 2), (13, 8), (8, 14), (3, 8)], fill=(96, 232, 248, 255), outline=ol),
        d.polygon([(8, 3), (10, 7), (8, 10), (6, 7)], fill=(210, 252, 255, 255)),
    ))

    # 4 Construction stages (64x64)
    def save_stage(lid: str, draw_fn) -> None:
        im = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
        draw_fn(ImageDraw.Draw(im))
        p = os.path.join(OUT_PROPS, f"{lid}.png")
        im.save(p, "PNG")
        register_static(manifest, lid, "construction_stage", p, 64, 64, (0.5, 0.25), f"prop_{lid}", "local_procedural_prop", False, 0.0)

    def draw_plot(d):
        pts = [(32, 32), (60, 46), (32, 60), (4, 46)]
        d.polygon(pts, fill=(196, 164, 112, 75), outline=(255, 224, 120, 255))
        for cx, cy in pts:
            d.rectangle([cx - 2, cy - 6, cx + 2, cy + 1], fill=(166, 114, 64, 255), outline=ol)

    def draw_pile(d):
        draw_plot(d)
        # Stacked lumber + stone pile in center
        d.rectangle([18, 42, 36, 48], fill=(224, 174, 106, 255), outline=ol)
        d.rectangle([20, 37, 34, 42], fill=(238, 192, 124, 255), outline=ol)
        d.ellipse([34, 41, 46, 50], fill=(148, 158, 170, 255), outline=ol)

    def draw_scaffold_low(d):
        draw_pile(d)
        for sx in (18, 32, 46):
            d.rectangle([sx - 1, 24, sx + 1, 48], fill=(176, 126, 72, 255), outline=ol)
        d.rectangle([16, 32, 48, 35], fill=(214, 166, 104, 255), outline=ol)

    def draw_scaffold_mid(d):
        draw_scaffold_low(d)
        d.polygon([(18, 42), (32, 49), (46, 42), (46, 26), (32, 19), (18, 26)], fill=(236, 214, 178, 220), outline=ol)
        d.rectangle([16, 22, 48, 25], fill=(214, 166, 104, 255), outline=ol)

    save_stage("stage_plot_frame", draw_plot)
    save_stage("stage_material_pile", draw_pile)
    save_stage("stage_scaffold_low", draw_scaffold_low)
    save_stage("stage_scaffold_mid", draw_scaffold_mid)

    # 6 Procedural Emotes / FX (16x16)
    save_icon("fx_zzz", lambda d: (
        d.line([(4, 4), (11, 4), (4, 11), (11, 11)], fill=(180, 228, 255, 255), width=2),
    ))
    save_icon("fx_sweat", lambda d: (
        d.polygon([(8, 2), (12, 9), (10, 13), (6, 13), (4, 9)], fill=(120, 220, 255, 255), outline=(44, 92, 146, 255)),
    ))
    save_icon("fx_hungry", lambda d: (
        d.ellipse([1, 1, 14, 12], fill=(255, 250, 236, 255), outline=ol),
        d.ellipse([4, 4, 11, 9], fill=(242, 168, 62, 255)),
    ))
    save_icon("fx_sparkle", lambda d: (
        d.line([(8, 1), (8, 14)], fill=(255, 242, 128, 255), width=2),
        d.line([(1, 8), (14, 8)], fill=(255, 242, 128, 255), width=2),
        d.rectangle([6, 6, 9, 9], fill=(255, 255, 230, 255)),
    ))
    save_icon("fx_heart", lambda d: (
        d.ellipse([2, 3, 8, 9], fill=(252, 104, 136, 255)),
        d.ellipse([7, 3, 13, 9], fill=(252, 104, 136, 255)),
        d.polygon([(2, 7), (13, 7), (8, 13)], fill=(252, 104, 136, 255)),
    ))
    save_icon("fx_bubble", lambda d: (
        d.ellipse([3, 3, 12, 12], fill=(138, 240, 255, 200), outline=(230, 255, 255, 255)),
        d.point((6, 6), fill=(255, 255, 255, 255)),
    ))


def main() -> None:
    os.makedirs(RAW_DIR, exist_ok=True)
    os.makedirs(PROC_DIR, exist_ok=True)
    os.makedirs(OUT_BLDG, exist_ok=True)
    os.makedirs(OUT_NAT, exist_ok=True)
    os.makedirs(PREVIEW_DIR, exist_ok=True)

    manifest = load_manifest()
    downloaded: dict[str, Image.Image] = {}

    for lid, (jid, cat, tiles, seed) in ITEMS.items():
        raw_path = os.path.join(RAW_DIR, f"raw_{lid}.png")
        if not os.path.exists(raw_path):
            urllib.request.urlretrieve(f"https://api.pixellab.ai/mcp/images/{jid}/download", raw_path)
        im = Image.open(raw_path).convert("RGBA")
        cleaned = remove_stray_exterior_dust(im, max_component_size=4)
        cleaned.save(os.path.join(PROC_DIR, f"{lid}.png"), "PNG")

        out_dir = OUT_BLDG if cat == "building" else OUT_NAT
        out_path = os.path.join(out_dir, f"{lid}.png")
        cleaned.save(out_path, "PNG")
        downloaded[lid] = cleaned

        pivot = compute_iso_base_pivot(cleaned, tiles)
        register_static(manifest, lid, cat, out_path, cleaned.width, cleaned.height, pivot, jid, "pixellab_mcp", True, 1.0)
        print(f"Processed {lid}: size={cleaned.size}, pivot={pivot}")

    build_nature_variants(manifest, downloaded["nat_tree"], downloaded["nat_rock"])
    build_procedural_props(manifest)
    save_manifests(manifest)

    # Catalog preview PNG
    font = get_font(14)
    cat_img = Image.new("RGBA", (920, 380), (34, 46, 58, 255))
    draw = ImageDraw.Draw(cat_img)
    order = ["bldg_factory", "bldg_house", "bldg_warehouse", "bldg_lumbermill", "bldg_farm", "bldg_mill", "nat_tree", "nat_rock"]
    for idx, lid in enumerate(order):
        col = idx % 4
        row = idx // 4
        ox = col * 226 + 16
        oy = row * 184 + 30
        im = downloaded[lid]
        scale = min(140 / im.width, 130 / im.height)
        nw, nh = int(im.width * scale), int(im.height * scale)
        up = im.resize((nw, nh), Image.Resampling.NEAREST)
        cat_img.paste(up, (ox + (160 - nw) // 2, oy + (135 - nh)), up)
        draw.text((ox, oy - 22), f"{lid} ({im.width}x{im.height})", fill=(240, 244, 248, 255), font=font)

    out_cat = os.path.join(PREVIEW_DIR, "pixellab_buildings_and_nature_catalog.png")
    cat_img.save(out_cat, "PNG")
    print("Saved catalog:", out_cat)


if __name__ == "__main__":
    main()
