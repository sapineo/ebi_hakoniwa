"""Download Phase 1 PixelLab animations, import into Unity manifest (keeping placeholders), and export comparison previews."""

from __future__ import annotations

import json
import os
import urllib.request
from datetime import datetime, timezone
from PIL import Image, ImageDraw, ImageFont

from import_pixellab import import_shrimp_motion
from manifest_manager import PROJECT_ROOT

RAW_ROOT = os.path.join(PROJECT_ROOT, "ArtSource", "PixelLabRaw", "ebifly")
PREVIEW_ROOT = os.path.join(PROJECT_ROOT, "ArtSource", "Previews")

WALK_JOBS = {
    "SW": ("3868b139-c208-4d3c-a6d9-39714b60a1f1", 1101, "south-west"),
    "SE": ("8318f3cb-b832-47cc-8e0a-76c9acc7495e", 1102, "south-east"),
    "NW": ("3ed32969-c7cd-47c4-b7dc-3a2b62428132", 1103, "north-west"),
    "NE": ("995ca157-b9d7-4caa-a3a3-7da21b711ea7", 1104, "north-east"),
}

IDLE_JOBS = {
    "SW": ("6c9e8b5e-966b-4abc-8385-725472078c72", 1201, "south-west"),
    "SE": ("9b7b482f-287e-4054-914c-527dba648d1c", 1202, "south-east"),
    "NW": ("559d0569-b0db-42d7-8275-f7b7da8af047", 1203, "north-west"),
    "NE": ("79ef8d44-b765-47b8-800f-5084014cd98c", 1204, "north-east"),
}


def get_font(size: int = 16):
    for p in [
        r"C:\Windows\Fonts\meiryo.ttc",
        r"C:\Windows\Fonts\YuGothM.ttc",
        r"C:\Windows\Fonts\msgothic.ttc",
        r"C:\Windows\Fonts\arial.ttf",
    ]:
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, size)
            except Exception:
                pass
    return ImageFont.load_default()


def download_frames(job_id: str, count: int, out_dir: str) -> list[str]:
    os.makedirs(out_dir, exist_ok=True)
    paths = []
    for i in range(count):
        p = os.path.join(out_dir, f"frame_{i:02d}.png")
        if not os.path.exists(p):
            url = f"https://api.pixellab.ai/mcp/images/{job_id}/download?index={i}"
            urllib.request.urlretrieve(url, p)
        paths.append(p)
    return paths


def export_grid_gif(sheet_paths: dict[str, str], frame_count: int, out_path: str, fps: int) -> None:
    font = get_font(15)
    dirs = [("SW", 0, 0), ("SE", 1, 0), ("NW", 0, 1), ("NE", 1, 1)]
    sheets = {k: Image.open(v).convert("RGBA") for k, v in sheet_paths.items()}
    cell_w, cell_h = 208, 224
    gif_frames = []
    for fi in range(frame_count):
        canvas = Image.new("RGBA", (cell_w * 2, cell_h * 2), (34, 46, 58, 255))
        draw = ImageDraw.Draw(canvas)
        for dkey, gx, gy in dirs:
            sh = sheets[dkey]
            crop = sh.crop((fi * 64, 0, (fi + 1) * 64, 64))
            up = crop.resize((192, 192), Image.Resampling.NEAREST)
            ox = gx * cell_w + 8
            oy = gy * cell_h + 26
            canvas.paste(up, (ox, oy), up)
            draw.text((ox, gy * cell_h + 4), f"{dkey} (Frame {fi+1}/{frame_count})", fill=(240, 244, 248, 255), font=font)
        gif_frames.append(canvas.convert("P", palette=Image.Palette.ADAPTIVE))
    gif_frames[0].save(
        out_path,
        save_all=True,
        append_images=gif_frames[1:],
        duration=max(50, int(1000 / fps)),
        loop=0,
    )


