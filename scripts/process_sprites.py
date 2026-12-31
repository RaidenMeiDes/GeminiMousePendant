import sys
import os
from collections import deque
import numpy as np
from PIL import Image, ImageDraw


def detect_grid_pitch_and_phase(arr_rgb: np.ndarray, min_p: float = 6.0, max_p: float = 18.0):
    """Detect exact pixel-art block pitch & boundary phase from 1D gradient peaks."""
    f = arr_rgb.astype(np.float32)
    gx = np.abs(np.diff(f, axis=1)).mean(axis=(0, 2))
    gy = np.abs(np.diff(f, axis=0)).mean(axis=(1, 2))

    def find_axis(g: np.ndarray):
        best = (-1.0, 10.4, 0.0)
        # Coarse scan
        for p10 in range(int(min_p * 10), int(max_p * 10) + 1, 2):
            p = p10 / 10.0
            for o in np.linspace(0, p, 24, endpoint=False):
                idxs = np.round(np.arange(o, len(g), p)).astype(int)
                idxs = idxs[(idxs >= 0) & (idxs < len(g))]
                if len(idxs) < 8:
                    continue
                s = float(g[idxs].mean())
                if s > best[0]:
                    best = (s, p, float(o))
        # Fine scan around coarse optimum
        _, bp, bo = best
        for p in np.linspace(max(min_p, bp - 0.3), min(max_p, bp + 0.3), 31):
            for o in np.linspace(bo - 1.2, bo + 1.2, 25):
                o_mod = o % p
                idxs = np.round(np.arange(o_mod, len(g), p)).astype(int)
                idxs = idxs[(idxs >= 0) & (idxs < len(g))]
                if len(idxs) < 8:
                    continue
                s = float(g[idxs].mean())
                if s > best[0]:
                    best = (s, float(p), float(o_mod))
        return best[1], best[2]

    px, ox = find_axis(gx)
    py, oy = find_axis(gy)
    return px, ox, py, oy


def sample_pixel_grid_cell(cell_rgb: np.ndarray, px: float, ox: float, py: float, oy: float) -> np.ndarray:
    """Sample inner 40% core median color of every detected pixel-art block to eliminate JPEG ringing."""
    h, w, _ = cell_rgb.shape

    # Grid boundaries sit at ox + k*px (remember diff index i lies between pixel i and i+1, so boundary is i+0.5)
    # Therefore block centers lie at (ox + 0.5) + (k + 0.5)*px
    xs = []
    k = -2
    while True:
        cx = (ox + 0.5) + (k + 0.5) * px
        if cx >= w - 1:
            break
        if cx >= 1:
            xs.append(cx)
        k += 1

    ys = []
    k = -2
    while True:
        cy = (oy + 0.5) + (k + 0.5) * py
        if cy >= h - 1:
            break
        if cy >= 1:
            ys.append(cy)
        k += 1

    gw, gh = len(xs), len(ys)
    out = np.zeros((gh, gw, 4), dtype=np.uint8)
    rx = max(1, int(round(px * 0.22)))
    ry = max(1, int(round(py * 0.22)))

    for j, cy in enumerate(ys):
        y0 = max(0, int(round(cy)) - ry)
        y1 = min(h, int(round(cy)) + ry + 1)
        for i, cx in enumerate(xs):
            x0 = max(0, int(round(cx)) - rx)
            x1 = min(w, int(round(cx)) + rx + 1)
            patch = cell_rgb[y0:y1, x0:x1]
            med = np.median(patch.reshape(-1, 3), axis=0)
            out[j, i, :3] = np.clip(np.round(med), 0, 255).astype(np.uint8)
            out[j, i, 3] = 255

    return out


