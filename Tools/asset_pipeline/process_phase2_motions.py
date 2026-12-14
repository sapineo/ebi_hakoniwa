"""Download Phase 2 PixelLab work motions (gather, carry, build), import into Unity manifests, and export GIF/contact previews."""

from __future__ import annotations

import json
import os
from datetime import datetime, timezone
from PIL import Image, ImageDraw

from import_pixellab import import_shrimp_motion
from manifest_manager import PROJECT_ROOT
from process_phase1_pixellab import download_frames, export_grid_gif, get_font

RAW_ROOT = os.path.join(PROJECT_ROOT, "ArtSource", "PixelLabRaw", "ebifly")
PREVIEW_ROOT = os.path.join(PROJECT_ROOT, "ArtSource", "Previews")

MOTION_SPECS = [
    (
        "gather",
        "05_gather",
        4,
        6,
        {
            "SW": ("a8c2cf54-8683-4dfb-be8f-d19ef5a2ecf8", 4101, "south-west"),
            "SE": ("98545266-6d63-44ba-a083-1fdbbc0a4235", 4102, "south-east"),
            "NW": ("84d1e17d-64f0-406d-9e76-ee4283a2fa20", 4103, "north-west"),
            "NE": ("e7284783-3f7e-45cc-aea5-ca5fdcad433c", 4104, "north-east"),
        },
    ),
    (
        "carry",
        "06_carry",
        8,
        8,
        {
            "SW": ("d826f88a-3be8-4d9a-af5c-b5cacae6f243", 4201, "south-west"),
            "SE": ("03313754-6193-4fb3-a924-9f430c53d9a6", 4202, "south-east"),
            "NW": ("3cfb5335-f606-42ae-977a-1ad8a8640106", 4203, "north-west"),
            "NE": ("97ba7e67-4ed6-49e2-adf9-9b2205cbb140", 4204, "north-east"),
        },
    ),
    (
        "build",
        "07_build",
        4,
        6,
        {
            "SW": ("03b611af-dbb3-49f8-9fbc-277026dcd75b", 4301, "south-west"),
            "SE": ("dab8053e-bdb2-4af4-a8ec-4c737b5e39b8", 4302, "south-east"),
            "NW": ("8114260b-7b79-47c0-b6ca-f467655b05f1", 4303, "north-west"),
            "NE": ("fb22741a-45e2-4bb1-b1a3-b27fccd018a2", 4304, "north-east"),
        },
    ),
]


def export_single_sw_gif(sheet_path: str, frame_count: int, out_path: str, fps: int, label: str) -> None:
    font = get_font(15)
    sh = Image.open(sheet_path).convert("RGBA")
    gif_frames = []
    for fi in range(frame_count):
        canvas = Image.new("RGBA", (224, 240), (34, 46, 58, 255))
        draw = ImageDraw.Draw(canvas)
        crop = sh.crop((fi * 64, 0, (fi + 1) * 64, 64)).resize((192, 192), Image.Resampling.NEAREST)
        canvas.paste(crop, (16, 32), crop)
        draw.text((16, 8), f"{label} ({fi+1}/{frame_count})", fill=(240, 244, 248, 255), font=font)
        gif_frames.append(canvas.convert("P", palette=Image.Palette.ADAPTIVE))
    gif_frames[0].save(
        out_path,
        save_all=True,
        append_images=gif_frames[1:],
        duration=max(50, int(1000 / fps)),
        loop=0,
    )


