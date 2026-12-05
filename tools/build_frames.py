"""Build every in-game sprite from the holopix eight-direction master art.

Style source of truth is docs/美术/八方向站立.png + 八方向走路.mp4 (cut by ingest_holopix.py
into 八方向帧/ and 走路帧8/). Discrete poses (sleep/drag/talk/cheer) are regenerated locally
from the same front figure so the whole pack shares one style. Matting is tools/matte.py.

    python tools/build_frames.py

Every figure is scaled by the width of its hair, the one feature all drawings share, so the
penguin keeps one size when frames swap. Outputs go to assets/Textures/Items; review sheets
go back into docs/美术 as 预览-*.
"""
import math
import random
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))

from matte import cutout

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / "docs" / "美术"
OUT = ROOT / "assets" / "Textures" / "Items"
POSES = ART / "姿势"

FRAME = 256    # render supersampled; the game shows it at 160px, so two downscales, no blur
HEAD = 92      # hair width inside a rendered frame, px
GROUND = 244   # line the feet rest on; leaves margin for swinging limbs
WALK_FRAMES = 12
DIRS = ["down", "up", "left", "right", "downleft", "upleft", "upright", "downright"]

TEAL = (44, 74, 84, 255)
FLOOR = (40, 34, 50, 255)      # floor under the nest item, opaque so its cells stay clickable
STRAW = (146, 106, 62, 255)
STRAW_LIGHT = (211, 163, 92, 255)
STRAW_MID = (170, 122, 60, 255)
STRAW_DARK = (110, 78, 40, 255)
HOLLOW = (58, 38, 18, 255)
CARD = (31, 41, 49, 255)
GHOST = (168, 182, 200, 150)
ZZZ = (170, 215, 235, 230)
PREVIEW_BG = (38, 32, 44, 255)


def hair_box(figure):
    """(left, top, width, height) of the hair, found as the largest grey-brown blob."""
    from scipy import ndimage

    data = np.asarray(figure)
    r, g, b = (data[..., i].astype(int) for i in range(3))
    hair = (data[..., 3] > 128) & (r >= 70) & (r <= 200) & (r > g) & (g > b) & (r - b >= 15) & (r - b <= 50)
    labels, count = ndimage.label(hair)
    if count == 0:
        raise RuntimeError(f"no hair found in a {figure.size} figure")
    sizes = ndimage.sum(hair, labels, range(1, count + 1))
    widest = int(np.argmax(sizes)) + 1
    columns = np.flatnonzero((labels == widest).any(axis=0))
    rows = np.flatnonzero((labels == widest).any(axis=1))
    return int(columns[0]), int(rows[0]), int(columns[-1] - columns[0] + 1), int(rows[-1] - rows[0] + 1)


def fitted(figure, width):
    return figure.resize((width, round(figure.height * width / figure.width)), Image.LANCZOS)


def scaled(figure, head_px):
    left, _, width, _ = hair_box(figure)
    factor = head_px / width
    size = (round(figure.width * factor), round(figure.height * factor))
    return figure.resize(size, Image.LANCZOS), (left + width / 2) * factor


def standing(figure):
    """Desktop frame: head centred, feet on the ground line."""
    small, head_x = scaled(figure, HEAD)
    if small.height > GROUND or small.width > FRAME:
        raise RuntimeError(f"a {small.size} pose does not fit a {FRAME}px frame")
    frame = Image.new("RGBA", (FRAME, FRAME))
    frame.alpha_composite(small, (round(FRAME / 2 - head_x), GROUND - small.height + 1))
    return frame


