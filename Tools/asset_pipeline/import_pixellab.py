"""Import downloaded PixelLab MCP sprites into the validated project asset pipeline."""

from __future__ import annotations

import argparse
import os
from datetime import datetime, timezone
from typing import List
from PIL import Image

from manifest_manager import (
    PROJECT_ROOT,
    compute_params_hash,
    load_manifest,
    save_manifests,
    upsert_entry,
)
from pixel_processor import (
    align_frames_to_foot_baseline,
    export_animated_gif,
    pack_horizontal_spritesheet,
    validate_frame,
)


def remove_stray_exterior_dust(img: Image.Image, max_component_size: int = 3) -> Image.Image:
    """Remove tiny disconnected 1-3px dust artifacts outside the main sprite silhouette."""
    w, h = img.size
    px = img.load()
    visited = [[False] * w for _ in range(h)]
    components = []
    for y in range(h):
        for x in range(w):
            if px[x, y][3] > 0 and not visited[y][x]:
                stack = [(x, y)]
                visited[y][x] = True
                comp = []
                while stack:
                    cx, cy = stack.pop()
                    comp.append((cx, cy))
                    for dx in (-1, 0, 1):
                        for dy in (-1, 0, 1):
                            if dx == 0 and dy == 0:
                                continue
                            nx, ny = cx + dx, cy + dy
                            if 0 <= nx < w and 0 <= ny < h and not visited[ny][nx] and px[nx, ny][3] > 0:
                                visited[ny][nx] = True
                                stack.append((nx, ny))
                components.append(comp)
    if not components:
        return img
    largest = max(len(c) for c in components)
    out = img.copy()
    opx = out.load()
    for comp in components:
        if len(comp) <= max_component_size and len(comp) < largest // 10:
            for cx, cy in comp:
                opx[cx, cy] = (0, 0, 0, 0)
    return out


def import_shrimp_motion(
    species_id: str,
    direction: str,
    motion: str,
    frame_paths: List[str],
    job_id: str,
    cost_credits: float,
    prototype_rel: str,
    frame_size: int = 64,
    generation_params: dict | None = None,
) -> str:
    frames = [remove_stray_exterior_dust(Image.open(p).convert("RGBA")) for p in frame_paths]
    for idx, fr in enumerate(frames):
        ok, msg = validate_frame(fr, frame_size, frame_size)
        if not ok:
            raise ValueError(f"Frame {idx} invalid ({frame_paths[idx]}): {msg}")

    aligned = align_frames_to_foot_baseline(frames, target_foot_y_from_bottom=7)
    sheet = pack_horizontal_spritesheet(aligned)

    # Preserve existing provisional placeholders under Assets/Resources/Sprites/Shrimp/
    out_dir = os.path.join(
        PROJECT_ROOT, "Assets", "Resources", "Sprites", "PixelLab", "Shrimp", species_id
    )
    os.makedirs(out_dir, exist_ok=True)
    out_path = os.path.join(out_dir, f"{species_id}_{direction}_{motion}.png")
    sheet.save(out_path, "PNG")

    preview_gif = os.path.join(
        PROJECT_ROOT, "ArtSource", "Previews", f"{species_id}_{direction}_{motion}_pixellab.gif"
    )
    export_animated_gif(aligned, preview_gif, fps=7 if motion == "walk" else 4, scale=3)

    manifest = load_manifest()
    lid = f"shrimp_{species_id}_{direction}_{motion}"
    params = generation_params or {
        "species_id": species_id,
        "direction": direction,
        "motion": motion,
        "frames": len(aligned),
        "size": [frame_size, frame_size],
        "source": "pixellab_mcp",
    }
    upsert_entry(
        manifest,
        {
            "logical_asset_id": lid,
            "category": "shrimp",
            "prototype_image": prototype_rel,
            "generator_tool": "pixellab_mcp",
            "generation_params": params,
            "params_hash": compute_params_hash(params),
            "generated_at": datetime.now(timezone.utc).isoformat(),
            "job_id": job_id,
            "direction": direction,
            "motion": motion,
            "frame_count": len(aligned),
            "frame_width": frame_size,
            "frame_height": frame_size,
            "resolution": f"{frame_size}x{frame_size}",
            "pivot": {"x": 0.5, "y": 0.12},
            "file_path": os.path.relpath(out_path, PROJECT_ROOT).replace("\\", "/"),
            "cost_credits": cost_credits,
            "validation_result": "ok",
            "adoption_status": "adopted",
            "is_pixellab_generated": True,
        },
    )
    save_manifests(manifest)
    return out_path


def main() -> None:
    parser = argparse.ArgumentParser(description="Import PixelLab frames into Unity sprite sheets.")
    parser.add_argument("--species", required=True)
    parser.add_argument("--direction", required=True, choices=["SW", "SE", "NW", "NE", "S", "N", "E", "W"])
    parser.add_argument("--motion", required=True)
    parser.add_argument("--job-id", default="manual")
    parser.add_argument("--cost", type=float, default=0.0)
    parser.add_argument("--prototype", default="")
    parser.add_argument("--size", type=int, default=64)
    parser.add_argument("frames", nargs="+")
    args = parser.parse_args()
    out = import_shrimp_motion(
        args.species,
        args.direction,
        args.motion,
        args.frames,
        args.job_id,
        args.cost,
        args.prototype or f"ArtSource/Prototypes/{args.species}.webp",
        args.size,
    )
    print(f"Imported PixelLab sprite sheet: {out}")


if __name__ == "__main__":
    main()