def remove_chroma_green_grid(rgba: np.ndarray) -> np.ndarray:
    """Clean chroma-key green removal directly on recovered 1:1 true pixel grid."""
    h, w, _ = rgba.shape
    r = rgba[:, :, 0].astype(np.float32)
    g = rgba[:, :, 1].astype(np.float32)
    b = rgba[:, :, 2].astype(np.float32)
    max_rb = np.maximum(r, b)
    g_excess = g - max_rb

    # On true recovered pixel blocks, green background is super pure (G~255, R~0, B~0)
    is_green = (g > 110) & (g_excess > 32)

    out = rgba.copy()
    out[is_green, 3] = 0

    # Keep only significant connected components (drops stray 1-2px noise if any)
    alpha = out[:, :, 3] > 0
    labels = np.zeros((h, w), dtype=np.int32)
    cur = 0
    counts = {}
    for y in range(h):
        for x in range(w):
            if alpha[y, x] and labels[y, x] == 0:
                cur += 1
                q = deque([(y, x)])
                labels[y, x] = cur
                cnt = 0
                while q:
                    cy, cx = q.popleft()
                    cnt += 1
                    for ny in range(max(0, cy - 1), min(h, cy + 2)):
                        for nx in range(max(0, cx - 1), min(w, cx + 2)):
                            if alpha[ny, nx] and labels[ny, nx] == 0:
                                labels[ny, nx] = cur
                                q.append((ny, nx))
                counts[cur] = cnt

    if counts:
        max_cnt = max(counts.values())
        keep = {lbl for lbl, c in counts.items() if c >= max(6, int(max_cnt * 0.02))}
        out[(labels > 0) & (~np.isin(labels, list(keep))), 3] = 0

    # Gentle despill if any surviving pixel still has subtle green bounce
    solid = out[:, :, 3] > 0
    spill = solid & (g_excess > 4)
    out[:, :, 1] = np.where(spill, np.maximum(out[:, :, 0], out[:, :, 2]), out[:, :, 1])
    return out


def extract_sheet_sprites(path: str, cols: int = 3, rows: int = 2) -> list[np.ndarray]:
    img = Image.open(path).convert("RGB")
    arr = np.array(img)
    H, W, _ = arr.shape
    cw = W / cols
    ch = H / rows

    # Detect sheet-wide pixel pitch from the first cell, then fine-tune phase per cell!
    cell0 = arr[:int(round(ch)), :int(round(cw))]
    px0, _, py0, _ = detect_grid_pitch_and_phase(cell0)
    print(f"[{os.path.basename(path)}] Detected native pixel pitch: px={px0:.2f}, py={py0:.2f}")

    sprites = []
    for r in range(rows):
        for c in range(cols):
            x0 = int(round(c * cw))
            y0 = int(round(r * ch))
            x1 = int(round((c + 1) * cw))
            y1 = int(round((r + 1) * ch))
            cell = arr[y0:y1, x0:x1]
            # Refine phase on each individual cell around detected pitch
            px, ox, py, oy = detect_grid_pitch_and_phase(cell, max(5.0, px0 - 0.6), px0 + 0.6)
            grid_rgba = sample_pixel_grid_cell(cell, px, ox, py, oy)
            clean_rgba = remove_chroma_green_grid(grid_rgba)
            sprites.append(clean_rgba)
    return sprites


def tight_crop(rgba: np.ndarray) -> np.ndarray:
    ys, xs = np.where(rgba[:, :, 3] > 0)
    if len(xs) == 0:
        return rgba
    return rgba[ys.min():ys.max() + 1, xs.min():xs.max() + 1]


def place_on_canvas(cropped: np.ndarray, canvas_size: int = 40) -> Image.Image:
    h, w, _ = cropped.shape
    im = Image.fromarray(cropped, "RGBA")

    # Only rescale if sprite exceeds canvas_size - 2; otherwise keep 100% lossless 1:1 native pixels!
    max_dim = canvas_size - 2
    if w > max_dim or h > max_dim:
        scale = min(max_dim / w, max_dim / h)
        nw = max(1, int(round(w * scale)))
        nh = max(1, int(round(h * scale)))
        im = im.resize((nw, nh), Image.Resampling.NEAREST)
        w, h = nw, nh

    canvas = Image.new("RGBA", (canvas_size, canvas_size), (0, 0, 0, 0))
    px = (canvas_size - w) // 2
    # Consistent top-crown alignment (y=3) so rope attachment point never jumps between states!
    py = max(1, min(canvas_size - h - 1, 3))
    canvas.paste(im, (px, py))
    return canvas


