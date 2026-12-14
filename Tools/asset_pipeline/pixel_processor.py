"""Pixel-art validation, foot-pivot alignment, sprite-sheet packing, and preview export."""

from __future__ import annotations

import os
from typing import Dict, List, Tuple
from PIL import Image, ImageDraw


def validate_frame(img: Image.Image, expected_w: int, expected_h: int) -> Tuple[bool, str]:
    if img.mode != "RGBA":
        return False, f"expected RGBA, got {img.mode}"
    if img.size != (expected_w, expected_h):
        return False, f"expected {(expected_w, expected_h)}, got {img.size}"
    alpha = img.getchannel("A")
    bbox = alpha.getbbox()
    if bbox is None:
        return False, "empty transparent image"
    # Verify border transparency for sprite cleanliness when non-tile
    return True, "ok"


def align_frames_to_foot_baseline(
    frames: List[Image.Image], target_foot_y_from_bottom: int = 8
) -> List[Image.Image]:
    """Align animation frames so the lowest opaque pixel rests on a consistent foot baseline."""
    if not frames:
        return frames
    w, h = frames[0].size
    bottoms = []
    for fr in frames:
        bbox = fr.getchannel("A").getbbox()
        if bbox is not None:
            bottoms.append(bbox[3])
    if not bottoms:
        return frames

    target_bottom_y = h - target_foot_y_from_bottom
    ref_bottom = max(bottoms)
    dy_common = target_bottom_y - ref_bottom

    aligned: List[Image.Image] = []
    for fr in frames:
        bbox = fr.getchannel("A").getbbox()
        if bbox is None:
            aligned.append(fr.copy())
            continue
        # Preserve small hop offsets relative to max bottom while anchoring baseline
        canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        canvas.paste(fr, (0, dy_common))
        aligned.append(canvas)
    return aligned


def pack_horizontal_spritesheet(frames: List[Image.Image]) -> Image.Image:
    if not frames:
        raise ValueError("frames cannot be empty")
    w, h = frames[0].size
    sheet = Image.new("RGBA", (w * len(frames), h), (0, 0, 0, 0))
    for i, fr in enumerate(frames):
        sheet.paste(fr, (i * w, 0))
    return sheet


def export_animated_gif(frames: List[Image.Image], out_path: str, fps: int = 6, scale: int = 3) -> None:
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    duration_ms = max(40, int(1000 / max(1, fps)))
    gif_frames = []
    for fr in frames:
        bg = Image.new("RGBA", fr.size, (42, 59, 76, 255))
        bg.alpha_composite(fr)
        up = bg.resize((fr.width * scale, fr.height * scale), Image.Resampling.NEAREST)
        gif_frames.append(up.convert("P", palette=Image.Palette.ADAPTIVE))
    gif_frames[0].save(
        out_path,
        save_all=True,
        append_images=gif_frames[1:],
        duration=duration_ms,
        loop=0,
    )


def export_prototype_comparison(
    prototype_path: str,
    pixel_64: Image.Image,
    pixel_96: Image.Image | None,
    out_path: str,
    label: str,
) -> None:
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    proto = Image.open(prototype_path).convert("RGBA").resize((192, 192), Image.Resampling.LANCZOS)
    p64_up = pixel_64.resize((192, 192), Image.Resampling.NEAREST)
    cols = 3 if pixel_96 is not None else 2
    canvas = Image.new("RGBA", (cols * 208 + 16, 236), (34, 46, 58, 255))
    canvas.paste(proto, (16, 32), proto)
    canvas.paste(p64_up, (224, 32), p64_up)
    if pixel_96 is not None:
        p96_up = pixel_96.resize((192, 192), Image.Resampling.NEAREST)
        canvas.paste(p96_up, (432, 32), p96_up)
    draw = ImageDraw.Draw(canvas)
    draw.text((16, 8), f"{label} Prototype (512px)", fill=(240, 240, 240, 255))
    draw.text((224, 8), "Provisional 64x64 (x3)", fill=(255, 220, 140, 255))
    if pixel_96 is not None:
        draw.text((432, 8), "Provisional 96x96 (x2)", fill=(160, 230, 255, 255))
    canvas.save(out_path, "PNG")
