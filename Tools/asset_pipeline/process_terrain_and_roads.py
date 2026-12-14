"""Process PixelLab 64x64 isometric thin tiles into seamless 64x32 diamonds and 16 auto-connected road variants."""

from __future__ import annotations

import os
from datetime import datetime, timezone
from PIL import Image, ImageDraw

from manifest_manager import (
    PROJECT_ROOT,
    compute_params_hash,
    load_manifest,
    save_manifests,
    upsert_entry,
)
from process_phase1_pixellab import get_font

RAW_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "PixelLabRaw", "terrain")
PROC_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Processed", "terrain")
OUT_DIR = os.path.join(PROJECT_ROOT, "Assets", "Resources", "Sprites", "PixelLab", "Terrain")
PREVIEW_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Previews")

TILE_JOBS = {
    "tile_grass": ("02302a93-a0f6-4f7a-be35-8d80defe2597", 2001),
    "tile_dirt": ("d8d4578e-9942-40fa-9eaa-74a84fc92436", 2002),
    "tile_road": ("051d561d-c2bb-48b8-91c3-ee01a320ce32", 2003),
    "tile_water": ("e473c805-455f-437a-afd9-b5d8ca4379cb", 2004),
    "tile_rock": ("fd5b0f08-e1da-4755-a93b-4e229bb58273", 2005),
}


def in_iso_diamond(x: int, y: int) -> bool:
    dx = abs(x - 31.5) / 32.0
    dy = abs(y - 15.5) / 16.0
    return (dx + dy) <= 1.02


def extract_64x32_top_diamond(raw_img: Image.Image) -> Image.Image:
    """Extract the top isometric diamond face from a PixelLab 64x64 thin tile and fill diamond boundary cleanly."""
    im = raw_img.convert("RGBA")
    px = im.load()
    # Detect top row of diamond near center x=26..38
    top_y = 23
    for y in range(im.height):
        if any(px[x, y][3] > 180 for x in range(26, 38)):
            top_y = y
            break

    # Crop top 32 rows containing the upper diamond surface
    # Sample inward slightly at bottom edge so side-wall shading doesn't bleed into top face
    out = Image.new("RGBA", (64, 32), (0, 0, 0, 0))
    opx = out.load()

    # Collect median interior color as safe fallback for boundary pixels
    interior = []
    for y in range(10, 22):
        for x in range(24, 40):
            sy = min(im.height - 1, top_y + y)
            if px[x, sy][3] > 200:
                interior.append(px[x, sy])
    fallback = interior[len(interior) // 2] if interior else (140, 190, 95, 255)

    for y in range(32):
        for x in range(64):
            if not in_iso_diamond(x, y):
                continue
            # Pull sampling slightly inward near lower edges to avoid picking vertical side-wall rim
            sy = top_y + y
            if y > 16:
                sy -= 1
            if 0 <= sy < im.height and px[x, sy][3] > 180:
                opx[x, y] = (px[x, sy][0], px[x, sy][1], px[x, sy][2], 255)
            else:
                # Search nearby valid pixel inside diamond
                found = None
                for rad in range(1, 5):
                    for oy in (-rad, 0, rad):
                        for ox in (-rad, 0, rad):
                            nx = min(63, max(0, x + ox))
                            ny = min(im.height - 1, max(0, sy + oy))
                            if px[nx, ny][3] > 200:
                                found = (px[nx, ny][0], px[nx, ny][1], px[nx, ny][2], 255)
                                break
                        if found:
                            break
                    if found:
                        break
                opx[x, y] = found if found else fallback

    return out


def make_forest_floor_from_grass(grass: Image.Image) -> Image.Image:
    """Derive a slightly richer shaded forest-floor diamond from PixelLab grass (0 extra generations)."""
    out = grass.copy()
    px = out.load()
    for y in range(32):
        for x in range(64):
            r, g, b, a = px[x, y]
            if a > 0:
                px[x, y] = (max(0, int(r * 0.84)), max(0, int(g * 0.88)), max(0, int(b * 0.82)), a)
    return out


def build_road_mask_variant(grass: Image.Image, road: Image.Image, mask: int) -> Image.Image:
    """Synthesize a 64x32 road tile for 4-neighbor bitmask (1=NE, 2=SE, 4=SW, 8=NW)."""
    out = grass.copy()
    opx = out.load()
    rpx = road.load()

    def is_road_uv(u: float, v: float) -> bool:
        half = 0.25
        # Central rounded hub
        if abs(u - 0.5) <= half and abs(v - 0.5) <= half:
            return True
        if (mask & 1) and v <= 0.5 and abs(u - 0.5) <= half:  # NE (-Y)
            return True
        if (mask & 2) and u >= 0.5 and abs(v - 0.5) <= half:  # SE (+X)
            return True
        if (mask & 4) and v >= 0.5 and abs(u - 0.5) <= half:  # SW (+Y)
            return True
        if (mask & 8) and u <= 0.5 and abs(v - 0.5) <= half:  # NW (-X)
            return True
        return False

    road_grid = [[False] * 64 for _ in range(32)]
    for y in range(32):
        for x in range(64):
            if not in_iso_diamond(x, y):
                continue
            dx = (x - 31.5) / 31.5
            dy = (y - 15.5) / 15.5
            u = 0.5 + 0.5 * (dx + dy)
            v = 0.5 + 0.5 * (dy - dx)
            if is_road_uv(u, v):
                road_grid[y][x] = True

    for y in range(32):
        for x in range(64):
            if not in_iso_diamond(x, y):
                continue
            if road_grid[y][x]:
                opx[x, y] = rpx[x, y]
            else:
                # Subtle warm edge shadow next to stone path for crisp readability
                adj_road = any(
                    0 <= x + ox < 64 and 0 <= y + oy < 32 and road_grid[y + oy][x + ox]
                    for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1))
                )
                if adj_road:
                    r, g, b, a = opx[x, y]
                    opx[x, y] = (max(0, int(r * 0.82)), max(0, int(g * 0.80)), max(0, int(b * 0.72)), a)
    return out