def floating(figure):
    """Desktop frame for the pose that hangs in the air while dragged."""
    small, _ = scaled(figure, HEAD)
    if small.width > FRAME or small.height > FRAME:
        raise RuntimeError(f"a {small.size} pose does not fit a {FRAME}px frame")
    frame = Image.new("RGBA", (FRAME, FRAME))
    frame.alpha_composite(small, ((FRAME - small.width) // 2, (FRAME - small.height) // 2))
    return frame


def walk_cycle(direction):
    """One loop of the holopix walk for one direction, as desktop frames.

    Cells keep the video's own pixel layout; every frame gets the same offset that puts
    frame 0 where standing() puts it, so all motion inside the clip survives untouched.
    """
    files = sorted((ART / "走路帧8" / direction).glob("f-*.png"))
    if len(files) < WALK_FRAMES:
        raise RuntimeError(f"not enough walk frames for {direction}; run ingest_holopix.py first")
    picked = [files[round(i * (len(files) - 1) / (WALK_FRAMES - 1))] for i in range(WALK_FRAMES)]
    canvases = [Image.open(path).convert("RGBA") for path in picked]
    factor = HEAD / hair_box(canvases[0])[2]
    # Uniform scale per frame: forcing every frame to frame 0's box squashes frames whose
    # swinging limbs make the auto-crop wider or taller (aspect spread up to ~47%).
    canvases = [canvas.resize((round(canvas.width * factor), round(canvas.height * factor)), Image.LANCZOS)
                for canvas in canvases]
    left, _, width, _ = hair_box(canvases[0])
    box0 = canvases[0].getchannel("A").point(lambda a: 255 if a > 16 else 0).getbbox()
    off_x = round(FRAME / 2 - (left + width / 2)) - box0[0]
    frames = []
    for canvas in canvases:
        # Anchor each frame's own lowest pixel (the grounded foot) to the ground line, so
        # lifted feet / raised flippers never push the head out of the cell.
        box = canvas.getchannel("A").point(lambda a: 255 if a > 16 else 0).getbbox()
        off_y = GROUND - box[3] + 1
        frame = Image.new("RGBA", (FRAME, FRAME))
        frame.paste(canvas, (off_x, off_y), canvas)
        frames.append(frame)
    return frames


def pod():
    """The nest item (2x2 cells, 256px): a round straw nest on a dark floor.

    The floor covers the whole canvas so every pixel of the two cells passes the
    game's per-pixel click test; the same nest drawing is used inside the resident card,
    so the item and the card show one and the same nest.
    """
    size = 256
    image = Image.new("RGBA", (size, size), FLOOR)
    glow = Image.new("RGBA", (size, size))
    ImageDraw.Draw(glow).ellipse([-30, -40, size + 30, size + 10], fill=(255, 255, 255, 10))
    image.alpha_composite(glow)
    nest = straw_nest((size / 2, size * 0.60), (106, 73))
    image.alpha_composite(nest, (round(size / 2 - nest.width / 2), round(size * 0.60 - nest.height / 2)))
    draw = ImageDraw.Draw(image)
    for x1, y1, x2, y2 in ((10, 12, 34, 14), (size - 40, 20, size - 14, 22), (16, size - 24, 44, size - 22)):
        draw.line([(x1, y1), (x2, y2)], fill=(58, 50, 72, 255), width=2)
    return image


def straw_nest(centre, radii):
    """Ring of woven straw with a hollow, transparent elsewhere."""
    centre_x, centre_y = centre
    radius_x, radius_y = radii
    ring = Image.new("RGBA", (radius_x * 2 + 40, radius_y * 2 + 40))
    centre = (ring.width / 2, ring.height / 2)
    draw = ImageDraw.Draw(ring)
    draw.ellipse([centre[0] - radius_x, centre[1] - radius_y, centre[0] + radius_x, centre[1] + radius_y], fill=STRAW_DARK)
    draw.ellipse([centre[0] - radius_x + 16, centre[1] - radius_y + 12, centre[0] + radius_x - 16, centre[1] + radius_y - 8], fill=STRAW)
    draw.arc([centre[0] - radius_x + 10, centre[1] - radius_y + 6, centre[0] + radius_x - 10, centre[1] + radius_y - 14],
             190, 350, fill=STRAW_LIGHT, width=10)
    random.seed(7)
    tones = (STRAW_LIGHT, STRAW_MID, STRAW_LIGHT, (196, 148, 80, 255))
    for _ in range(150):
        angle = random.uniform(0, 2 * math.pi)
        depth = random.uniform(-14, 10)
        x = centre[0] + (radius_x - 22 + depth) * math.cos(angle)
        y = centre[1] + (radius_y - 14 + depth * 0.6) * math.sin(angle)
        slope = math.atan2((radius_y - 14) * math.cos(angle), -(radius_x - 22) * math.sin(angle)) + random.uniform(-0.35, 0.35)
        reach = random.uniform(14, 24)
        draw.line([(x - reach * math.cos(slope), y - reach * math.sin(slope)),
                   (x + reach * math.cos(slope), y + reach * math.sin(slope))], fill=random.choice(tones), width=5)
    for _ in range(9):
        angle = random.uniform(0, 2 * math.pi)
        x = centre[0] + (radius_x - 6) * math.cos(angle)
        y = centre[1] + (radius_y - 2) * math.sin(angle)
        draw.line([(x, y), (x + random.uniform(18, 30) * math.cos(angle + random.uniform(-0.3, 0.3)),
                           y + random.uniform(10, 18) * math.sin(angle))], fill=STRAW_MID, width=5)
    return ring


def resident_card(sleeper, walker):
    """Resident slot card (192x288): a round straw nest holding the penguin, or just a ghost of it."""
    unit, width, height = 4, 192, 288
    card = Image.new("RGBA", (width * unit, height * unit))
    draw = ImageDraw.Draw(card)
    draw.rounded_rectangle([unit, unit, width * unit - unit, height * unit - unit], 14 * unit, fill=TEAL)
    draw.rounded_rectangle([3 * unit, 3 * unit, width * unit - 3 * unit, height * unit - 3 * unit], 10 * unit, fill=CARD)

    nest_x, nest_y = width * unit / 2, 182 * unit
    shadow = Image.new("RGBA", card.size)
    ImageDraw.Draw(shadow).ellipse([nest_x - 66 * unit, nest_y + 14 * unit, nest_x + 66 * unit, nest_y + 36 * unit], fill=(0, 0, 0, 130))
    card.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(5 * unit)))
    ImageDraw.Draw(card).ellipse([nest_x - 57 * unit, nest_y - 25 * unit, nest_x + 57 * unit, nest_y + 27 * unit], fill=HOLLOW)

    ring = straw_nest((nest_x, nest_y), (72 * unit, 37 * unit))
    ring_at = (round(nest_x - ring.width / 2), round(nest_y - ring.height / 2))
    card.alpha_composite(ring, ring_at)

    if sleeper is None:
        body = Image.new("RGBA", walker.size, GHOST)
        body.putalpha(walker.getchannel("A"))
        body = fitted(body, round(body.width * 140 * unit / body.height))
        card.alpha_composite(body, (round(nest_x - body.width / 2), round(nest_y + 19 * unit - body.height)))
    else:
        lying = fitted(sleeper, 150 * unit)
        card.alpha_composite(lying, (round(nest_x - lying.width / 2), round(nest_y + 17 * unit - lying.height)))
        draw = ImageDraw.Draw(card)
        for size, (offset_x, offset_y) in zip((12, 9, 6), ((-40, -84), (-31, -96), (-25, -105))):
            x, y, size = nest_x + offset_x * unit, nest_y + offset_y * unit, size * unit
            draw.line([(x, y), (x + size, y), (x, y + size), (x + size, y + size)], fill=ZZZ, width=unit)

    near = Image.new("L", ring.size)
    fade = ImageDraw.Draw(near)
    for y in range(ring.height):
        fade.line([(0, y), (ring.width, y)], fill=max(0, min(255, round((y - ring.height / 2 - 2 * unit) / (8 * unit) * 255))))
    near_ring = ring.copy()
    near_ring.putalpha(Image.composite(ring.getchannel("A"), Image.new("L", ring.size), near))
    card.alpha_composite(near_ring, ring_at)
    return card.resize((width, height), Image.LANCZOS)


