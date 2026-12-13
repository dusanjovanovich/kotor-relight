#!/usr/bin/env python3
"""Draws Relight's emblem and writes assets/relight.ico and the start screen's emblems.

Two shapes, each one brightness function and the only source of that shape:
- forge (the default): the Star Forge (the ancient factory at the end of the game, drawn as a generic shape), a
  white-hot core inside an open cage: a crisp inner ring and eight separate arms with dark space between them,
  their tips fading outwards, and a soft halo at the ring. The icon is drawn from it.
- eclipse (kept as a backup): a total eclipse, a dark disc with a blazing rim, an inner corona and eight soft
  rays, the long ones level and upright.
The icon colours the default shape in blue on a dark tile; --ascii turns a shape into characters for the start
screen. Which emblem the start screen shows is one constant in src/Relight.Cli/Terminal/Views.cs
(Emblem.Shown); to make the icon from the eclipse instead, change ICON_SHAPE below.
Original artwork, made by this script and nothing else: no fonts, no images from elsewhere.
Run it again only to change the icon:  python3 eng/make-icon.py
The start screen's emblems:             python3 eng/make-icon.py --ascii 44 21 --shape forge   (or --shape eclipse)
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
REACH = 0.95  # how far the longest arms reach; the character grid is scaled so their tips touch its edges


def _arm_coordinates(x: float, y: float) -> tuple[float, float, float]:
    """Distance from the centre, distance from the nearest of the eight arms' middle lines, and distance along it."""
    distance = math.hypot(x, y)
    angle = math.atan2(y, x)
    step = 2 * math.pi / ARMS
    off_axis = angle - round(angle / step) * step
    return distance, abs(distance * math.sin(off_axis)), distance * math.cos(off_axis)


def forge(x: float, y: float) -> float:
    """How bright the Star Forge is at a point, 0 to 1. The centre is (0, 0); the arms reach about 0.97."""
    distance, across, along = _arm_coordinates(x, y)
    cage = 0.54
    value = 0.0
    # The core: white-hot only in the very middle.
    if distance < 0.20:
        value = 0.66 + 0.34 * (1.0 - distance / 0.20) ** 1.0
    # Inside the cage a dim glow, so the core sits in light but the cage stays open.
    if distance < cage:
        value = max(value, 0.22 * (1.0 - 0.3 * distance / cage))
    # The inner ring: thin and crisp.
    ring = 1.0 - abs(distance - cage) / 0.045
    if ring > 0:
        value = max(value, 0.66 * min(1.0, ring * 1.6))
    # Eight separate arms: beams with a brighter spine, narrowing and fading towards their tips.
    if 0.28 < along < 0.97:
        t = (along - 0.28) / (0.97 - 0.28)
        width = 0.065 - 0.025 * t
        if across < width:
            spine = min(1.0, 2.0 * (1.0 - across / width))
            fade_in = min(1.0, (along - 0.28) / 0.12)  # the arms grow out of the dark around the core
            value = max(value, (0.80 - 0.42 * t) * (0.68 + 0.32 * spine) * (0.5 + 0.5 * fade_in))
    # A soft halo just outside the ring, gone before the arms' middles: the space between the arms stays dark.
    if distance > cage:
        value = max(value, 0.22 * math.exp(-(distance - cage) / 0.10))
    return value


def eclipse(x: float, y: float) -> float:
    """How bright the eclipse is at a point, 0 to 1. The centre is (0, 0); the rays reach about 0.95.

    A total eclipse: a dark disc (the moon) with a blazing rim where the sun's light just reaches round it, an inner
    corona that glows out from the rim, and eight soft rays, the long ones level and upright, fading as they go.
    """
    distance, across, along = _arm_coordinates(x, y)
    disc, rim_middle = 0.46, 0.505
    if distance < disc:
        return 0.0  # the moon: no light at all
    value = 0.0
    # The blazing rim: full brightness in a band just outside the disc, falling off quickly on both sides.
    rim = abs(distance - rim_middle)
    if rim < 0.045:
        value = 1.0
    elif rim < 0.095:
        value = 1.0 - (rim - 0.045) / 0.05
    # The inner corona: a glow out from the rim, gone before the rays' middles.
    value = max(value, 0.55 * math.exp(-(distance - rim_middle) / 0.17))
    # Eight soft rays: no hard edge, a broad glow across that narrows and dims outwards. The level and upright ones
    # reach the edges of the grid; the slanting ones end sooner.
    level = round(math.atan2(y, x) / (math.pi / 4)) % 2 == 0
    end = 1.04 if level else 0.88
    if rim_middle < along < end:
        t = (along - rim_middle) / (end - rim_middle)
        width = 0.085 - 0.04 * t
        value = max(value, 0.66 * (1.0 - t) ** 0.6 * math.exp(-((across / width) ** 2)))
    return value


SHAPES = {"forge": forge, "eclipse": eclipse}
ICON_SHAPE = "forge"


def blue(value: float) -> tuple[float, float, float]:
    """The ramp's colour at a brightness: the dark tile at 0, then the four blues a quarter apart."""
    stops = (TILE, *BLUES)
    position = max(0.0, min(1.0, value)) * (len(stops) - 1)
    low = min(int(position), len(stops) - 2)
    part = position - low
    return tuple(stops[low][i] + (stops[low + 1][i] - stops[low][i]) * part for i in range(3))


def colour_at(x: float, y: float) -> tuple[float, float, float, float]:
    """Colour and opacity at a point of the unit square: the icon's shape on a rounded dark tile."""
    radius = 0.22
    dx = max(abs(x - 0.5) - (0.5 - radius), 0.0)
    dy = max(abs(y - 0.5) - (0.5 - radius), 0.0)
    if math.hypot(dx, dy) > radius:
        return (0.0, 0.0, 0.0, 0.0)
    return (*blue(SHAPES[ICON_SHAPE]((x - 0.5) * 2.15, (y - 0.5) * 2.15)), 1.0)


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


def emblem(columns: int, rows: int, shape=forge) -> list[str]:
    """A shape as rows of characters, its arm tips on the edges of the grid.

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
                    x = (2.0 * (column + (sx + 0.5) / SAMPLES) / columns - 1.0) * REACH
                    y = (2.0 * (row + (sy + 0.5) / SAMPLES) / rows - 1.0) * REACH
                    total += shape(x, y)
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
        rows = int(sys.argv[at + 2]) if len(sys.argv) > at + 2 and sys.argv[at + 2].isdigit() else columns // 2 - 1  # odd for 44
        name = sys.argv[sys.argv.index("--shape") + 1] if "--shape" in sys.argv else "forge"
        target = Path(__file__).resolve().parent.parent / "src" / "Relight.Cli" / "Terminal" / f"emblem-{name}.txt"
        lines = emblem(columns, rows, SHAPES[name])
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
