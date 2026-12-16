#!/usr/bin/env python3
"""Reads the game's interface files and writes the loader's list of panels (ADR 0019).

    python3 -I eng/gui-census.py <game folder> --header native/loader/ui_census.h [--report <path.md>]
    python3 -I eng/gui-census.py --self-test

Reads, and never writes, in the game folder: chitin.key, the BIF that holds the .gui files (data/gui.bif),
patch.erf (its copy of a panel wins over the BIF's) and dialog.tlk (to tell which controls show text).
Override is only listed: a .gui there is a mod's, not the game's; it is named and not used.
Writes only the header and the report: panel names and numbers, never a byte of the game's files.
Standard library only. All formats are little-endian: KEY V1, BIFF V1, ERF V1.0, GFF V3.2, TLK V3.0.
--self-test builds made-up files of each format in a temporary folder and checks the readers, the
classification and the header; it needs no game files.
"""
import argparse
import datetime
import os
import re
import struct
import sys
import tempfile

TYPE_GUI = 2047  # the resource type of a .gui file (the Aurora resource type table)
NAME = re.compile(r"[a-z0-9_]{1,16}\Z")
SHORT = range(-32768, 32768)
LEFT_ALONE_BY_NAME = ("fade", "ntscpat")

# The panel kinds, as the header names them. Numbers are the loader's (ADR 0019); never renumber.
KINDS = (
    ("RL_UI_MENU", 1, "full-screen, 0,0,640,480"),
    ("RL_UI_POPUP", 2, "smaller, placed in the 640x480 frame at its own LEFT,TOP"),
    ("RL_UI_MAINMENU", 3, "800x600"),
    ("RL_UI_HUD", 4, "a HUD layout (mipc*, mi8x6, maininterface)"),
    ("RL_UI_TOOLTIP", 5, "a full-size panel holding one label"),
    ("RL_UI_LEAVE", 6, "no font (or not a panel the scaler should touch): left alone"),
)
MENU, POPUP, MAINMENU, HUD, TOOLTIP, LEAVE = (k[0] for k in KINDS)


class CensusError(Exception):
    """A file that is not what it should be, or a result that cannot go into the header."""


# ----------------------------------------------------------------------------- reading bytes

def unpack(fmt, data, off, what):
    size = struct.calcsize(fmt)
    if off < 0 or off + size > len(data):
        raise CensusError("%s: cut short (needs bytes %d to %d, has %d)" % (what, off, off + size, len(data)))
    return struct.unpack_from(fmt, data, off)


def take(data, off, n, what):
    if off < 0 or n < 0 or off + n > len(data):
        raise CensusError("%s: cut short (needs bytes %d to %d, has %d)" % (what, off, off + n, len(data)))
    return data[off:off + n]


def text(raw, what):
    try:
        return raw.split(b"\0", 1)[0].decode("ascii")
    except UnicodeDecodeError:
        raise CensusError("%s: a name that is not ASCII" % what) from None


def magic(data, expected, what):
    if data[:len(expected)] != expected:
        raise CensusError("%s: not a %s file" % (what, expected.decode().strip()))


def read_key(data, what="chitin.key"):
    """chitin.key -> (bif file names, [(resref, type, bif index, resource index)])."""
    magic(data, b"KEY V1  ", what)
    bif_count, key_count, off_files, off_keys = unpack("<4I", data, 8, what)
    bifs = []
    for i in range(bif_count):
        _size, name_off, name_len, _drives = unpack("<IIHH", data, off_files + 12 * i, what)
        bifs.append(text(take(data, name_off, name_len, what), what).replace("\\", "/"))
    keys = []
    for i in range(key_count):
        o = off_keys + 22 * i
        resref = text(take(data, o, 16, what), what).lower()
        rtype, resid = unpack("<HI", data, o + 16, what)
        keys.append((resref, rtype, resid >> 20, resid & 0xFFFFF))
    return bifs, keys


def read_bif(data, what):
    """A BIFF V1 archive -> a function giving the bytes of the resource at an index."""
    magic(data, b"BIFFV1  ", what)
    count, _fixed, table = unpack("<3I", data, 8, what)

    def resource(index):
        if index >= count:
            raise CensusError("%s: no resource %d (has %d)" % (what, index, count))
        _resid, off, size, _rtype = unpack("<4I", data, table + 16 * index, what)
        return take(data, off, size, what)

    take(data, table, 16 * count, what)
    return resource


def read_erf(data, what):
    """An ERF V1.0 archive -> [(resref, type, bytes)]."""
    if data[4:8] != b"V1.0" or data[:4] not in (b"ERF ", b"MOD "):
        raise CensusError("%s: not an ERF V1.0 file" % what)
    _langs, _loc_size, count, _off_loc, off_keys, off_res = unpack("<6I", data, 8, what)
    out = []
    for i in range(count):
        resref = text(take(data, off_keys + 24 * i, 16, what), what).lower()
        _resid, rtype, _unused = unpack("<IHH", data, off_keys + 24 * i + 16, what)
        off, size = unpack("<II", data, off_res + 8 * i, what)
        out.append((resref, rtype, take(data, off, size, what)))
    return out


