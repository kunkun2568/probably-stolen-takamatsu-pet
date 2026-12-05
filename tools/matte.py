"""Classical matting for line art on a near-white studio background (holopix sheet, walk video, t4 poses).

No neural model. Every figure is drawn with a closed dark outline, and the background is flat white
with +-5 noise, so the matte is exact arithmetic rather than a guess:

1. The exterior background is every light neutral pixel connected to the image border. Enclosed
   whites (cream belly, face, eye glints, the earring) are never border-connected, so they survive.
2. Background holes enclosed by the figure are found by the inked lines: a pale flood spreads in
   from the border, and a white patch it reaches without crossing a dark line is a see-through.
   Patches sealed in by dark lines stay, because that is what the white of the eye, its glint, the
   earring and the highlight along the belly are; only a large sealed patch is a closed gap.
3. Only the pixels that touch the background get a fractional alpha, solved from the blend
   pixel = a * F + (1 - a) * B with B = the measured background and F = the nearest solid pixel
   that is not near-white. Everything further in is left exactly as drawn, so the outline keeps
   its full weight and pale details close to the edge (a flipper's underside) stay pale.

    from matte import matte_rgba
    rgba = matte_rgba(Image.open("frame.png"))     # uint8 HxWx4, straight alpha
"""
import numpy as np
from PIL import Image
from scipy import ndimage

REFERENCE_WIDTH = 1184.0     # all thresholds below are written for this width and scale with area


def _border_labels(labels):
    edge = np.concatenate([labels[0], labels[-1], labels[:, 0], labels[:, -1]])
    return np.unique(edge[edge > 0])


def background_mask(a):
    """Boolean mask of true background: the exterior plus enclosed holes.

    The inked lines decide what is inside. A pale flood (any light pixel, chroma ignored) spreads
    in from the border; an enclosed white patch that this flood reaches without crossing a dark
    line is a see-through, even when something pale such as the underside of a flipper walls it
    off from the stricter white. A patch sealed in by dark lines belongs to the drawing: the white
    of the eye and its glint, the earring, the highlight along the belly. The one exception is a
    large sealed patch, which is a gap that a foot or a flipper has closed.
    """
    width = a.shape[1]
    area = (width / REFERENCE_WIDTH) ** 2
    low = a.min(axis=2)
    chroma = a.max(axis=2) - a.min(axis=2)
    light = (low >= 200) & (chroma < 14)
    labels, count = ndimage.label(light)
    outside = _border_labels(labels)
    if not count:
        return np.isin(labels, outside)

    pale_labels, _ = ndimage.label(low >= 160)
    linked = set(np.unique(pale_labels[np.isin(labels, outside)])) - {0}
    seen_through = light & np.isin(pale_labels, list(linked))

    holes = np.zeros(light.shape, dtype=bool)
    sizes = np.bincount(labels.ravel(), minlength=count + 1)
    for index, slabs in enumerate(ndimage.find_objects(labels), start=1):
        if slabs is None or index in outside:
            continue
        component = labels[slabs] == index
        sealed_gap = sizes[index] >= 100 * area
        if sealed_gap or (sizes[index] >= 6 * area and seen_through[slabs][component].all()):
            holes[slabs] |= component
    return np.isin(labels, outside) | holes