def register_tile(manifest: dict, lid: str, path: str, job_id: str, seed: int, derived_from: str | None = None) -> None:
    rel = os.path.relpath(path, PROJECT_ROOT).replace("\\", "/")
    params = {"tile_id": lid, "size": [64, 32], "seed": seed, "derived_from": derived_from}
    upsert_entry(
        manifest,
        {
            "logical_asset_id": lid,
            "category": "terrain",
            "prototype_image": None,
            "generator_tool": "pixellab_mcp" if derived_from is None else "pixellab_mcp_derived",
            "generation_params": params,
            "params_hash": compute_params_hash(params),
            "generated_at": datetime.now(timezone.utc).isoformat(),
            "job_id": job_id,
            "direction": "iso",
            "motion": "static",
            "frame_count": 1,
            "frame_width": 64,
            "frame_height": 32,
            "resolution": "64x32",
            "pivot": {"x": 0.5, "y": 0.5},
            "file_path": rel,
            "cost_credits": 1.0 if derived_from is None else 0.0,
            "validation_result": "ok",
            "adoption_status": "adopted",
            "is_pixellab_generated": True,
        },
    )


def main() -> None:
    os.makedirs(PROC_DIR, exist_ok=True)
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(PREVIEW_DIR, exist_ok=True)

    manifest = load_manifest()
    processed_tiles: dict[str, Image.Image] = {}

    # 1. Process 5 PixelLab tiles
    for tid, (jid, seed) in TILE_JOBS.items():
        raw = Image.open(os.path.join(RAW_DIR, f"raw_{tid}.png")).convert("RGBA")
        diamond = extract_64x32_top_diamond(raw)
        diamond.save(os.path.join(PROC_DIR, f"{tid}.png"), "PNG")
        out_path = os.path.join(OUT_DIR, f"{tid}.png")
        diamond.save(out_path, "PNG")
        processed_tiles[tid] = diamond
        register_tile(manifest, tid, out_path, jid, seed)

    # 2. Derive forest floor from grass
    forest = make_forest_floor_from_grass(processed_tiles["tile_grass"])
    forest.save(os.path.join(PROC_DIR, "tile_forest.png"), "PNG")
    forest_out = os.path.join(OUT_DIR, "tile_forest.png")
    forest.save(forest_out, "PNG")
    processed_tiles["tile_forest"] = forest
    register_tile(manifest, "tile_forest", forest_out, TILE_JOBS["tile_grass"][0], 2001, derived_from="tile_grass")

    # 3. Synthesize 16 auto-connected road tiles from PixelLab road + grass
    for mask in range(16):
        variant = build_road_mask_variant(processed_tiles["tile_grass"], processed_tiles["tile_road"], mask)
        lid = f"tile_road_mask_{mask:02d}"
        variant.save(os.path.join(PROC_DIR, f"{lid}.png"), "PNG")
        v_out = os.path.join(OUT_DIR, f"{lid}.png")
        variant.save(v_out, "PNG")
        register_tile(manifest, lid, v_out, TILE_JOBS["tile_road"][0], 2003, derived_from="tile_road+tile_grass")

    save_manifests(manifest)

    # 4. Export visual catalog + tiled road auto-connection preview
    font = get_font(14)
    cat = Image.new("RGBA", (860, 420), (34, 46, 58, 255))
    draw = ImageDraw.Draw(cat)
    base_list = ["tile_grass", "tile_dirt", "tile_road", "tile_water", "tile_rock", "tile_forest"]
    for i, tid in enumerate(base_list):
        im = processed_tiles[tid].resize((128, 64), Image.Resampling.NEAREST)
        x0 = 16 + i * 138
        cat.paste(im, (x0, 34), im)
        draw.text((x0, 10), tid, fill=(240, 244, 248, 255), font=font)

    # Render a 5x5 mini isometric grid preview demonstrating seamless tiling + road crossroads & corner
    draw.text((16, 118), "Seamless Tiling + Auto-Connected Road Preview (5x5)", fill=(160, 235, 190, 255), font=font)
    grid_types = [
        ["G", "G", "R", "G", "D"],
        ["G", "R", "R", "R", "D"],
        ["G", "R", "G", "R", "W"],
        ["F", "R", "R", "R", "W"],
        ["F", "F", "K", "K", "W"],
    ]
    ox, oy = 380, 155
    for gy in range(5):
        for gx in range(5):
            code = grid_types[gy][gx]
            if code == "R":
                m = 0
                if gy > 0 and grid_types[gy - 1][gx] == "R": m |= 1
                if gx < 4 and grid_types[gy][gx + 1] == "R": m |= 2
                if gy < 4 and grid_types[gy + 1][gx] == "R": m |= 4
                if gx > 0 and grid_types[gy][gx - 1] == "R": m |= 8
                tile_im = Image.open(os.path.join(OUT_DIR, f"tile_road_mask_{m:02d}.png")).convert("RGBA")
            elif code == "D":
                tile_im = processed_tiles["tile_dirt"]
            elif code == "W":
                tile_im = processed_tiles["tile_water"]
            elif code == "K":
                tile_im = processed_tiles["tile_rock"]
            elif code == "F":
                tile_im = processed_tiles["tile_forest"]
            else:
                tile_im = processed_tiles["tile_grass"]
            px = ox + (gx - gy) * 32
            py = oy + (gx + gy) * 16
            cat.paste(tile_im, (px, py), tile_im)

    cat_out = os.path.join(PREVIEW_DIR, "pixellab_terrain_catalog.png")
    cat.save(cat_out, "PNG")
    print("Saved terrain & auto-road catalog:", cat_out)


if __name__ == "__main__":
    main()