def read_tlk(data, what="dialog.tlk"):
    """dialog.tlk -> a function telling whether a string reference has text."""
    magic(data, b"TLK V3.0", what)
    _language, count, strings = unpack("<3I", data, 8, what)
    take(data, 20, 40 * count, what)

    def has_text(strref):
        if strref < 0 or strref >= count:
            return False
        o = 20 + 40 * strref
        flags = unpack("<I", data, o, what)[0]
        off, size = unpack("<II", data, o + 28, what)
        return bool(flags & 1) and take(data, strings + off, size, what).strip(b"\0 ") != b""

    return has_text


GFF_SIMPLE = {0: "<B", 1: "<b", 2: "<H", 3: "<h", 4: "<I", 5: "<i", 8: "<f"}
GFF_SKIPPED = {6: 8, 7: 8, 9: 8, 16: 16, 17: 12}  # 64-bit numbers and vectors: not needed, only sized


def read_gff(data, what):
    """A GFF V3.2 .gui -> its top struct, as a dict label -> value. A struct is a dict, a list a list of
    dicts, a CExoString a str, a ResRef a lower-case str, a CExoLocString its string reference."""
    if data[:8] != b"GUI V3.2":
        raise CensusError("%s: not a GUI V3.2 file" % what)
    (s_off, s_cnt, f_off, f_cnt, l_off, l_cnt, fd_off, fd_size,
     fi_off, fi_size, li_off, li_size) = unpack("<12I", data, 8, what)
    for off, size in ((s_off, 12 * s_cnt), (f_off, 12 * f_cnt), (l_off, 16 * l_cnt),
                      (fd_off, fd_size), (fi_off, fi_size), (li_off, li_size)):
        take(data, off, size, what)
    if s_cnt == 0:
        raise CensusError("%s: no structs" % what)

    def field(index, depth):
        if index >= f_cnt:
            raise CensusError("%s: field %d of %d" % (what, index, f_cnt))
        ftype, label_index, value = unpack("<3I", data, f_off + 12 * index, what)
        if label_index >= l_cnt:
            raise CensusError("%s: label %d of %d" % (what, label_index, l_cnt))
        label = text(take(data, l_off + 16 * label_index, 16, what), what)
        p = fd_off + value
        if ftype in GFF_SIMPLE:
            fmt = GFF_SIMPLE[ftype]  # stored in the field itself, in its low bytes
            return label, struct.unpack(fmt, struct.pack("<I", value)[:struct.calcsize(fmt)])[0]
        if ftype in GFF_SKIPPED:
            take(data, p, GFF_SKIPPED[ftype], what)
            return label, None
        if ftype == 10:
            n = unpack("<I", data, p, what)[0]
            return label, take(data, p + 4, n, what).decode("cp1252", "replace")
        if ftype == 11:
            n = unpack("<B", data, p, what)[0]
            return label, text(take(data, p + 1, n, what), what).lower()
        if ftype == 12:
            return label, unpack("<iii", data, p, what)[1]
        if ftype == 13:
            take(data, p + 4, unpack("<I", data, p, what)[0], what)
            return label, None
        if ftype == 14:
            return label, read_struct(value, depth + 1)
        if ftype == 15:
            n = unpack("<I", data, li_off + value, what)[0]
            items = unpack("<%dI" % n, data, li_off + value + 4, what)
            return label, [read_struct(i, depth + 1) for i in items]
        if ftype == 18:
            return label, unpack("<I", data, p + 4, what)[0]
        raise CensusError("%s: unknown field type %d" % (what, ftype))

    def read_struct(index, depth):
        if depth > 32:
            raise CensusError("%s: structs nested deeper than 32" % what)
        if index >= s_cnt:
            raise CensusError("%s: struct %d of %d" % (what, index, s_cnt))
        _stype, value, count = unpack("<3I", data, s_off + 12 * index, what)
        indices = [value] if count == 1 else unpack("<%dI" % count, data, fi_off + value, what) if count else []
        return dict(field(i, depth) for i in indices)

    return read_struct(0, 0)


# ----------------------------------------------------------------------------- the game folder

def find(folder, relative):
    """A file in the game folder, its name matched without regard to case (the game is Windows')."""
    path = folder
    for part in relative.replace("\\", "/").split("/"):
        names = os.listdir(path) if os.path.isdir(path) else []
        match = [n for n in names if n.lower() == part.lower()]
        if not match:
            return None
        path = os.path.join(path, match[0])
    return path if os.path.isfile(path) else None


