#!/usr/bin/env python3
"""
Generates a crisp multi-resolution 'Notes with PSD' icon for Windows (.ico) and Android (mipmap PNGs).
Pure Python standard library (struct + zlib), zero external dependencies.
"""

import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WIN_ICO = ROOT / "src" / "NotePadPSD.UI" / "Assets" / "notepad_psd.ico"
ANDROID_RES = ROOT / "mobile" / "NotePadPSD.Android" / "app" / "src" / "main" / "res"

# 5x7 pixel bitmap font for 'P', 'S', 'D'
FONT_5X7 = {
    "P": [
        "11110",
        "10001",
        "10001",
        "11110",
        "10000",
        "10000",
        "10000",
    ],
    "S": [
        "01111",
        "10000",
        "10000",
        "01110",
        "00001",
        "00001",
        "11110",
    ],
    "D": [
        "11110",
        "10001",
        "10001",
        "10001",
        "10001",
        "10001",
        "11110",
    ],
}


def blend(dst: tuple[int, int, int, int], src: tuple[int, int, int, int]) -> tuple[int, int, int, int]:
    sr, sg, sb, sa = src
    if sa == 0:
        return dst
    if sa == 255:
        return src
    dr, dg, db, da = dst
    a = sa / 255.0
    inv = 1.0 - a
    r = int(sr * a + dr * inv)
    g = int(sg * a + dg * inv)
    b = int(sb * a + db * inv)
    out_a = min(255, int(sa + da * inv))
    return (r, g, b, out_a)


