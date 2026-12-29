#!/usr/bin/env python3
"""Check that ability icons are unique within each class.

Standing rule: icons must be unique within each class. Cross-class sharing is allowed.

Reads Catalog/icon_map.txt and Catalog/skills_a.txt / skills_b.txt the same way
UI/SkillIcons.cs resolves a picture: a row keyed by the skill name wins, otherwise
the row keyed by the button is used. Upgrades share their button's picture unless
they have their own name row. Two pictures count as the same icon when they are the
same file, when the files hold identical pixels (different file names can be the
same image), or when both files are missing (both show the plain disc fallback).

Usage: python3 testing/check_icons.py [repo root]
Exit code 0 when every class is clean, 1 when a within-class duplicate is found.
Cross-class sharing is listed for information only and does not fail the check.
"""
import collections
import hashlib
import os
import struct
import sys
import zlib


def read_png_pixels(path):
    """Return a hash of the decoded RGBA pixels of an 8-bit PNG, or None if it cannot be decoded."""
    try:
        data = open(path, "rb").read()
    except OSError:
        return None
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        return hashlib.md5(data).hexdigest()
    pos = 8
    idat = b""
    width = height = depth = ctype = interlace = 0
    palette = b""
    trns = b""
    while pos + 8 <= len(data):
        length, kind = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if kind == b"IHDR":
            width, height, depth, ctype, _, _, interlace = struct.unpack(">IIBBBBB", body)
        elif kind == b"PLTE":
            palette = body
        elif kind == b"tRNS":
            trns = body
        elif kind == b"IDAT":
            idat += body
        elif kind == b"IEND":
            break
        pos += 12 + length
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}.get(ctype)
    if depth != 8 or channels is None or interlace != 0:
        return hashlib.md5(data).hexdigest()
    try:
        raw = zlib.decompress(idat)
    except zlib.error:
        return hashlib.md5(data).hexdigest()
    stride = width * channels
    out = bytearray()
    prev = bytearray(stride)
    p = 0
    for _ in range(height):
        f = raw[p]
        line = bytearray(raw[p + 1:p + 1 + stride])
        p += 1 + stride
        for i in range(stride):
            a = line[i - channels] if i >= channels else 0
            b = prev[i]
            c = prev[i - channels] if i >= channels else 0
            if f == 1:
                line[i] = (line[i] + a) & 255
            elif f == 2:
                line[i] = (line[i] + b) & 255
            elif f == 3:
                line[i] = (line[i] + (a + b) // 2) & 255
            elif f == 4:
                pp = a + b - c
                pa, pb, pc = abs(pp - a), abs(pp - b), abs(pp - c)
                pr = a if pa <= pb and pa <= pc else (b if pb <= pc else c)
                line[i] = (line[i] + pr) & 255
        prev = line
        out += line
    rgba = bytearray()
    for i in range(0, len(out), channels):
        px = out[i:i + channels]
        if ctype == 6:
            rgba += px
        elif ctype == 2:
            rgba += px + b"\xff"
        elif ctype == 0:
            rgba += bytes([px[0]] * 3) + b"\xff"
        elif ctype == 4:
            rgba += bytes([px[0]] * 3) + bytes([px[1]])
        else:
            idx = px[0]
            rgb = palette[idx * 3:idx * 3 + 3]
            alpha = trns[idx] if idx < len(trns) else 255
            rgba += rgb + bytes([alpha])
    return hashlib.md5(struct.pack(">II", width, height) + bytes(rgba)).hexdigest()


def load_map(root):
    motifs = {}
    with open(os.path.join(root, "Catalog", "icon_map.txt"), encoding="utf-8") as fh:
        for line in fh:
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            parts = line.split("|")
            if len(parts) >= 3:
                motifs[parts[0] + "|" + parts[1]] = parts[2]
    return motifs


def load_skills(root):
    rows = []
    for name in ("skills_a.txt", "skills_b.txt"):
        with open(os.path.join(root, "Catalog", name), encoding="utf-8") as fh:
            for line in fh:
                if line.startswith("#") or not line.strip():
                    continue
                p = line.rstrip("\n").split("|")
                if len(p) >= 6:
                    rows.append((p[0], p[2], p[3], p[5]))
    return rows


def main():
    root = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    motifs = load_map(root)
    pixel_cache = {}

    def icon_key(motif):
        if motif is None:
            return "none"
        if motif not in pixel_cache:
            path = os.path.join(root, "icons", motif + ".png")
            pixel_cache[motif] = read_png_pixels(path) if os.path.exists(path) else "missing"
        return pixel_cache[motif]

    classes = collections.OrderedDict()
    for cls, name, kind, button in load_skills(root):
        motif = motifs.get(cls + "|" + name) or motifs.get(cls + "|" + button)
        entries = classes.setdefault(cls, collections.OrderedDict())
        key = (button, motif)
        if key not in entries:
            entries[key] = name

    problems = 0
    cross = collections.defaultdict(set)
    for cls, entries in classes.items():
        groups = collections.defaultdict(list)
        for (button, motif), name in entries.items():
            groups[icon_key(motif)].append("%s [%s -> %s]" % (name, button, motif))
            cross[icon_key(motif)].add("%s:%s" % (cls, name))
        for key, members in groups.items():
            if len(members) > 1:
                problems += 1
                why = "missing icon file, plain disc fallback" if key == "missing" else "same icon"
                print("DUPLICATE in %s (%s): %s" % (cls, why, "; ".join(members)))
        for (button, motif), name in entries.items():
            if motif is None:
                print("NOTE %s %s has no icon row and shows the padlock" % (cls, name))

    shared = [sorted(v) for v in cross.values() if len(set(x.split(":")[0] for x in v)) > 1]
    for group in sorted(shared):
        print("cross-class (allowed): " + ", ".join(group))
    if problems:
        print("%d within-class duplicate icon group(s)." % problems)
        return 1
    print("OK: every class uses a unique icon for each ability.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
