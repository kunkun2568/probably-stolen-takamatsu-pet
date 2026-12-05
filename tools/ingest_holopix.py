"""Cut the holopix eight-direction sheet and walk video into per-direction game sources.

Matting is tools/matte.py: exact arithmetic on the inked lines, no model, no GPU, about 0.4 s a frame.

    python tools/ingest_holopix.py

Outputs:
    docs/美术/八方向帧/{dir}.png          standing figure, transparent, auto-cropped
    docs/美术/走路帧8/{dir}/f-###.png     per-frame auto-cropped figure, transparent
The down-right direction is missing from the source and is mirrored from down-left.

Set `PS_HOLOPIX_SCRATCH` to the folder holding the raw holopix output and `FFMPEG` to your
ffmpeg executable if they are not on PATH.
"""
import json
import os
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

sys.path.insert(0, str(Path(__file__).resolve().parent))

from matte import figures, matte_rgba

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / "docs" / "美术"
SCRATCH = Path(os.environ.get("PS_HOLOPIX_SCRATCH", str(ROOT / "scratch" / "raw8")))
FFMPEG = Path(os.environ.get("FFMPEG", "ffmpeg"))
DIRS = ["downleft", "down", "upright", "left", "right", "upleft", "up", "downright"]
SHEET_DIRS = DIRS[:-1]
# expected figure centres in video coordinates (the standing sheet is the same layout at 2x)
CENTRES = {"downleft": (206, 198), "down": (591, 192), "upright": (968, 197),
           "left": (392, 457), "right": (786, 457), "upleft": (210, 710), "up": (591, 713)}


def left_over_white(rgba):
    """Count opaque near-white pixels that touch the transparent exterior.

    An eye glint or the white of the eye never does; a patch of background the matte kept would.
    """
    alpha = rgba[..., 3]
    low = rgba[..., :3].min(axis=2).astype(int)
    chroma = rgba[..., :3].max(axis=2).astype(int) - low
    near_clear = ndimage.binary_dilation(alpha == 0, iterations=3)
    return int(((alpha == 255) & (low >= 236) & (chroma < 12) & near_clear).sum())


def main():
    sheet = Image.open(ART / "八方向站立.png").convert("RGB")
    scale = sheet.width / 1184.0
    rgba = matte_rgba(sheet)
    crops, count = figures(rgba, {d: (x * scale, y * scale) for d, (x, y) in CENTRES.items()})
    if count != 7 or set(crops) != set(SHEET_DIRS):
        raise RuntimeError(f"standing sheet gave {count} figures {sorted(crops)}, expected {SHEET_DIRS}")
    stand_dir = ART / "八方向帧"
    stand_dir.mkdir(parents=True, exist_ok=True)
    for direction, crop in crops.items():
        Image.fromarray(crop, "RGBA").save(stand_dir / f"{direction}.png")
    print(f"standing: {count} directions, white left inside: {left_over_white(rgba)} px")

    SCRATCH.mkdir(parents=True, exist_ok=True)
    subprocess.run([str(FFMPEG), "-v", "error", "-y", "-i", str(ART / "八方向走路.mp4"),
                    str(SCRATCH / "f-%03d.png")], check=True)
    frames = sorted(SCRATCH.glob("f-*.png"))
    walk = ART / "走路帧8"
    bad, white = [], 0
    for path in frames:
        rgba = matte_rgba(Image.open(path).convert("RGB"))
        crops, count = figures(rgba, CENTRES)
        if count != 7 or set(crops) != set(SHEET_DIRS):
            bad.append((path.name, count, sorted(crops)))
        for direction, crop in crops.items():
            (walk / direction).mkdir(parents=True, exist_ok=True)
            Image.fromarray(crop, "RGBA").save(walk / direction / path.name)
        white += left_over_white(rgba)
    mirror = walk / "downright"
    mirror.mkdir(parents=True, exist_ok=True)
    for path in sorted((walk / "downleft").glob("f-*.png")):
        Image.open(path).transpose(Image.Transpose.FLIP_LEFT_RIGHT).save(mirror / path.name)
    print(f"walk: {len(frames)} frames x {len(DIRS)} directions, frames not giving 7 figures: {bad}, "
          f"white left inside: {white} px")
    (walk / "meta.json").write_text(json.dumps(
        {"fps": 24, "frames": len(frames), "dirs": DIRS, "crop": "per-frame auto bbox", "matte": "tools/matte.py"},
        ensure_ascii=False, indent=2), encoding="utf-8")
    if bad:
        raise RuntimeError(f"{len(bad)} frames did not give exactly one figure per direction")


if __name__ == "__main__":
    main()