def build_app_icon(idle_sprite: Image.Image, out_ico: str):
    base = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    draw = ImageDraw.Draw(base)
    draw.rounded_rectangle([8, 8, 248, 248], radius=56, fill=(36, 30, 72, 245), outline=(146, 168, 255, 255), width=8)
    big = idle_sprite.resize((216, 216), Image.Resampling.NEAREST)
    base.paste(big, (20, 20), big)
    sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
    base.save(out_ico, format="ICO", sizes=sizes)


def build_contact_sheet(named_sprites: list[tuple[str, Image.Image]], out_path: str, canvas_size: int):
    scale = 6
    cell_w = canvas_size * scale + 24
    cell_h = canvas_size * scale + 44
    cols = 4
    rows = (len(named_sprites) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * cell_w, rows * cell_h), (26, 24, 42, 255))
    draw = ImageDraw.Draw(sheet)

    for idx, (name, sp) in enumerate(named_sprites):
        r = idx // cols
        c = idx % cols
        ox = c * cell_w + 12
        oy = r * cell_h + 10

        tile = 16
        for ty in range(0, canvas_size * scale, tile):
            for tx in range(0, canvas_size * scale, tile):
                col = (56, 54, 78, 255) if ((tx // tile + ty // tile) % 2 == 0) else (44, 42, 64, 255)
                draw.rectangle([ox + tx, oy + ty, ox + tx + tile - 1, oy + ty + tile - 1], fill=col)

        big = sp.resize((canvas_size * scale, canvas_size * scale), Image.Resampling.NEAREST)
        sheet.paste(big, (ox, oy), big)
        draw.text((ox + 4, oy + canvas_size * scale + 8), f"{name} ({canvas_size}x{canvas_size})", fill=(235, 238, 255, 255))

    sheet.save(out_path)


def main():
    if len(sys.argv) < 4:
        print("Usage: process_sprites.py <sheet1> <sheet2> <assets_out_dir>")
        sys.exit(1)

    sheet1_path, sheet2_path, out_dir = sys.argv[1], sys.argv[2], sys.argv[3]
    os.makedirs(out_dir, exist_ok=True)

    s1 = extract_sheet_sprites(sheet1_path, 3, 2)
    s2 = extract_sheet_sprites(sheet2_path, 3, 2)

    mapping = [
        ("idle_1", s1[0]),
        ("idle_2", s1[1]),
        ("idle_3", s1[2]),
        ("move_left_1", s1[3]),
        ("move_right_1", s1[4]),
        ("click_1", s1[5]),
        ("click_2", s2[0]),
        ("fling_1", s2[1]),
        ("fling_2", s2[2]),
        ("sleep_1", s2[3]),
        ("sleep_2", s2[4]),
        ("pet_1", s2[5]),
    ]

    cropped_list = [(name, tight_crop(raw)) for name, raw in mapping]
    max_w = max(c.shape[1] for _, c in cropped_list)
    max_h = max(c.shape[0] for _, c in cropped_list)
    # Pick clean even canvas size that fits 100% lossless native pixels with breathing room
    canvas_size = max(40, ((max(max_w, max_h) + 5) // 4) * 4)
    print(f"Max tight sprite dims: {max_w}x{max_h} -> using lossless {canvas_size}x{canvas_size} canvas")

    final_sprites = []
    for name, cropped in cropped_list:
        sp = place_on_canvas(cropped, canvas_size)
        out_path = os.path.join(out_dir, f"{name}.png")
        sp.save(out_path, "PNG")
        final_sprites.append((name, sp))
        arr = np.array(sp)
        opaque = int((arr[:, :, 3] > 0).sum())
        print(f"Saved {name}.png ({canvas_size}x{canvas_size}, tight={cropped.shape[1]}x{cropped.shape[0]}, opaque={opaque})")

    build_app_icon(final_sprites[0][1], os.path.join(out_dir, "app.ico"))
    print("Saved app.ico")

    preview_path = os.path.join(os.path.dirname(out_dir), "raw_assets", f"preview_{canvas_size}x{canvas_size}_grid.png")
    os.makedirs(os.path.dirname(preview_path), exist_ok=True)
    build_contact_sheet(final_sprites, preview_path, canvas_size)
    print(f"Saved contact sheet: {preview_path}")


if __name__ == "__main__":
    main()