def review_sheet(stands, poses, nest_sprites, cards):
    font = ImageFont.load_default(size=26)
    zoom, top = 3, FRAME * 3
    items = list(stands.items()) + list(poses.items())
    sheet = Image.new("RGBA", (top * len(items), top + 700), PREVIEW_BG)
    draw = ImageDraw.Draw(sheet)
    for index, (name, image) in enumerate(items):
        sheet.alpha_composite(image.resize((top, top), Image.NEAREST), (index * top, 0))
        draw.text((index * top + 10, top + 6), name, fill=(230, 230, 240, 255), font=font)
    x = 0
    for name, image in nest_sprites + cards:
        shown = image.resize((image.width * 2, image.height * 2), Image.LANCZOS)
        sheet.alpha_composite(shown, (x + 20, top + 60))
        draw.text((x + 20, top + 70 + shown.height), f"{name} {image.width}x{image.height}", fill=(230, 230, 240, 255), font=font)
        x += shown.width + 40
    sheet.save(ART / "预览-游戏贴图.png")


def review_walk(cycles):
    size, headroom = FRAME * 2, 60
    cells = []
    for direction in DIRS:
        for pose in cycles[direction]:
            cell = Image.new("RGBA", (size + 60, size + headroom + 40), PREVIEW_BG)
            cell.alpha_composite(pose.resize((size, size), Image.LANCZOS), (30, headroom))
            cells.append(cell)
    cells[0].save(ART / "预览-走路.gif", save_all=True, append_images=cells[1:], duration=83, loop=0)
    strip = Image.new("RGBA", (cells[0].width * WALK_FRAMES, cells[0].height * len(DIRS)), PREVIEW_BG)
    for index, cell in enumerate(cells):
        strip.alpha_composite(cell, ((index % WALK_FRAMES) * cell.width, (index // WALK_FRAMES) * cell.height))
    strip.save(ART / "预览-走路.png")


def main():
    stands = {direction: standing(Image.open(ART / "八方向帧" / f"{direction}.png").convert("RGBA"))
              for direction in DIRS}
    poses = {}
    for name in ("sleep", "drag", "talk", "cheer", "point_front", "point_side",
                 "wake_00", "wake_01", "wake_02", "nod_down", "shake_left", "shake_right"):
        figure = cutout(Image.open(POSES / f"{name}.png"))
        poses[name] = floating(figure) if name == "drag" else standing(figure)
    sleeper = cutout(Image.open(POSES / "sleep.png"))
    cycles = {direction: walk_cycle(direction) for direction in DIRS}

    empty = pod()
    rest = pod()
    nest_y = round(empty.height * 0.60)
    lying = fitted(sleeper, 138)
    rest.alpha_composite(lying, ((rest.width - lying.width) // 2, nest_y - lying.height // 2 + 4))
    rim = straw_nest((rest.width / 2, nest_y), (106, 73))
    near = Image.new("L", rim.size)
    fade = ImageDraw.Draw(near)
    for y in range(rim.height):
        fade.line([(0, y), (rim.width, y)], fill=max(0, min(255, round((y - rim.height / 2 - 8) / 26 * 255))))
    rim.putalpha(Image.composite(rim.getchannel("A"), Image.new("L", rim.size), near))
    rest.alpha_composite(rim, (round(rest.width / 2 - rim.width / 2), round(nest_y - rim.height / 2)))
    nest_sprites = [("nest_empty", empty), ("nest_rest", rest)]
    cards = [("resident_rest", resident_card(sleeper, Image.open(ART / "八方向帧" / "down.png").convert("RGBA"))),
             ("resident_outside", resident_card(None, Image.open(ART / "八方向帧" / "down.png").convert("RGBA")))]

    OUT.mkdir(parents=True, exist_ok=True)
    for direction, image in stands.items():
        image.save(OUT / f"stand_{direction}.png")
    stands["down"].save(OUT / "pet_00.png")   # species icon and customer portrait
    for name, image in poses.items():
        image.save(OUT / f"pet_{name}.png")
    for direction, cycle in cycles.items():
        for index, image in enumerate(cycle):
            image.save(OUT / f"walk_{direction}_{index:02d}.png")
    for name, image in nest_sprites + cards:
        image.save(OUT / f"{name}.png")
    review_sheet(stands, poses, nest_sprites, cards)
    review_walk(cycles)
    print(f"built {len(stands)} stands, {len(poses)} poses, {len(DIRS)} walk cycles of {WALK_FRAMES}, "
          f"{len(nest_sprites)} nest sprites, {len(cards)} resident cards")


if __name__ == "__main__":
    main()