def read_file(folder, relative, files_read):
    path = find(folder, relative)
    if path is None:
        raise CensusError("%s: not found in the game folder" % relative)
    with open(path, "rb") as f:
        data = f.read()
    files_read.append((relative, len(data)))
    return data


def gui_panel(name, source, data, has_text):
    """A .gui -> the panel's numbers: rectangle, every control (PROTOITEM and SCROLLBAR included),
    the controls that show text in the file, and the fonts named."""
    what = "%s.gui (%s)" % (name, source)
    root = read_gff(data, what)
    controls = []

    def visit(node):
        controls.append(node)
        for sub in ("PROTOITEM", "SCROLLBAR"):
            if isinstance(node.get(sub), dict):
                visit(node[sub])
        for child in node.get("CONTROLS") or []:
            visit(child)

    for top in root.get("CONTROLS") or []:
        visit(top)
    extent = root.get("EXTENT")
    rect = tuple(extent.get(k) for k in ("LEFT", "TOP", "WIDTH", "HEIGHT")) if isinstance(extent, dict) else ()
    if len(rect) != 4 or not all(isinstance(v, int) for v in rect):
        raise CensusError("%s: the panel has no EXTENT of four whole numbers" % what)
    texts, fonts = 0, set()
    for c in controls:
        t = c.get("TEXT") if isinstance(c.get("TEXT"), dict) else {}
        if t.get("FONT"):
            fonts.add(t["FONT"])
        strref = t.get("STRREF")
        if (isinstance(strref, int) and has_text(strref)) or (isinstance(t.get("TEXT"), str) and t["TEXT"].strip()):
            texts += 1
    return {"name": name, "source": source, "rect": rect, "controls": len(controls), "texts": texts,
            "fonts": sorted(fonts)}


def classify(p):
    """The panel's kind and why. A panel no control of which names a font is left alone first; then
    the families by name, each at the size its kind says; then by rectangle. A panel that names a
    font but has no text in the file gets its kind all the same: its text is probably set at run time
    (the conversation box, bark bubbles, the credits; inferred, not read from the game's code), and
    enlarged fonts in a box of the original size are exactly the blank labels of the rc.8 test
    (ADR 0019)."""
    name, (left, top, width, height) = p["name"], p["rect"]
    if name in LEFT_ALONE_BY_NAME:
        return LEAVE, "listed by name: left alone"
    if not p["fonts"]:
        return LEAVE, "no control names a font"
    if width <= 0 or height <= 0:
        return LEAVE, "a rectangle without area"
    kind, why = classify_named(p, name, left, top, width, height)
    if p["texts"] == 0 and kind != LEAVE:
        why = "no text in the file: its text is probably set at run time"
    return kind, why


def classify_named(p, name, left, top, width, height):
    """The families by name, each at the size its kind says; then by rectangle."""
    at_origin = (left, top) == (0, 0)
    if name.startswith("mainmenu"):
        return (MAINMENU, "") if at_origin and (width, height) == (800, 600) else (LEAVE, "a main menu, not 800x600")
    if name.startswith("mipc") or re.fullmatch(r"mi\d+x\d+", name) or name == "maininterface":
        return (HUD, "") if at_origin else (LEAVE, "a HUD layout not at 0,0")
    if name.startswith("tooltip"):
        return (TOOLTIP, "") if at_origin and p["controls"] == 1 else (LEAVE, "a tooltip, not one label at 0,0")
    if p["rect"] == (0, 0, 640, 480):
        return MENU, ""
    if left >= 0 and top >= 0 and left + width <= 640 and top + height <= 480:
        return POPUP, ""
    return LEAVE, "not inside the 640x480 frame"


def census(folder):
    """The panels in effect (patch.erf's copy winning), the BIF copies it replaces, and what was read."""
    files_read = []
    bifs, keys = read_key(read_file(folder, "chitin.key", files_read))
    has_text = read_tlk(read_file(folder, "dialog.tlk", files_read))
    bif_panels, opened = {}, {}
    for resref, rtype, bif, index in keys:
        if rtype != TYPE_GUI:
            continue
        if bif >= len(bifs):
            raise CensusError("chitin.key: %s.gui is in BIF %d, which the key does not list" % (resref, bif))
        if bifs[bif] not in opened:
            opened[bifs[bif]] = read_bif(read_file(folder, bifs[bif], files_read), bifs[bif])
        if resref in bif_panels:
            raise CensusError("chitin.key: %s.gui is listed twice" % resref)
        bif_panels[resref] = gui_panel(resref, os.path.basename(bifs[bif]), opened[bifs[bif]](index), has_text)
    patch_panels = {}
    if find(folder, "patch.erf"):
        for resref, rtype, data in read_erf(read_file(folder, "patch.erf", files_read), "patch.erf"):
            if rtype == TYPE_GUI:
                if resref in patch_panels:
                    raise CensusError("patch.erf: %s.gui is in it twice" % resref)
                patch_panels[resref] = gui_panel(resref, "patch.erf", data, has_text)
    effective = dict(bif_panels, **patch_panels)
    for p in effective.values():
        p["kind"], p["why"] = classify(p)
    override = find_override_gui(folder)
    return {"panels": [effective[n] for n in sorted(effective)],
            "replaced": [bif_panels[n] for n in sorted(bif_panels) if n in patch_panels],
            "bif_count": len(bif_panels), "patch_count": len(patch_panels),
            "bifs": sorted(os.path.basename(b) for b in opened), "files": files_read, "override": override}


