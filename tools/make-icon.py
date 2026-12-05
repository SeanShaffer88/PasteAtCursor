#!/usr/bin/env python3
"""Regenerates src/PasteAtCursor/Assets/PasteAtCursor.ico: a teal tile with a folder and a mouse pointer.

Needs Pillow (pip install pillow). Each size is drawn at 4x and scaled down, so small sizes stay crisp.
"""
from pathlib import Path

from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parent.parent / "src" / "PasteAtCursor" / "Assets" / "PasteAtCursor.ico"
SIZES = [16, 24, 32, 48, 64, 128, 256]


def draw(size: int) -> Image.Image:
    s = size * 4
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))

    # Tile: vertical teal-to-blue gradient, rounded corners.
    grad = Image.new("RGBA", (s, s))
    top, bottom = (0x14, 0xB8, 0xA6), (0x25, 0x63, 0xEB)
    gd = ImageDraw.Draw(grad)
    for y in range(s):
        t = y / (s - 1)
        gd.line([(0, y), (s, y)], fill=tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)) + (255,))
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, s - 1, s - 1], radius=round(s * 0.2), fill=255)
    img.paste(grad, (0, 0), mask)

    d = ImageDraw.Draw(img)
    white = (255, 255, 255, 255)

    # Folder (lower left): tab + body.
    fx0, fy0, fx1, fy1 = s * 0.14, s * 0.36, s * 0.70, s * 0.82
    d.rounded_rectangle([fx0, fy0, fx0 + (fx1 - fx0) * 0.45, fy0 + s * 0.12], radius=s * 0.03, fill=white)
    d.rounded_rectangle([fx0, fy0 + s * 0.07, fx1, fy1], radius=s * 0.05, fill=white)

    # Mouse pointer (upper right), outlined in the tile's blue so it reads on top of the folder.
    px, py, k = s * 0.50, s * 0.18, s * 0.0105
    arrow = [(0, 0), (0, 40), (10, 31), (17, 46), (24, 43), (17, 28), (30, 28)]
    pts = [(px + x * k, py + y * k) for x, y in arrow]
    d.polygon(pts, fill=white, outline=(0x1E, 0x40, 0xAF, 255), width=max(2, round(s * 0.022)))

    return img.resize((size, size), Image.LANCZOS)


def main() -> None:
    OUT.parent.mkdir(parents=True, exist_ok=True)
    images = [draw(n) for n in SIZES]
    images[-1].save(OUT, format="ICO", sizes=[(n, n) for n in SIZES], append_images=images[:-1])
    print(f"Wrote {OUT}")


if __name__ == "__main__":
    main()