def matte_rgba(source):
    """RGB image in, uint8 RGBA array out (straight alpha)."""
    a = np.asarray(source.convert("RGB")).astype(np.float32)
    height, width = a.shape[:2]
    low = a.min(axis=2)
    edge = np.concatenate([a[0], a[-1], a[:, 0], a[:, -1]])
    background = np.median(edge, axis=0)

    bg = background_mask(a)
    # Only the pixels that touch the background are a blend of figure and background; the source's
    # edges soften over one pixel. A pixel one step further in keeps its own colour, however pale:
    # the underside of a flipper, the fill of a thin hair tip, the rim of a foot. An earlier version
    # solved a band 3-6 pixels wide against the ink and turned all of those into half-transparent dark.
    rim = (~bg) & (ndimage.distance_transform_edt(~bg) <= 1.5)
    ink = rim & (low < 110)                     # the outermost outline pixel is ink, not a blend
    solid = ((~bg) & ~rim) | ink

    rgba = np.zeros((height, width, 4), dtype=np.uint8)
    rgba[solid, :3] = a[solid].astype(np.uint8)
    rgba[solid, 3] = 255
    blend = rim & ~ink
    if blend.any():
        # Solve pixel = a * F + (1 - a) * B for a. F is the nearest solid pixel that is not
        # near-white: white is as bright as B, and solving against it turns an outline transparent
        # (the earring). A pixel already as dark as F is ink after all and keeps itself.
        coloured = solid & (low < 200)
        _, (rows, columns) = ndimage.distance_transform_edt(~(coloured if coloured.any() else solid), return_indices=True)
        fore = a[rows[blend], columns[blend]]
        back = background - fore
        alpha = np.clip(((background - a[blend]) * back).sum(axis=1) / np.maximum((back * back).sum(axis=1), 1e-6), 0.0, 1.0)
        solved = blend.copy()
        solved[blend] = alpha < 0.985
        rgba[solved, :3] = fore[alpha < 0.985].astype(np.uint8)
        rgba[solved, 3] = np.round(alpha[alpha < 0.985] * 255).astype(np.uint8)
        rgba[~solved & blend, :3] = a[~solved & blend].astype(np.uint8)
        rgba[~solved & blend, 3] = 255
    rgba[bg] = 0
    return rgba


def cutout(source, pad=6):
    """A single figure or pose from a plain image: matted, then cropped to what is left.

    Everything the matte keeps travels together, detached sweat drops and motion lines included.
    """
    rgba = matte_rgba(source)
    rows, columns = np.nonzero(rgba[..., 3] > 16)
    height, width = rgba.shape[:2]
    return Image.fromarray(rgba[max(rows.min() - pad, 0):min(rows.max() + pad + 1, height),
                               max(columns.min() - pad, 0):min(columns.max() + pad + 1, width)], "RGBA")


def figures(rgba, centres, pad=6):
    """Split one matted frame into its figures, each auto-cropped to its own bounding box.

    centres maps a name to the expected figure centre in pixels of this image. Big components
    pick the nearest centre; small detached parts (a swinging flipper, sweat drops) follow the
    big component whose bounding box is closest.
    """
    area = (rgba.shape[1] / REFERENCE_WIDTH) ** 2
    solid = rgba[..., 3] > 128
    labels, count = ndimage.label(solid)
    out = {}
    if count == 0:
        return out, 0
    sizes = np.bincount(labels.ravel(), minlength=count + 1)
    slabs = ndimage.find_objects(labels)
    owner = {}
    boxes = {}
    main = [i for i in range(1, count + 1) if sizes[i] >= 2000 * area and slabs[i - 1] is not None]
    for index in main:
        y, x = slabs[index - 1]
        cy, cx = (y.start + y.stop) / 2, (x.start + x.stop) / 2
        owner[index] = min(centres, key=lambda d: (centres[d][0] - cx) ** 2 + (centres[d][1] - cy) ** 2)
        boxes[index] = slabs[index - 1]
    for index in range(1, count + 1):
        box = slabs[index - 1]
        if index in owner or box is None or sizes[index] < 30 * area or not boxes:
            continue
        cy, cx = (box[0].start + box[0].stop) / 2, (box[1].start + box[1].stop) / 2

        def gap(other):
            dy = max(other[0].start - cy, cy - other[0].stop, 0)
            dx = max(other[1].start - cx, cx - other[1].stop, 0)
            return dx * dx + dy * dy

        owner[index] = owner[min(boxes, key=gap)]
    picked = {}
    for index, name in owner.items():
        y, x = slabs[index - 1]
        y0, y1, x0, x1 = picked.get(name, (y.start, y.stop, x.start, x.stop))
        picked[name] = (min(y0, y.start), max(y1, y.stop), min(x0, x.start), max(x1, x.stop))
    height, width = solid.shape
    for name, (y0, y1, x0, x1) in picked.items():
        out[name] = rgba[max(y0 - pad, 0):min(y1 + pad, height), max(x0 - pad, 0):min(x1 + pad, width)]
    return out, len(main)