def find_override_gui(folder):
    for name in os.listdir(folder):
        if name.lower() == "override" and os.path.isdir(os.path.join(folder, name)):
            return sorted(n for n in os.listdir(os.path.join(folder, name)) if n.lower().endswith(".gui"))
    return []


# ----------------------------------------------------------------------------- writing

def header(result, date):
    rows = []
    for p in result["panels"]:
        if not NAME.match(p["name"]):
            raise CensusError("panel name %r: not 1 to 16 characters of a-z, 0-9 and _" % p["name"])
        if not all(v in SHORT for v in p["rect"]):
            raise CensusError("panel %s: a rectangle that does not fit a short: %r" % (p["name"], p["rect"]))
        rows.append(p)
    if [p["name"] for p in rows] != sorted(p["name"] for p in rows):
        raise CensusError("the panels are not sorted by name")
    sources = ", ".join(result["bifs"]) or "no BIF"
    out = [
        "/* The game's interface panels, as the loader's interface code may know them (ADR 0019).",
        " * Generated by eng/gui-census.py from the game's own interface files (%s, with patch.erf" % sources,
        " * winning) on %s: names and rectangles only. Do not edit: run the tool again. */" % date,
        "#ifndef RELIGHT_UI_CENSUS_H",
        "#define RELIGHT_UI_CENSUS_H",
    ]
    for macro, number, meaning in KINDS:
        out.append(("#define %s %d" % (macro, number)).ljust(28) + "/* %s */" % meaning)
    out.append("struct rl_ui_rule { const char *name; unsigned char kind; short left, top, width, height; };")
    out.append("static const struct rl_ui_rule rl_ui_census[] = {")
    cells = ["    { \"%s\", %s, %d, %d, %d, %d }," % ((p["name"], p["kind"]) + p["rect"]) for p in rows]
    width = max((len(c) for c in cells), default=0) + 1
    for cell, p in zip(cells, rows):
        note = "%d control%s" % (p["controls"], "" if p["controls"] == 1 else "s")
        out.append(cell.ljust(width) + "/* %s */" % (note + ("; " + p["why"] if p["why"] else "")))
    out += ["};", "#define RL_UI_CENSUS_COUNT (sizeof rl_ui_census / sizeof rl_ui_census[0])", "#endif", ""]
    return "\n".join(out)


def table(head, rows):
    rows = [[str(v) for v in r] for r in rows]
    width = [max([len(h)] + [len(r[i]) for r in rows]) for i, h in enumerate(head)]
    line = lambda r: "| " + " | ".join(v.ljust(width[i]) for i, v in enumerate(r)) + " |"  # noqa: E731
    return "\n".join([line(head), "|" + "|".join("-" * (w + 2) for w in width) + "|"] + [line(r) for r in rows])


def report(result, date):
    panels = result["panels"]
    rect = lambda r: "%d,%d %dx%d" % r  # noqa: E731
    kind = lambda k: k[len("RL_UI_"):].lower()  # noqa: E731
    out = ["# Interface census", "",
           "Generated by `eng/gui-census.py` on %s. Names and numbers only; the game's files were read, not"
           " copied." % date,
           "", "Files read (name, bytes):", "", table(["file", "bytes"], result["files"]), "",
           "Override: %s." % (", ".join(result["override"]) + " (a mod's .gui files: not used)"
                              if result["override"] else "no .gui file"), "",
           "%d panels in the BIF, %d in patch.erf (%d replace a BIF copy); %d in effect, one header row each." %
           (result["bif_count"], result["patch_count"], len(result["replaced"]), len(panels)), "",
           table(["kind", "panels"], [[kind(k), sum(1 for p in panels if p["kind"] == k)] for k, _, _ in KINDS]),
           "", "## Panels in effect", "",
           "Controls: every control, PROTOITEM and SCROLLBAR included. Text: controls with a string reference that"
           " has text in dialog.tlk, or text of their own.", "",
           table(["panel", "source", "rectangle", "kind", "controls", "text", "fonts", "why"],
                 [[p["name"], p["source"], rect(p["rect"]), kind(p["kind"]), p["controls"], p["texts"],
                   " ".join(p["fonts"]) or "-", p["why"] or "-"] for p in panels]), "",
           "## BIF copies patch.erf replaces (not used by the game)", "",
           table(["panel", "rectangle", "controls", "text"],
                 [[p["name"], rect(p["rect"]), p["controls"], p["texts"]] for p in result["replaced"]]), "",
           "## Text only at run time", "",
           "No text in the file, but a font: enlarged like the rest of their kind. Check these with `observe`.", "",
           table(["panel", "kind", "rectangle", "controls", "fonts"],
                 [[p["name"], p["kind"], rect(p["rect"]), p["controls"], " ".join(p["fonts"])]
                  for p in panels if p["kind"] != LEAVE and p["texts"] == 0]), "",
           "## Left alone although a control names a font", "",
           table(["panel", "rectangle", "controls", "fonts", "why"],
                 [[p["name"], rect(p["rect"]), p["controls"], " ".join(p["fonts"]), p["why"]]
                  for p in panels if p["kind"] == LEAVE and p["fonts"]]), ""]
    return "\n".join(out)


