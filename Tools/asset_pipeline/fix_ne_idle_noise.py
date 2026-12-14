"""Safely preserve Phase 1 artifacts and remove 1-2px interior dark-dot noise in NE idle frames."""

from __future__ import annotations

import os
import shutil
import statistics
from PIL import Image, ImageDraw, ImageFont

from import_pixellab import import_shrimp_motion
from manifest_manager import PROJECT_ROOT
from process_phase1_pixellab import IDLE_JOBS, export_grid_gif, get_font

RAW_NE_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "PixelLabRaw", "ebifly", "04_idle", "NE")
PROC_NE_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Processed", "ebifly", "04_idle", "NE")
BACKUP_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Backups", "phase1_snapshot")
PREVIEW_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Previews")


def backup_phase1_snapshot() -> None:
    os.makedirs(BACKUP_DIR, exist_ok=True)
    for rel in [
        os.path.join("ArtSource", "asset_manifest.json"),
        os.path.join("Assets", "Resources", "Data", "asset_manifest.json"),
        os.path.join("ArtSource", "PixelLabRaw", "ebifly", "phase1_generation_log.json"),
    ]:
        src = os.path.join(PROJECT_ROOT, rel)
        if os.path.exists(src):
            dst = os.path.join(BACKUP_DIR, os.path.basename(rel) if "asset_manifest" not in rel else rel.replace(os.sep, "_"))
            shutil.copy2(src, dst)


def is_golden_batter(px_rgba: tuple[int, int, int, int]) -> bool:
    r, g, b, a = px_rgba
    return a > 200 and r > 180 and g > 120 and b < 90


def clean_interior_dark_dots(img: Image.Image) -> tuple[Image.Image, list[tuple[int, int]]]:
    """Replace isolated 1px dark speckles completely surrounded by golden batter in the body interior."""
    w, h = img.size
    src = img.convert("RGBA")
    px = src.load()
    out = src.copy()
    opx = out.load()
    fixed_coords: list[tuple[int, int]] = []

    for y in range(20, min(46, h - 1)):
        for x in range(18, min(44, w - 1)):
            r, g, b, a = px[x, y]
            if a < 200:
                continue
            # Dark speck inside bright batter
            if r < 140 and g < 100 and b < 70:
                neighbors = [px[x + dx, y + dy] for dx in (-1, 0, 1) for dy in (-1, 0, 1) if not (dx == 0 and dy == 0)]
                gold_neighbors = [n for n in neighbors if is_golden_batter(n)]
                if len(gold_neighbors) >= 6:
                    mr = int(statistics.median(n[0] for n in gold_neighbors))
                    mg = int(statistics.median(n[1] for n in gold_neighbors))
                    mb = int(statistics.median(n[2] for n in gold_neighbors))
                    opx[x, y] = (mr, mg, mb, 255)
                    fixed_coords.append((x, y))
    return out, fixed_coords


def main() -> None:
    backup_phase1_snapshot()
    os.makedirs(PROC_NE_DIR, exist_ok=True)
    os.makedirs(PREVIEW_DIR, exist_ok=True)

    raw_paths = [os.path.join(RAW_NE_DIR, f"frame_{i:02d}.png") for i in range(4)]
    proc_paths = []
    before_imgs = []
    after_imgs = []

    for i, rp in enumerate(raw_paths):
        im = Image.open(rp).convert("RGBA")
        before_imgs.append(im)
        cleaned, coords = clean_interior_dark_dots(im)
        after_imgs.append(cleaned)
        pp = os.path.join(PROC_NE_DIR, f"frame_{i:02d}.png")
        cleaned.save(pp, "PNG")
        proc_paths.append(pp)
        print(f"NE Idle frame_{i:02d}: fixed {len(coords)} interior dark dot(s) at {coords}")

    # Before/After comparison image for frames 1 & 2 (6x nearest-neighbor zoom)
    font = get_font(15)
    cw, ch = 260, 290
    cmp_img = Image.new("RGBA", (cw * 4, ch), (34, 46, 58, 255))
    draw = ImageDraw.Draw(cmp_img)
    panels = [
        ("Before F2 (raw)", before_imgs[1]),
        ("After F2 (cleaned)", after_imgs[1]),
        ("Before F3 (raw)", before_imgs[2]),
        ("After F3 (cleaned)", after_imgs[2]),
    ]
    for idx, (label, pim) in enumerate(panels):
        crop = pim.crop((12, 12, 52, 52)).resize((240, 240), Image.Resampling.NEAREST)
        cmp_img.paste(crop, (idx * cw + 10, 36), crop)
        draw.text((idx * cw + 10, 8), label, fill=(240, 244, 248, 255), font=font)
    cmp_out = os.path.join(PREVIEW_DIR, "fix_ne_idle_noise_before_after.png")
    cmp_img.save(cmp_out, "PNG")

    # Re-import cleaned NE idle frames into Unity sprites + regenerate 4-dir idle GIF
    jid, seed, pldir = IDLE_JOBS["NE"]
    import_shrimp_motion(
        species_id="ebifly",
        direction="NE",
        motion="idle",
        frame_paths=proc_paths,
        job_id=jid,
        cost_credits=1.0,
        prototype_rel="ArtSource/Prototypes/ebifly_hires.png",
        frame_size=64,
        generation_params={
            "tool": "animate_image_pixminimax",
            "direction": pldir,
            "view": "low top-down",
            "frame_count": 4,
            "seed": seed,
            "no_background": True,
            "last_frame_pinned": True,
            "local_post_fix": "interior_1px_dark_dot_median_cleanup",
        },
    )

    idle_sheets = {
        d: os.path.join(PROJECT_ROOT, "Assets", "Resources", "Sprites", "PixelLab", "Shrimp", "ebifly", f"ebifly_{d}_idle.png")
        for d in ("SW", "SE", "NW", "NE")
    }
    export_grid_gif(idle_sheets, 4, os.path.join(PREVIEW_DIR, "pixellab_ebifly_idle_4dir.gif"), fps=5)
    print("Saved comparison:", cmp_out)


if __name__ == "__main__":
    main()
