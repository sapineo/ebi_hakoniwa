"""Assemble unity_shrimp_birth.gif and gameplay_demo_loop.gif from captured showcase frames."""

from __future__ import annotations

import glob
import os
from PIL import Image, ImageDraw

from manifest_manager import PROJECT_ROOT
from process_phase1_pixellab import get_font

PREVIEW_DIR = os.path.join(PROJECT_ROOT, "ArtSource", "Previews")
SHOWCASE_DIR = os.path.join(PREVIEW_DIR, "showcase")


def assemble_gif(frame_glob: str, out_path: str, fps: int, label_prefix: str | None = None, scale: float = 0.65) -> int:
    files = sorted(glob.glob(frame_glob))
    if not files:
        print(f"[SKIP] No frames found for {frame_glob}")
        return 0

    font = get_font(16)
    gif_frames = []
    for idx, fpath in enumerate(files):
        im = Image.open(fpath).convert("RGBA")
        if scale != 1.0:
            im = im.resize((max(1, int(im.width * scale)), max(1, int(im.height * scale))), Image.Resampling.BILINEAR)
        if label_prefix:
            draw = ImageDraw.Draw(im)
            txt = f"{label_prefix} ({idx+1}/{len(files)})"
            draw.rectangle([10, im.height - 34, 310, im.height - 8], fill=(16, 22, 30, 200))
            draw.text((16, im.height - 30), txt, fill=(255, 240, 180, 255), font=font)
        gif_frames.append(im.convert("P", palette=Image.Palette.ADAPTIVE))

    gif_frames[0].save(
        out_path,
        save_all=True,
        append_images=gif_frames[1:],
        duration=max(50, int(1000 / fps)),
        loop=0,
    )
    print(f"[GIF] {out_path} ({len(gif_frames)} frames @ {fps} fps)")
    return len(gif_frames)


def main() -> None:
    assemble_gif(
        os.path.join(SHOWCASE_DIR, "birth_frames", "birth_*.png"),
        os.path.join(PREVIEW_DIR, "unity_shrimp_birth.gif"),
        fps=8,
        label_prefix="えび生産工場：生産完了〜誕生",
        scale=0.65,
    )
    assemble_gif(
        os.path.join(SHOWCASE_DIR, "demo_frames", "demo_*.png"),
        os.path.join(PREVIEW_DIR, "gameplay_demo_loop.gif"),
        fps=8,
        label_prefix="えび箱庭：自律生活デモ",
        scale=0.65,
    )


if __name__ == "__main__":
    main()