def write(path, content):
    with open(path, "w", encoding="ascii", newline="\n") as f:
        f.write(content)


def main(argv):
    parser = argparse.ArgumentParser(prog="gui-census.py", description=__doc__.split("\n\n")[0])
    parser.add_argument("game", nargs="?", help="the game folder (read only)")
    parser.add_argument("--header", help="the C header to write")
    parser.add_argument("--report", help="a markdown report to write")
    parser.add_argument("--date", default=datetime.date.today().isoformat(), help="the date written (YYYY-MM-DD)")
    parser.add_argument("--self-test", action="store_true", help="check the tool on made-up files")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.game or not args.header:
        parser.error("give the game folder and --header (or --self-test)")
    # Compared case-blind, as Windows and macOS compare folder names: GAME/x.h is inside game/.
    game = os.path.realpath(args.game).casefold()
    for out in (args.header, args.report):
        if out and os.path.commonpath([game, os.path.realpath(out).casefold()]) == game:
            parser.error("%s is inside the game folder: the tool never writes there" % out)
    try:
        result = census(args.game)
        h = header(result, args.date)
        r = report(result, args.date) if args.report else None
    except (CensusError, OSError) as e:
        print("gui-census: %s" % e, file=sys.stderr)
        return 2
    if result["override"]:
        print("gui-census: Override holds %d .gui file(s), not used: %s" %
              (len(result["override"]), ", ".join(result["override"])), file=sys.stderr)
    write(args.header, h)
    if r is not None:
        write(args.report, r)
    print("gui-census: %d panels -> %s" % (len(result["panels"]), args.header))
    return 0


# ----------------------------------------------------------------------------- self-test: made-up files

def make_gff(root):
    """A GUI V3.2 file from {label: (type, value)}; types 4 DWORD, 5 INT, 10 CExoString, 11 ResRef,
    14 struct (a dict like root), 15 list (of such dicts)."""
    structs, fields, labels = [], [], []
    field_data, field_indices, list_indices = bytearray(), bytearray(), bytearray()

    def add_struct(d):
        index = len(structs)
        structs.append(None)
        ids = [add_field(label, ftype, value) for label, (ftype, value) in d.items()]
        if len(ids) == 1:
            structs[index] = (0, ids[0], 1)
        else:
            structs[index] = (0, len(field_indices), len(ids))
            field_indices.extend(struct.pack("<%dI" % len(ids), *ids))
        return index

    def add_field(label, ftype, value):
        if label not in labels:
            labels.append(label)
        index = len(fields)
        fields.append(None)
        if ftype == 4:
            v = value
        elif ftype == 5:
            v = struct.unpack("<I", struct.pack("<i", value))[0]
        elif ftype in (10, 11):
            raw = value.encode("ascii")
            v = len(field_data)
            field_data.extend((struct.pack("<I", len(raw)) if ftype == 10 else bytes([len(raw)])) + raw)
        elif ftype == 14:
            v = add_struct(value)
        elif ftype == 15:
            v = len(list_indices)
            list_indices.extend(bytes(4 + 4 * len(value)))
            struct.pack_into("<I", list_indices, v, len(value))
            for i, item in enumerate(value):
                struct.pack_into("<I", list_indices, v + 4 + 4 * i, add_struct(item))
        else:
            raise ValueError(ftype)
        fields[index] = (ftype, labels.index(label), v)
        return index

    add_struct(root)
    blocks = [b"".join(struct.pack("<3I", *s) for s in structs), b"".join(struct.pack("<3I", *f) for f in fields),
              b"".join(label.encode().ljust(16, b"\0") for label in labels), bytes(field_data),
              bytes(field_indices), bytes(list_indices)]
    counts = [len(structs), len(fields), len(labels), len(field_data), len(field_indices), len(list_indices)]
    head, off = [], 56
    for block, count in zip(blocks, counts):
        head += [off, count]
        off += len(block)
    return b"GUI V3.2" + struct.pack("<12I", *head) + b"".join(blocks)