def main() -> None:
    font = get_font(15)
    walk_sheets = {}
    idle_sheets = {}

    for dkey, (jid, seed, pldir) in WALK_JOBS.items():
        all_frames = download_frames(jid, 9, os.path.join(RAW_ROOT, "03_walk", dkey))
        # Use frames 0..7 (8 frames) since frame 8 returns to last_frame_url == frame 0
        out_sheet = import_shrimp_motion(
            species_id="ebifly",
            direction=dkey,
            motion="walk",
            frame_paths=all_frames[:8],
            job_id=jid,
            cost_credits=1.0,
            prototype_rel="ArtSource/Prototypes/ebifly_hires.png",
            frame_size=64,
            generation_params={
                "tool": "animate_image_pixminimax",
                "direction": pldir,
                "view": "low top-down",
                "frame_count": 8,
                "seed": seed,
                "no_background": True,
                "last_frame_pinned": True,
            },
        )
        walk_sheets[dkey] = out_sheet

    for dkey, (jid, seed, pldir) in IDLE_JOBS.items():
        all_frames = download_frames(jid, 5, os.path.join(RAW_ROOT, "04_idle", dkey))
        # Use frames 0..3 (4 frames) since frame 4 returns to last_frame_url == frame 0
        out_sheet = import_shrimp_motion(
            species_id="ebifly",
            direction=dkey,
            motion="idle",
            frame_paths=all_frames[:4],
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
            },
        )
        idle_sheets[dkey] = out_sheet

    # 1. Prototype vs PixelLab 64x64 vs Provisional Placeholder 64x64 comparison
    proto = Image.open(os.path.join(PROJECT_ROOT, "ArtSource", "Prototypes", "ebifly_hires.png")).convert("RGBA").resize((192, 192), Image.Resampling.LANCZOS)
    pl_clean = Image.open(os.path.join(RAW_ROOT, "01_pixelart_64_clean.png")).convert("RGBA").resize((192, 192), Image.Resampling.NEAREST)
    ph_sheet = Image.open(os.path.join(PROJECT_ROOT, "Assets", "Resources", "Sprites", "Shrimp", "ebifly", "ebifly_SW_idle.png")).convert("RGBA")
    ph_64 = ph_sheet.crop((0, 0, 64, 64)).resize((192, 192), Image.Resampling.NEAREST)

    cmp_img = Image.new("RGBA", (660, 240), (34, 46, 58, 255))
    draw = ImageDraw.Draw(cmp_img)
    cmp_img.paste(proto, (16, 36), proto)
    cmp_img.paste(pl_clean, (232, 36), pl_clean)
    cmp_img.paste(ph_64, (448, 36), ph_64)
    draw.text((16, 10), "Prototype (1128px)", fill=(240, 240, 240, 255), font=font)
    draw.text((232, 10), "PixelLab 64x64 (x3)", fill=(150, 240, 180, 255), font=font)
    draw.text((448, 10), "Placeholder 64x64 (x3)", fill=(255, 210, 130, 255), font=font)
    cmp_img.save(os.path.join(PREVIEW_ROOT, "pixellab_ebifly_prototype_vs_pixel.png"), "PNG")

    # 2. Clean 4-direction comparison PNG (re-rendered with TrueType font)
    dir_img = Image.new("RGBA", (4 * 208 + 16, 236), (34, 46, 58, 255))
    ddraw = ImageDraw.Draw(dir_img)
    dir_labels = {"SW": "SW (左下)", "SE": "SE (右下)", "NW": "NW (左上)", "NE": "NE (右上)"}
    for i, dkey in enumerate(["SW", "SE", "NW", "NE"]):
        im = Image.open(os.path.join(RAW_ROOT, "02_directions", f"{dkey}.png")).convert("RGBA").resize((192, 192), Image.Resampling.NEAREST)
        dir_img.paste(im, (i * 208 + 16, 34), im)
        ddraw.text((i * 208 + 16, 8), dir_labels[dkey], fill=(240, 240, 240, 255), font=font)
    dir_img.save(os.path.join(PREVIEW_ROOT, "pixellab_ebifly_4dir.png"), "PNG")

    # 3. 2x2 4-direction Walk & Idle GIFs
    export_grid_gif(walk_sheets, 8, os.path.join(PREVIEW_ROOT, "pixellab_ebifly_walk_4dir.gif"), fps=8)
    export_grid_gif(idle_sheets, 4, os.path.join(PREVIEW_ROOT, "pixellab_ebifly_idle_4dir.gif"), fps=5)

    # 4. Complete Phase 1 generation audit log
    audit = {
        "recorded_at_utc": datetime.now(timezone.utc).isoformat(),
        "species_id": "ebifly",
        "prototype_source": "ArtSource/Prototypes/ebifly_hires.png",
        "subscription_plan": "trial",
        "balance_before": 40,
        "balance_after": 30,
        "total_generations_used": 10,
        "total_paid_credits_used": 0.0,
        "stages": [
            {
                "stage": "01_pixelart_conversion",
                "tool": "image_to_pixelart",
                "job_id": "1009547a-f373-4fbc-b5c7-4c2d8aa36f97",
                "params": {"faithful": True, "init_image_strength": 200, "output_width": 64, "output_height": 64, "seed": 1001},
                "generations_charged": 1,
                "post_process": "corner flood-fill background transparency -> 01_pixelart_64_clean.png"
            },
            {
                "stage": "02_four_directions_rotation",
                "tool": "rotate_image",
                "job_id": "24db7a46-bd23-4065-b1b1-a3b4999bc4cc",
                "params": {"direction": "south-west", "no_background": True, "seed": 1002},
                "generations_charged": 1,
                "extracted_directions": {"SW": "index 0", "SE": "index 2", "NE": "index 4", "NW": "index 6"}
            },
            {
                "stage": "03_walk_4dir",
                "tool": "animate_image_pixminimax",
                "generations_charged": 4,
                "jobs": {k: {"job_id": v[0], "seed": v[1], "direction": v[2], "frame_count": 8} for k, v in WALK_JOBS.items()}
            },
            {
                "stage": "04_idle_4dir",
                "tool": "animate_image_pixminimax",
                "generations_charged": 4,
                "jobs": {k: {"job_id": v[0], "seed": v[1], "direction": v[2], "frame_count": 4} for k, v in IDLE_JOBS.items()}
            },
        ],
    }
    with open(os.path.join(RAW_ROOT, "phase1_generation_log.json"), "w", encoding="utf-8") as f:
        json.dump(audit, f, ensure_ascii=False, indent=2)

    print("Phase 1 PixelLab import and preview export completed cleanly.")


if __name__ == "__main__":
    main()
