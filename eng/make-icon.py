#!/usr/bin/env python3
"""Draws Relight's emblem, the Star Forge, and writes assets/relight.ico and the start screen's emblem.

The Star Forge (the ancient factory at the end of the game, drawn as a generic shape): a blazing core caged by a
ring and eight radiating arms, with a soft halo. One brightness function below is the only source of the shape:
the icon colours it in blue on a dark tile, and --ascii turns it into characters for the start screen.
Original artwork, made by this script and nothing else: no fonts, no images from elsewhere.
Run it again only to change the icon:  python3 eng/make-icon.py
The start screen's emblem:              python3 eng/make-icon.py --ascii 44 21
"""
import math
import struct
import sys
import zlib
from pathlib import Path

SIZES = (16, 24, 32, 48, 64, 256)
SAMPLES = 4  # each pixel or character cell is the average of 4x4 points, for smooth edges

TILE = (10, 14, 24)
# The start screen's blue ramp (Views.cs): dim, mid, bright, near white, at a quarter of brightness apart.
BLUES = ((27, 53, 86), (47, 109, 179), (79, 168, 245), (223, 243, 255))

ARMS = 8
CORE_RADIUS = 0.20
CAGE_RADIUS = 0.52
CAGE_WIDTH = 0.07
ARM_START, ARM_END = 0.10, 0.95
ARM_WIDTH_ROOT, ARM_WIDTH_TIP = 0.10, 0.055
HALO_REACH = 0.90


def brightness(x: float, y: float) -> float:
    """How bright the Star Forge is at a point, 0 to 1. The centre is (0, 0); the arms reach about 0.95."""
    distance = math.hypot(x, y)
    angle = math.atan2(y, x)
    step = 2 * math.pi / ARMS
    off_axis = angle - round(angle / step) * step       # angle to the nearest arm
    across = abs(distance * math.sin(off_axis))           # distance from that arm's middle line
    along = distance * math.cos(off_axis)                 # distance along it from the centre
    value = 0.0
    # The core: white-hot in the middle.
    if distance < CORE_RADIUS:
        value = 0.70 + 0.30 * (1.0 - distance / CORE_RADIUS) ** 0.7
    # The furnace inside the cage: a mid-tone fill that dims towards the ring, so the centre carries weight.
    if distance < CAGE_RADIUS:
        value = max(value, 0.62 - 0.36 * (distance / CAGE_RADIUS) ** 1.4)
    # The cage: a ring brighter than the fill on either side of it.
    ring = 1.0 - abs(distance - CAGE_RADIUS) / CAGE_WIDTH
    if ring > 0:
        value = max(value, 0.60 * min(1.0, ring * 1.8))
    # Eight arms: beams with crisp edges and a brighter spine, narrowing and dimming outwards.
    if ARM_START < along < ARM_END:
        t = (along - ARM_START) / (ARM_END - ARM_START)
        width = ARM_WIDTH_ROOT + (ARM_WIDTH_TIP - ARM_WIDTH_ROOT) * t
        if across < width:
            spine = min(1.0, 2.0 * (1.0 - across / width))
            value = max(value, (0.84 - 0.36 * t) * (0.70 + 0.30 * spine))
    # A soft halo outside the cage, so it reads as lit.
    if distance < HALO_REACH:
        fade = 1.0 - max(0.0, distance - 0.74) / (HALO_REACH - 0.74)
        value = max(value, 0.40 * math.exp(-max(0.0, distance - CAGE_RADIUS) / 0.34) * fade)
    return value


def blue(value: float) -> tuple[float, float, float]:
    """The ramp's colour at a brightness: the dark tile at 0, then the four blues a quarter apart."""
    stops = (TILE, *BLUES)
    position = max(0.0, min(1.0, value)) * (len(stops) - 1)
    low = min(int(position), len(stops) - 2)
    part = position - low
    return tuple(stops[low][i] + (stops[low + 1][i] - stops[low][i]) * part for i in range(3))


def colour_at(x: float, y: float) -> tuple[float, float, float, float]:
    """Colour and opacity at a point of the unit square: the Star Forge on a rounded dark tile."""
    radius = 0.22
    dx = max(abs(x - 0.5) - (0.5 - radius), 0.0)
    dy = max(abs(y - 0.5) - (0.5 - radius), 0.0)
    if math.hypot(dx, dy) > radius:
        return (0.0, 0.0, 0.0, 0.0)
    return (*blue(brightness((x - 0.5) * 2.15, (y - 0.5) * 2.15)), 1.0)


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


def emblem(columns: int, rows: int) -> list[str]:
    """The Star Forge as rows of characters, its arm tips on the edges of the grid.

    A terminal cell is about twice as tall as it is wide, so a grid of about two columns per row (44 x 21) keeps the
    shape round on screen to within a few percent.
    """
    cells = []
    for row in range(rows):
        line = []
        for column in range(columns):
            total = 0.0
            for sy in range(SAMPLES):
                for sx in range(SAMPLES):
                    x = (2.0 * (column + (sx + 0.5) / SAMPLES) / columns - 1.0) * ARM_END
                    y = (2.0 * (row + (sy + 0.5) / SAMPLES) / rows - 1.0) * ARM_END
                    total += brightness(x, y)
            value = total / (SAMPLES * SAMPLES)
            line.append(RAMP[min(len(RAMP) - 1, int(value * len(RAMP)))])
        cells.append(line)
    # No stray characters: one with only blanks around it is dropped.
    for row in range(rows):
        for column in range(columns):
            neighbours = [cells[r][c] for r in range(max(0, row - 1), min(rows, row + 2))
                          for c in range(max(0, column - 1), min(columns, column + 2)) if (r, c) != (row, column)]
            if all(n == " " for n in neighbours):
                cells[row][column] = " "
    lines = ["".join(line).rstrip() for line in cells]
    while lines and not lines[0]:
        lines.pop(0)
    while lines and not lines[-1]:
        lines.pop()
    return lines


def main() -> None:
    if "--ascii" in sys.argv:
        at = sys.argv.index("--ascii")
        columns = int(sys.argv[at + 1])
        rows = int(sys.argv[at + 2]) if len(sys.argv) > at + 2 else columns // 2 - 1  # odd for 44: one middle row
        target = Path(__file__).resolve().parent.parent / "src" / "Relight.Cli" / "Terminal" / "emblem.txt"
        lines = emblem(columns, rows)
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