def control(left, top, width, height, strref=None, literal=None, font=None, **subs):
    c = {"CONTROLTYPE": (5, 4), "EXTENT": (14, {"LEFT": (5, left), "TOP": (5, top), "WIDTH": (5, width),
                                               "HEIGHT": (5, height)})}
    t = {}
    if font:
        t["FONT"] = (11, font)
    if strref is not None:
        t["STRREF"] = (4, strref)
    if literal is not None:
        t["TEXT"] = (10, literal)
    if t:
        c["TEXT"] = (14, t)
    for label, sub in subs.items():
        c[label] = (14, sub) if label in ("PROTOITEM", "SCROLLBAR") else (15, sub)
    return c


def gui(rect, *controls):
    root = {"TAG": (10, "panel"), "EXTENT": (14, dict(zip(("LEFT", "TOP", "WIDTH", "HEIGHT"),
                                                         ((5, v) for v in rect))))}
    if controls:
        root["CONTROLS"] = (15, list(controls))
    return make_gff(root)


def make_key(bifs, keys):
    names = b"".join(n.encode() + b"\0" for n in bifs)
    off_files, off_names = 64, 64 + 12 * len(bifs)
    off_keys = off_names + len(names)
    table, pos = b"", off_names
    for n in bifs:
        table += struct.pack("<IIHH", 0, pos, len(n) + 1, 1)
        pos += len(n) + 1
    entries = b"".join(r.encode().ljust(16, b"\0") + struct.pack("<HI", t, (b << 20) | i) for r, t, b, i in keys)
    head = b"KEY V1  " + struct.pack("<4I", len(bifs), len(keys), off_files, off_keys) + bytes(40)
    return head + table + names + entries


def make_bif(blobs):
    pos, table = 20 + 16 * len(blobs), b""
    for i, (rtype, blob) in enumerate(blobs):
        table += struct.pack("<4I", i, pos, len(blob), rtype)
        pos += len(blob)
    return b"BIFFV1  " + struct.pack("<3I", len(blobs), 0, 20) + table + b"".join(b for _, b in blobs)


def make_erf(items):
    off_keys = 160
    off_res = off_keys + 24 * len(items)
    pos = off_res + 8 * len(items)
    keys, res = b"", b""
    for i, (resref, rtype, blob) in enumerate(items):
        keys += resref.encode().ljust(16, b"\0") + struct.pack("<IHH", i, rtype, 0)
        res += struct.pack("<II", pos, len(blob))
        pos += len(blob)
    head = b"ERF V1.0" + struct.pack("<6I", 0, 0, len(items), off_keys, off_keys, off_res)
    return head.ljust(160, b"\0") + keys + res + b"".join(b for _, _, b in items)


def make_tlk(strings):
    entries, blob = b"", b""
    for s in strings:
        raw = s.encode("ascii")
        entries += struct.pack("<I", 1 if s else 0) + bytes(16) + struct.pack("<4If", 0, 0, len(blob), len(raw), 0)
        blob += raw
    return b"TLK V3.0" + struct.pack("<3I", 0, len(strings), 20 + len(entries)) + entries + blob