def export_contact_sheet(all_sheets: dict[str, dict[str, str]], out_path: str) -> None:
    font = get_font(15)
    small_font = get_font(13)
    motions = [("gather", 4), ("carry", 8), ("build", 4)]
    dirs = ["SW", "SE", "NW", "NE"]
    cell_w, cell_h = 136, 136
    left_label_w = 140
    top_header_h = 46

    total_w = left_label_w + len(dirs) * cell_w + 16
    total_h = top_header_h + len(motions) * cell_h + 16
    canvas = Image.new("RGBA", (total_w, total_h), (28, 36, 46, 255))
    draw = ImageDraw.Draw(canvas)
    draw.text((14, 10), "PixelLab Work Motions Contact (ebifly - gather / carry / build, middle action frame)", fill=(255, 240, 190, 255), font=font)

    for ci, dkey in enumerate(dirs):
        draw.text((left_label_w + ci * cell_w + 46, 28), dkey, fill=(190, 225, 255, 255), font=small_font)

    for ri, (mot, fcount) in enumerate(motions):
        ry = top_header_h + ri * cell_h
        draw.text((14, ry + 54), f"{mot}\n({fcount} frames)", fill=(235, 242, 248, 255), font=small_font)
        pick_frame = 2 if fcount >= 4 else 0
        for ci, dkey in enumerate(dirs):
            cx = left_label_w + ci * cell_w
            draw.rectangle([cx + 4, ry + 4, cx + cell_w - 4, ry + cell_h - 4], fill=(42, 54, 68, 255), outline=(88, 108, 128, 255))
            sh = Image.open(all_sheets[mot][dkey]).convert("RGBA")
            frame = sh.crop((pick_frame * 64, 0, (pick_frame + 1) * 64, 64)).resize((112, 112), Image.Resampling.NEAREST)
            canvas.paste(frame, (cx + 12, ry + 12), frame)

    canvas.save(out_path)


def main() -> None:
    os.makedirs(PREVIEW_ROOT, exist_ok=True)
    all_sheets: dict[str, dict[str, str]] = {}
    audit_jobs = []

    for mot, folder_name, fcount, fps, jobs in MOTION_SPECS:
        sheets = {}
        for dkey, (job_id, seed, dir_str) in jobs.items():
            raw_dir = os.path.join(RAW_ROOT, folder_name, dkey)
            # animate_image_pixminimax returns fcount + 1 frames (0..fcount); [:fcount] removes duplicate loop end
            raw_all = download_frames(job_id, fcount + 1, raw_dir)
            loop_frames = raw_all[:fcount]
            out_sheet = import_shrimp_motion(
                species_id="ebifly",
                direction=dkey,
                motion=mot,
                frame_paths=loop_frames,
                job_id=job_id,
                cost_credits=1,
                prototype_rel="ArtSource/Prototypes/ebifly_hires.png",
                frame_size=64,
                generation_params={
                    "tool": "animate_image_pixminimax",
                    "direction": dir_str,
                    "view": "low top-down",
                    "frame_count": fcount,
                    "seed": seed,
                    "phase": "phase1_5_2",
                },
            )
            sheets[dkey] = out_sheet
            audit_jobs.append({
                "motion": mot,
                "direction": dkey,
                "job_id": job_id,
                "seed": seed,
                "frame_count": fcount,
                "cost_generations": 1,
                "sheet_path": os.path.relpath(out_sheet, PROJECT_ROOT).replace("\\", "/"),
            })
            print(f"[OK] {mot} {dkey}: {job_id} -> {out_sheet}")

        all_sheets[mot] = sheets
        gif_path = os.path.join(PREVIEW_ROOT, f"pixellab_ebifly_{mot}_4dir.gif")
        export_grid_gif(sheets, fcount, gif_path, fps=fps)
        sw_gif_path = os.path.join(PREVIEW_ROOT, f"ebifly_SW_{mot}_pixellab.gif")
        export_single_sw_gif(sheets["SW"], fcount, sw_gif_path, fps=fps, label=f"ebifly SW {mot}")
        print(f"[GIF] {gif_path} & {sw_gif_path}")

    contact_path = os.path.join(PREVIEW_ROOT, "pixellab_work_motions_contact.png")
    export_contact_sheet(all_sheets, contact_path)
    print(f"[CONTACT] {contact_path}")

    log_path = os.path.join(PROJECT_ROOT, "ArtSource", "PixelLabRaw", "phase2_generation_log.json")
    log_payload = {
        "phase": "1.5-2",
        "updated_at": datetime.now(timezone.utc).isoformat(),
        "total_account_generations": 40,
        "phase1_used": 10,
        "phase2_terrain_used": 5,
        "phase2_buildings_nature_used": 8,
        "phase2_work_motions_used": len(audit_jobs),
        "total_used": 10 + 5 + 8 + len(audit_jobs),
        "generations_remaining": 40 - (10 + 5 + 8 + len(audit_jobs)),
        "credits_spent_usd": 0.0,
        "work_motion_jobs": audit_jobs,
    }
    with open(log_path, "w", encoding="utf-8") as f:
        json.dump(log_payload, f, ensure_ascii=False, indent=2)
    print(f"[LOG] {log_path}")


if __name__ == "__main__":
    main()
