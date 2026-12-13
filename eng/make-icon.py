#!/usr/bin/env python3
"""Draws Relight's icon (a lit lamp on a dark tile) and writes assets/relight.ico.

Original artwork, made by this script and nothing else: no fonts, no images from elsewhere.
Run it again only to change the icon:  python3 eng/make-icon.py
The start screen's emblem is the same lamp in characters:  python3 eng/make-icon.py --ascii 46
"""
import math
import struct
import zlib
from pathlib import Path

SIZES = (16, 24, 32, 48, 64, 256)
SAMPLES = 4  # each pixel is the average of 4x4 points, for smooth edges

TILE = (16, 22, 38)
GLOW = (255, 196, 84)
CORE = (255, 244, 214)


def colour_at(x: float, y: float) -> tuple[float, float, float, float]:
    """Colour and opacity at a point of the unit square."""
    # A rounded dark tile.
    radius = 0.22
    dx = max(abs(x - 0.5) - (0.5 - radius), 0.0)
    dy = max(abs(y - 0.5) - (0.5 - radius), 0.0)
    if math.hypot(dx, dy) > radius:
        return (0.0, 0.0, 0.0, 0.0)
    # A lamp: a bright core with light falling off around it.
    distance = math.hypot(x - 0.5, y - 0.5)
    if distance < 0.17:
        return (*CORE, 1.0)
    falloff = max(0.0, 1.0 - (distance - 0.17) / 0.30)
    strength = falloff * falloff
    # Eight short rays.
    angle = math.atan2(y - 0.5, x - 0.5)
    ray = abs(math.sin(angle * 4.0))
    if 0.24 < distance < 0.40 and ray < 0.16:
        strength = max(strength, 0.85)
    mixed = tuple(TILE[i] + (GLOW[i] - TILE[i]) * strength for i in range(3))
    return (*mixed, 1.0)


def render(size: int) -> bytes:
    """One square image as PNG bytes."""
    rows = bytearray()
    for py in range(size):
        rows.append(0)
        for px in range(size):
            total = [0.0, 0.0, 0.0, 0.0]
            for sy in range(SAMPLES):
                for sx in range(SAMPLES):
                    r, g, b, a = colour_at((px + (sx + 0.5) / SAMPLES) / size, (py + (sy + 0.5) / SAMPLES) / size)
                    total[0] += r * a
                    total[1] += g * a
                    total[2] += b * a
                    total[3] += a
            alpha = total[3] / (SAMPLES * SAMPLES)
            if total[3] > 0:
                rows.extend(int(round(total[i] / total[3])) for i in range(3))
            else:
                rows.extend((0, 0, 0))
            rows.append(int(round(alpha * 255)))

    def chunk(kind: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    header = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(bytes(rows), 9)) + chunk(b"IEND", b"")


RAMP = " -=+*#%@"  # dark to bright, the usual character-art scale


def brightness_at(x: float, y: float) -> float:
    """How bright the lamp is at a point of the unit square, 0 to 1 (the tile itself is dark)."""
    distance = math.hypot(x - 0.5, y - 0.5)
    if distance < 0.16:
        return 1.0 - 0.25 * (distance / 0.16)           # the core: brightest in the middle
    glow = max(0.0, 1.0 - (distance - 0.16) / 0.17)
    value = 0.62 * glow * glow
    angle = math.atan2(y - 0.5, x - 0.5)
    if 0.27 < distance < 0.47 and abs(math.sin(angle * 4.0)) < 0.20:
        value = max(value, 0.55 - 0.9 * (distance - 0.27))  # eight rays, fading outwards
    return value


def emblem(columns: int) -> list[str]:
    """The lamp as rows of characters. A terminal cell is about twice as tall as it is wide."""
    rows = columns // 2
    lines = []
    for row in range(rows):
        line = ""
        for column in range(columns):
            total = 0.0
            for sy in range(SAMPLES):
                for sx in range(SAMPLES):
                    total += brightness_at((column + (sx + 0.5) / SAMPLES) / columns, (row + (sy + 0.5) / SAMPLES) / rows)
            value = total / (SAMPLES * SAMPLES)
            line += RAMP[min(len(RAMP) - 1, int(value * len(RAMP)))]
        lines.append(line.rstrip())
    while lines and not lines[0]:
        lines.pop(0)
    while lines and not lines[-1]:
        lines.pop()
    return lines


def main() -> None:
    import sys

    if "--ascii" in sys.argv:
        columns = int(sys.argv[sys.argv.index("--ascii") + 1])
        target = Path(__file__).resolve().parent.parent / "src" / "Relight.Cli" / "Terminal" / "emblem.txt"
        lines = emblem(columns)
        target.write_text("\n".join(lines) + "\n", encoding="ascii")
        print(f"wrote {target.name}: {len(lines)} rows of up to {max(len(line) for line in lines)} characters")
        return
    images = [render(size) for size in SIZES]
    out = bytearray(struct.pack("<HHH", 0, 1, len(images)))
    offset = 6 + 16 * len(images)
    for size, image in zip(SIZES, images):
        out += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(image), offset)
        offset += len(image)
    for image in images:
        out += image
    target = Path(__file__).resolve().parent.parent / "assets" / "relight.ico"
    target.parent.mkdir(exist_ok=True)
    target.write_bytes(bytes(out))
    print(f"wrote {target.name}: {len(out)} bytes, sizes {SIZES}")


if __name__ == "__main__":
    main()