def self_test():
    failures = []

    def check(ok, message):
        if not ok:
            failures.append(message)

    label = lambda l, t, w, h: control(l, t, w, h, strref=0, font="dialogfont16x16")  # noqa: E731
    bif_guis = {
        "abmenu": gui((0, 0, 640, 480), label(10, 10, 100, 20)),
        "mainmenu": gui((0, 0, 640, 480), label(10, 10, 100, 24)),
        "confirm": gui((174, 210, 290, 87), control(-4, -6, 298, 99, literal="OK", font="dialogfont16x16")),
        "mipc28x6": gui((0, 0, 800, 600), control(0, 0, 200, 300, strref=2, PROTOITEM=label(0, 0, 200, 20),
                                                  SCROLLBAR=control(190, 0, 10, 300))),
        "mi8x6": gui((0, 0, 800, 600), label(-30, 500, 100, 20)),
        "maininterface": gui((0, 0, 640, 480), label(0, 400, 100, 20)),
        "tooltip6x4": gui((0, 0, 640, 480), label(0, 0, 146, 29)),
        "fade": gui((0, 0, 1600, 1200), label(0, 0, 1600, 1200)),
        "ntscpat": gui((0, 0, 640, 480)),
        "dialog": gui((48, 378, 544, 100), control(0, 0, 544, 100, strref=1, font="fnt_d16x16")),
        "offframe": gui((-20, -10, 300, 200), label(0, 0, 100, 20)),
        "nofont": gui((100, 100, 200, 100), control(0, 0, 50, 20, strref=0)),
        "noarea": gui((10, 10, 0, 50), label(0, 0, 10, 10)),
    }
    patch_guis = {
        "abmenu": gui((0, 0, 640, 480), label(10, 10, 100, 20), label(10, 40, 100, 20), control(0, 0, 5, 5)),
        "mainmenu": gui((0, 0, 800, 600), label(10, 10, 100, 24)),
        "sixteencharsname": gui((100, 100, 200, 100), label(0, 0, 50, 20)),
    }
    names = sorted(bif_guis)
    files = {
        "chitin.key": make_key(["data\\gui.bif"], [(n, TYPE_GUI, 0, i) for i, n in enumerate(names)]
                               + [("abmenu", 2022, 0, len(names))]),
        "data/gui.bif": make_bif([(TYPE_GUI, bif_guis[n]) for n in names] + [(2022, b"not a gui")]),
        "patch.erf": make_erf([(n, TYPE_GUI, b) for n, b in sorted(patch_guis.items())] + [("x", 3, b"tga")]),
        "dialog.tlk": make_tlk(["Hello", "", "Quests"]),
        "Override/mod.gui": b"a mod's file",
    }
    with tempfile.TemporaryDirectory(prefix="gui-census-") as folder:
        for relative, data in files.items():
            os.makedirs(os.path.dirname(os.path.join(folder, relative)), exist_ok=True)
            write_bytes(os.path.join(folder, relative), data)
        try:
            result = census(folder)
        except CensusError as e:
            failures.append("the made-up game folder was refused: %s" % e)
            result = None
        if result:
            got = {p["name"]: p for p in result["panels"]}
            expected = {
                "abmenu": (MENU, (0, 0, 640, 480), 3, "patch.erf"),
                "confirm": (POPUP, (174, 210, 290, 87), 1, "gui.bif"),
                "dialog": (POPUP, (48, 378, 544, 100), 1, "gui.bif"),
                "fade": (LEAVE, (0, 0, 1600, 1200), 1, "gui.bif"),
                "mainmenu": (MAINMENU, (0, 0, 800, 600), 1, "patch.erf"),
                "maininterface": (HUD, (0, 0, 640, 480), 1, "gui.bif"),
                "mi8x6": (HUD, (0, 0, 800, 600), 1, "gui.bif"),
                "mipc28x6": (HUD, (0, 0, 800, 600), 3, "gui.bif"),
                "ntscpat": (LEAVE, (0, 0, 640, 480), 0, "gui.bif"),
                "offframe": (LEAVE, (-20, -10, 300, 200), 1, "gui.bif"),
                "nofont": (LEAVE, (100, 100, 200, 100), 1, "gui.bif"),
                "noarea": (LEAVE, (10, 10, 0, 50), 1, "gui.bif"),
                "sixteencharsname": (POPUP, (100, 100, 200, 100), 1, "patch.erf"),
                "tooltip6x4": (TOOLTIP, (0, 0, 640, 480), 1, "gui.bif"),
            }
            check(sorted(got) == sorted(expected), "panels in effect: %s" % sorted(got))
            for name, (kind, rect, count, source) in expected.items():
                p = got.get(name)
                actual = p and (p["kind"], p["rect"], p["controls"], p["source"])
                check(actual == (kind, rect, count, source), "%s: expected %r, got %r" % (
                    name, (kind, rect, count, source), actual))
            check(got.get("abmenu", {}).get("texts") == 2, "abmenu: patch.erf's two labels with text")
            check(got.get("mipc28x6", {}).get("texts") == 2, "mipc28x6: the list and its row show text")
            check(got.get("dialog", {}).get("fonts") == ["fnt_d16x16"], "dialog: its font is named")
            check([p["name"] for p in result["replaced"]] == ["abmenu", "mainmenu"], "replaced BIF copies")
            check(result["override"] == ["mod.gui"], "Override's .gui is named")
            check((result["bif_count"], result["patch_count"]) == (13, 3), "counts per source")
            check(got.get("nofont", {}).get("why") == "no control names a font", "nofont: left alone for its missing font")
            check(got.get("noarea", {}).get("why") == "a rectangle without area", "noarea: left alone for its size")
            h = header(result, "2000-01-02")
            check(" * winning) on 2000-01-02: names and rectangles only. Do not edit: run the tool again. */" in h,
                  "header: the date line")
            check("(gui.bif, with patch.erf" in h, "header: the BIF's name")
            check("#define RL_UI_LEAVE 6       /* no font" in h, "header: the kind numbers")
            for row in ('    { "abmenu", RL_UI_MENU, 0, 0, 640, 480 },',
                        '    { "offframe", RL_UI_LEAVE, -20, -10, 300, 200 },',
                        '    { "sixteencharsname", RL_UI_POPUP, 100, 100, 200, 100 },'):
                check(row in h, "header: row %s" % row.strip())
            check('    { "dialog", RL_UI_POPUP, 48, 378, 544, 100 },' in h
                  and "/* 1 control; no text in the file: its text is probably set at run time */" in h,
                  "header: a text-less panel that names a font gets its kind")
            check("/* 3 controls */" in h and "/* 0 controls; listed by name: left alone */" in h,
                  "header: control counts in the comments")
            rows = [line.split('"')[1] for line in h.splitlines() if line.startswith('    { "')]
            check(rows == sorted(expected), "header: one row per panel, sorted: %s" % rows)
            check(h.endswith("#endif\n") and h.isascii(), "header: ASCII, ends with #endif")
            r = report(result, "2000-01-02")
            check("| dialog " in r and "mod.gui" in r, "report: the run-time text list and Override")

            for bad in ("abcdefghijklmnopq", "", "Upper", "a-b"):
                p = dict(result["panels"][0], name=bad)
                check(refused(lambda: header(dict(result, panels=[p]), "d")), "header accepted the name %r" % bad)
            p = dict(result["panels"][0], rect=(0, 0, 40000, 480))
            check(refused(lambda: header(dict(result, panels=[p]), "d")), "header accepted a rectangle past a short")

        # Every prefix of every file is either read whole or refused with a message: never a traceback.
        readers = {
            "chitin.key": lambda d: read_key(d),
            "data/gui.bif": lambda d: [read_bif(d, "gui.bif")(i) for i in range(len(names) + 1)],
            "patch.erf": lambda d: read_erf(d, "patch.erf"),
            "dialog.tlk": lambda d: [read_tlk(d)(i) for i in range(3)],
            "confirm.gui": lambda d: read_gff(d, "confirm.gui"),
        }
        samples = dict(files, **{"confirm.gui": bif_guis["confirm"]})
        for name, read in readers.items():
            data = samples[name]
            for cut in range(len(data)):
                outcome = attempt(lambda: read(data[:cut]))
                check(outcome in ("refused", "read"), "%s cut at %d: %s" % (name, cut, outcome))
            check(attempt(lambda: read(data[:len(data) // 2])) == "refused", "%s cut in half was read" % name)
            check(attempt(lambda: read(b"\xff" * len(data))) == "refused", "%s: garbage was read" % name)

        # The command itself: a broken file gives a message and exit code 2.
        write_bytes(os.path.join(folder, "chitin.key"), files["chitin.key"][:100])
        out = folder + "-out.h"     # next to the game folder: never inside it
        saved, sys.stderr = sys.stderr, Capture()
        try:
            code = main([folder, "--header", out])
            message = sys.stderr.text
        except Exception as e:  # noqa: BLE001 - the test reports any traceback as a failure
            code, message = None, "raised %s" % type(e).__name__
        finally:
            sys.stderr = saved
        check(code == 2 and "chitin.key: cut short" in message and not os.path.exists(out),
              "a cut chitin.key: exit %r, %r" % (code, message.strip()))

        # An output inside the game folder is refused before anything is read or written.
        inside = os.path.join(folder, "data", "out.h")
        saved, sys.stderr = sys.stderr, Capture()
        try:
            main([folder, "--header", inside])
            code = 0
        except SystemExit as e:
            code = e.code
        finally:
            message, sys.stderr = sys.stderr.text, saved
        check(code == 2 and "inside the game folder" in message and not os.path.exists(inside),
              "an output inside the game folder: exit %r, %r" % (code, message.strip()))
        # The same folder spelt in other letters: still inside.
        upper = os.path.join(os.path.dirname(folder), os.path.basename(folder).upper(), "data", "out.h")
        saved, sys.stderr = sys.stderr, Capture()
        try:
            main([folder, "--report", upper, "--header", os.path.join(os.path.dirname(folder), "elsewhere.h")])
            code = 0
        except SystemExit as e:
            code = e.code
        finally:
            message, sys.stderr = sys.stderr.text, saved
        check(code == 2 and "inside the game folder" in message,
              "an output inside the game folder in capitals: exit %r, %r" % (code, message.strip()))

    for f in failures:
        print("FAIL " + f, file=sys.stderr)
    print("gui-census self-test: %s (%d failure%s)" % ("failed" if failures else "passed", len(failures),
                                                      "" if len(failures) == 1 else "s"))
    return 1 if failures else 0


class Capture:
    text = ""

    def write(self, s):
        self.text += s


def write_bytes(path, data):
    with open(path, "wb") as f:
        f.write(data)


def attempt(fn):
    try:
        fn()
        return "read"
    except CensusError:
        return "refused"
    except Exception as e:  # noqa: BLE001 - anything else is what the self-test is looking for
        return "traceback: %s: %s" % (type(e).__name__, e)


def refused(fn):
    return attempt(fn) == "refused"


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