def render_notes_psd(size: int, round_mask: bool = False) -> bytes:
    """Render RGBA buffer of a Notes page with folded corner and bold 'PSD' text."""
    buf = bytearray(size * size * 4)

    def set_px(x: int, y: int, rgba: tuple[int, int, int, int]) -> None:
        if 0 <= x < size and 0 <= y < size:
            idx = (y * size + x) * 4
            cur = (buf[idx], buf[idx + 1], buf[idx + 2], buf[idx + 3])
            nr, ng, nb, na = blend(cur, rgba)
            buf[idx] = nr
            buf[idx + 1] = ng
            buf[idx + 2] = nb
            buf[idx + 3] = na

    pad = max(1, int(size * 0.08))
    left = pad + max(1, int(size * 0.06))
    right = size - pad - max(1, int(size * 0.06))
    top = pad
    bottom = size - pad
    fold = max(3, int((right - left) * 0.26))
    radius = max(2, int(size * 0.09))
    header_h = max(3, int((bottom - top) * 0.22))

    # Colors
    bg_shadow = (10, 15, 28, 70)
    paper_body = (248, 250, 252, 255)
    paper_border = (30, 64, 175, 255)
    header_blue = (0, 122, 204, 255)
    fold_color = (186, 214, 247, 255)
    rule_line = (203, 213, 225, 255)
    psd_color = (15, 23, 42, 255)
    accent_bar = (56, 189, 248, 255)

    for y in range(size):
        for x in range(size):
            if round_mask:
                dx = x - size / 2.0 + 0.5
                dy = y - size / 2.0 + 0.5
                if dx * dx + dy * dy > (size * 0.48) ** 2:
                    continue

            # Subtle drop shadow
            if left + 2 <= x <= right + 2 and top + 2 <= y <= bottom + 2:
                if not (x > right - fold + 2 and y < top + fold + 2 and (x - (right - fold + 2)) > (y - (top + 2))):
                    set_px(x, y, bg_shadow)

            if left <= x <= right and top <= y <= bottom:
                # Cut out top-right fold triangle
                in_fold_cut = (x > right - fold) and (y < top + fold) and ((x - (right - fold)) > (y - top))
                if in_fold_cut:
                    continue

                # Rounded corners check (bottom-left, bottom-right, top-left)
                corner_cut = False
                for cx, cy in ((left + radius, top + radius), (left + radius, bottom - radius), (right - radius, bottom - radius)):
                    in_quad = (
                        (x < left + radius and y < top + radius and cx == left + radius and cy == top + radius)
                        or (x < left + radius and y > bottom - radius and cx == left + radius and cy == bottom - radius)
                        or (x > right - radius and y > bottom - radius and cx == right - radius and cy == bottom - radius)
                    )
                    if in_quad and ((x - cx) ** 2 + (y - cy) ** 2) > radius ** 2:
                        corner_cut = True
                        break
                if corner_cut:
                    continue

                # Fold flap
                in_fold_flap = (x >= right - fold) and (y <= top + fold) and ((x - (right - fold)) <= (y - top))
                if in_fold_flap:
                    set_px(x, y, fold_color)
                elif y < top + header_h:
                    set_px(x, y, header_blue)
                else:
                    set_px(x, y, paper_body)

                # Border
                on_edge = (
                    x == left or x == right or y == top or y == bottom
                    or (x == right - fold and y <= top + fold)
                    or (y == top + fold and x >= right - fold)
                )
                if on_edge:
                    set_px(x, y, paper_border)

    # Notebook horizontal ruled lines in lower area
    line_start_x = left + max(2, int((right - left) * 0.12))
    line_end_x = right - max(2, int((right - left) * 0.12))
    for frac in (0.76, 0.86):
        ly = int(top + (bottom - top) * frac)
        for lx in range(line_start_x, line_end_x):
            set_px(lx, ly, rule_line)

    # Accent stripe under header
    stripe_y = top + header_h
    for lx in range(left + 1, min(right - fold, right)):
        set_px(lx, stripe_y, accent_bar)

    # Draw bold "PSD" letters centered on the note body
    word = "PSD"
    total_cols = 3 * 5 + 2 * 1  # 17 glyph cols
    avail_w = (right - left) * 0.74
    scale = max(1, int(avail_w // total_cols))
    text_w = total_cols * scale
    text_h = 7 * scale
    start_x = left + ((right - left) - text_w) // 2
    start_y = top + header_h + max(2, int(((bottom - top - header_h) * 0.62 - text_h) // 2))

    cursor_x = start_x
    for ch in word:
        glyph = FONT_5X7[ch]
        for gy, row in enumerate(glyph):
            for gx, bit in enumerate(row):
                if bit == "1":
                    for sy in range(scale):
                        for sx in range(scale):
                            set_px(cursor_x + gx * scale + sx, start_y + gy * scale + sy, psd_color)
        cursor_x += 6 * scale

    return bytes(buf)


def rgba_to_png(size: int, rgba: bytes) -> bytes:
    def chunk(tag: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    raw = bytearray()
    stride = size * 4
    for y in range(size):
        raw.append(0)
        raw.extend(rgba[y * stride : (y + 1) * stride])
    ihdr = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    idat = zlib.compress(bytes(raw), 9)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b"")


def write_ico(path: Path, sizes: list[int]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    images = [(s, rgba_to_png(s, render_notes_psd(s))) for s in sizes]
    header = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries = bytearray()
    payload = bytearray()
    for s, png in images:
        w = 0 if s >= 256 else s
        h = 0 if s >= 256 else s
        entries.extend(struct.pack("<BBBBHHII", w, h, 0, 0, 1, 32, len(png), offset))
        payload.extend(png)
        offset += len(png)
    path.write_bytes(header + bytes(entries) + bytes(payload))


def main() -> None:
    write_ico(WIN_ICO, [16, 32, 48, 64, 128, 256])
    print(f"Generated Windows ICO: {WIN_ICO} ({WIN_ICO.stat().st_size:,} bytes)")

    mipmaps = {
        "mipmap-mdpi": 48,
        "mipmap-hdpi": 72,
        "mipmap-xhdpi": 96,
        "mipmap-xxhdpi": 144,
        "mipmap-xxxhdpi": 192,
    }
    for folder, sz in mipmaps.items():
        out_dir = ANDROID_RES / folder
        out_dir.mkdir(parents=True, exist_ok=True)
        (out_dir / "ic_launcher.png").write_bytes(rgba_to_png(sz, render_notes_psd(sz, round_mask=False)))
        (out_dir / "ic_launcher_round.png").write_bytes(rgba_to_png(sz, render_notes_psd(sz, round_mask=True)))
    print(f"Generated Android mipmap icons in {ANDROID_RES}")


if __name__ == "__main__":
    main()
