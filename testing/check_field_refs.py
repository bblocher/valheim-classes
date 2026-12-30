#!/usr/bin/env python3
"""Check reflected fields in the mod against the field names and types in the game DLLs.

Usage: python3 testing/check_field_refs.py [repo root] [Valheim install or Managed dir] [BepInEx dir]

Reads .NET metadata directly (standard library only). Checks Harmony FieldRefAccess,
AccessTools.Field/DeclaredField, Traverse field access, and Type.GetField.
"""
import os
import re
import struct
import sys

SKIP_DIRS = {".git", "bin", "obj", ".vs", "testing"}

ALIASES = {
    "bool": "System.Boolean", "byte": "System.Byte", "sbyte": "System.SByte",
    "char": "System.Char", "short": "System.Int16", "ushort": "System.UInt16",
    "int": "System.Int32", "uint": "System.UInt32", "long": "System.Int64",
    "ulong": "System.UInt64", "float": "System.Single", "double": "System.Double",
    "string": "System.String", "object": "System.Object", "decimal": "System.Decimal",
    "void": "System.Void",
}
PRIMITIVES = {
    1: "System.Void", 2: "System.Boolean", 3: "System.Char", 4: "System.SByte",
    5: "System.Byte", 6: "System.Int16", 7: "System.UInt16", 8: "System.Int32",
    9: "System.UInt32", 10: "System.Int64", 11: "System.UInt64", 12: "System.Single",
    13: "System.Double", 14: "System.String", 22: "System.TypedReference",
    24: "System.IntPtr", 25: "System.UIntPtr", 28: "System.Object",
}

CODED = {
    "TypeDefOrRef": (2, [0x02, 0x01, 0x1B]),
    "HasConstant": (2, [0x04, 0x08, 0x17]),
    "HasCustomAttribute": (5, [0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2A, 0x2C, 0x2B]),
    "HasFieldMarshal": (1, [0x04, 0x08]),
    "HasDeclSecurity": (2, [0x02, 0x06, 0x20]),
    "MemberRefParent": (3, [0x02, 0x01, 0x1A, 0x06, 0x1B]),
    "HasSemantics": (1, [0x14, 0x17]),
    "MethodDefOrRef": (1, [0x06, 0x0A]),
    "MemberForwarded": (1, [0x04, 0x06]),
    "Implementation": (2, [0x26, 0x23, 0x27]),
    "CustomAttributeType": (3, [None, None, 0x06, 0x0A]),
    "ResolutionScope": (2, [0x00, 0x1A, 0x23, 0x01]),
    "TypeOrMethodDef": (1, [0x02, 0x06]),
}

# u2/u4 = integers, s = string heap, g = guid heap, b = blob heap, tNN = table index.
TABLES = {
    0x00: "u2 s g g g",
    0x01: "ResolutionScope s s",
    0x02: "u4 s s TypeDefOrRef t04 t06",
    0x04: "u2 s b",
    0x06: "u4 u2 u2 s b t08",
    0x08: "u2 u2 s",
    0x09: "t02 TypeDefOrRef",
    0x0A: "MemberRefParent s b",
    0x0B: "u2 HasConstant b",
    0x0C: "HasCustomAttribute CustomAttributeType b",
    0x0D: "HasFieldMarshal b",
    0x0E: "u2 HasDeclSecurity b",
    0x0F: "u2 u4 t02",
    0x10: "u4 t04",
    0x11: "b",
    0x12: "t02 t14",
    0x14: "u2 s TypeDefOrRef",
    0x15: "t02 t17",
    0x17: "u2 s b",
    0x18: "u2 t06 HasSemantics",
    0x19: "t02 MethodDefOrRef MethodDefOrRef",
    0x1A: "s",
    0x1B: "b",
    0x1C: "u2 MemberForwarded s t1A",
    0x1D: "u4 t04",
    0x1E: "u4 u4",
    0x1F: "u4",
    0x20: "u4 u2 u2 u2 u2 u4 b s s",
    0x21: "u4",
    0x22: "u4 u4 u4",
    0x23: "u2 u2 u2 u2 u4 b s s b",
    0x24: "u4 t23",
    0x25: "u4 u4 u4 t23",
    0x26: "u4 s b",
    0x27: "u4 u4 s s Implementation",
    0x28: "u4 u4 s Implementation",
    0x29: "t02 t02",
    0x2A: "u2 u2 TypeOrMethodDef s",
    0x2B: "MethodDefOrRef b",
    0x2C: "t2A TypeDefOrRef",
}


def u16(data, off):
    return struct.unpack_from("<H", data, off)[0]


def u32(data, off):
    return struct.unpack_from("<I", data, off)[0]


def compressed(data, off):
    b = data[off]
    if b & 0x80 == 0:
        return b, off + 1
    if b & 0xC0 == 0x80:
        return ((b & 0x3F) << 8) | data[off + 1], off + 2
    return ((b & 0x1F) << 24) | (data[off + 1] << 16) | (data[off + 2] << 8) | data[off + 3], off + 4


def read_assembly(path, meta):
    with open(path, "rb") as fh:
        data = fh.read()
    if data[:2] != b"MZ":
        return False
    try:
        pe = u32(data, 0x3C)
        if data[pe:pe + 4] != b"PE\0\0":
            return False
    except struct.error:
        return False
    sections = u16(data, pe + 6)
    opt_size = u16(data, pe + 20)
    opt = pe + 24
    magic = u16(data, opt)
    dd = opt + (96 if magic == 0x10B else 112 if magic == 0x20B else 0)
    cli_rva = u32(data, dd + 14 * 8)
    if not cli_rva:
        return False
    sec = []
    for i in range(sections):
        o = opt + opt_size + i * 40
        vsize, va, rawsize, raw = struct.unpack_from("<IIII", data, o + 8)
        sec.append((va, max(vsize, rawsize), raw))

    def offset(rva):
        for va, size, raw in sec:
            if va <= rva < va + size:
                return rva - va + raw
        raise ValueError("bad RVA in " + path)

    cli = offset(cli_rva)
    root = offset(u32(data, cli + 8))
    vlen = u32(data, root + 12)
    p = root + 16 + vlen
    count = u16(data, p + 2)
    p += 4
    streams = {}
    for _ in range(count):
        so, ss = struct.unpack_from("<II", data, p)
        p += 8
        end = data.index(b"\0", p)
        streams[data[p:end].decode("ascii")] = (root + so, ss)
        p = (end + 4) & ~3
    table_stream = streams.get("#~") or streams.get("#-")
    if table_stream is None:
        return False
    strings = streams.get("#Strings", (0, 0))[0]
    blobs = streams.get("#Blob", (0, 0))[0]
    t = table_stream[0]
    heap = data[t + 6]
    valid = struct.unpack_from("<Q", data, t + 8)[0]
    p = t + 24
    rows = {}
    for i in range(64):
        if valid & (1 << i):
            rows[i] = u32(data, p)
            p += 4

    def size(col):
        if col == "u2":
            return 2
        if col == "u4":
            return 4
        if col == "s":
            return 4 if heap & 1 else 2
        if col == "g":
            return 4 if heap & 2 else 2
        if col == "b":
            return 4 if heap & 4 else 2
        if col in CODED:
            bits, tabs = CODED[col]
            mx = max([rows.get(x, 0) for x in tabs if x is not None] or [0])
            return 4 if mx >= (1 << (16 - bits)) else 2
        idx = int(col[1:], 16)
        return 4 if rows.get(idx, 0) >= 65536 else 2

    wanted = {0x01, 0x02, 0x04, 0x1B, 0x29}
    tables = {}
    for i in sorted(rows):
        if i > 0x29:
            break
        cols = TABLES[i].split()
        sizes = [size(c) for c in cols]
        if i in wanted:
            fmt = "<" + "".join({2: "H", 4: "I"}[s] for s in sizes)
            out = []
            for r in struct.iter_unpack(fmt, data[p:p + sum(sizes) * rows[i]]):
                out.append(r)
            tables[i] = out
        p += sum(sizes) * rows[i]

    def string(i):
        end = data.index(b"\0", strings + i)
        return data[strings + i:end].decode("utf-8", "replace")

    def blob(i):
        n, start = compressed(data, blobs + i)
        return data[start:start + n]

    nested = {}
    for child, parent in tables.get(0x29, []):
        nested[child] = parent
    typedefs = tables.get(0x02, [])
    typerefs = tables.get(0x01, [])
    typespecs = tables.get(0x1B, [])
    fields = tables.get(0x04, [])

    def def_name(i):
        r = typedefs[i - 1]
        name = string(r[1])
        if i in nested:
            return def_name(nested[i]) + "." + name
        ns = string(r[2])
        return ns + "." + name if ns else name

    def ref_name(i):
        scope, name, ns = typerefs[i - 1]
        name, ns = string(name), string(ns)
        tag, idx = scope & 3, scope >> 2
        if tag == 3 and idx:
            return ref_name(idx) + "." + name
        return ns + "." + name if ns else name

    def coded_name(c):
        if not c:
            return None
        tag, idx = c & 3, c >> 2
        if tag == 0:
            return def_name(idx)
        if tag == 1:
            return ref_name(idx)
        if tag == 2:
            return parse(blob(typespecs[idx - 1][0]), 0)[0]
        return "?"

    def parse(sig, p):
        e = sig[p]
        p += 1
        if e in PRIMITIVES:
            return PRIMITIVES[e], p
        if e in (0x0F, 0x10, 0x1D):
            inner, p = parse(sig, p)
            return inner + {0x0F: "*", 0x10: "&", 0x1D: "[]"}[e], p
        if e in (0x11, 0x12):
            c, p = compressed(sig, p)
            return coded_name(c), p
        if e == 0x13:
            n, p = compressed(sig, p)
            return "!" + str(n), p
        if e == 0x1E:
            n, p = compressed(sig, p)
            return "!!" + str(n), p
        if e == 0x14:
            inner, p = parse(sig, p)
            rank, p = compressed(sig, p)
            ns, p = compressed(sig, p)
            for _ in range(ns):
                _, p = compressed(sig, p)
            nl, p = compressed(sig, p)
            for _ in range(nl):
                _, p = compressed(sig, p)
            return inner + "[" + "," * (rank - 1) + "]", p
        if e == 0x15:
            base, p = parse(sig, p)
            n, p = compressed(sig, p)
            args = []
            for _ in range(n):
                a, p = parse(sig, p)
                args.append(a)
            return re.sub(r"`\d+", "", base) + "<" + ",".join(args) + ">", p
        if e in (0x1F, 0x20):
            _, p = compressed(sig, p)
            return parse(sig, p)
        if e in (0x45, 0x1C):
            return parse(sig, p)
        if e == 0x1B:
            return "fnptr", p
        raise ValueError("unknown signature element %#x in %s" % (e, path))

    for i, r in enumerate(typedefs, 1):
        name = def_name(i)
        start = r[4]
        end = typedefs[i][4] if i < len(typedefs) else len(fields) + 1
        own = {}
        for fi in range(start, end):
            flags, fn, fs = fields[fi - 1]
            sig = blob(fs)
            # Field signature starts with calling convention 0x06.
            ft, _ = parse(sig, 1)
            own[string(fn)] = (ft, bool(flags & 0x10))
        base = coded_name(r[3])
        meta.add(name, base, own, path)
    return True


class Meta:
    def __init__(self):
        self.types = {}

    def add(self, name, base, fields, path):
        # The first definition wins; game DLLs are loaded before the mod.
        self.types.setdefault(name, {"base": base, "fields": fields, "path": path})

    def resolve(self, name):
        name = name.strip()
        suffix = ""
        while name.endswith("[]"):
            suffix += "[]"
            name = name[:-2]
        if name.endswith("?"):
            return self.resolve(name[:-1])  # nullable; rare in this mod
        if "<" in name:
            base, inner = name.split("<", 1)
            inner = inner.rsplit(">", 1)[0]
            parts = split_args(inner)
            resolved = [self.resolve(x) for x in parts]
            match = self.resolve_simple(base, len(parts))
            if match is None or any(x is None for x in resolved):
                return None
            match = re.sub(r"`\d+$", "", match)
            return match + "<" + ",".join(resolved) + ">" + suffix
        simple = self.resolve_simple(name)
        return None if simple is None else simple + suffix

    def resolve_simple(self, name, arity=None):
        name = name.strip()
        for prefix in ("global::",):
            if name.startswith(prefix):
                name = name[len(prefix):]
        name = ALIASES.get(name, name)
        if arity is not None:
            for suffix in ("`" + str(arity),):
                if name + suffix in self.types:
                    return name + suffix
            cands = [n for n in self.types if n.endswith("." + name + suffix) or ("." in name and False)]
            common = [n for n in cands if n.startswith("System.Collections.Generic.")]
            if common:
                return common[0]
            if name in ("List", "Dictionary", "HashSet", "Queue", "Stack", "Action", "Func"):
                for prefix in ("System.Collections.Generic.", "System."):
                    if prefix + name + suffix in self.types:
                        return prefix + name + suffix
            if len(cands) == 1:
                return cands[0]
        if name in self.types:
            return name
        if "." not in name:
            for prefix in ("UnityEngine.", "System.", "HarmonyLib."):
                if prefix + name in self.types:
                    return prefix + name
        cands = [n for n in self.types if n.endswith("." + name)]
        if len(cands) == 1:
            return cands[0]
        if not cands:
            return None
        mod = [n for n in cands if n.startswith("ValheimClasses.")]
        if len(mod) == 1:
            return mod[0]
        return None

    def chain(self, name):
        seen = set()
        while name and name not in seen:
            seen.add(name)
            key = name
            if key not in self.types and "<" in key:
                base = key.split("<", 1)[0]
                key = base
            yield key
            info = self.types.get(key)
            name = info["base"] if info else None

    def field(self, owner, name):
        for key in self.chain(owner):
            info = self.types.get(key)
            if info and name in info["fields"]:
                ft, static = info["fields"][name]
                return ft, static, key
        return None

    def is_a(self, child, parent):
        return parent in list(self.chain(child))


def split_args(text):
    parts, depth, cur = [], 0, []
    for ch in text:
        if ch in "<([":
            depth += 1
        elif ch in ">)]":
            depth -= 1
        if ch == "," and depth == 0:
            parts.append("".join(cur).strip())
            cur = []
        else:
            cur.append(ch)
    if cur or parts:
        parts.append("".join(cur).strip())
    return parts


def balanced(text, start, open_ch, close_ch):
    """Read up to the closing delimiter; start is just after the opening one."""
    depth = 1
    i = start
    while i < len(text):
        ch = text[i]
        if ch == '"':
            i += 1
            while i < len(text) and text[i] != '"':
                i += 2 if text[i] == "\\" else 1
        elif ch == open_ch:
            depth += 1
        elif ch == close_ch:
            depth -= 1
            if depth == 0:
                return text[start:i], i
        i += 1
    raise ValueError("unbalanced expression")


def strip_comments(text):
    # Preserve strings and line numbers while removing comments.
    pattern = re.compile(r'@"(?:""|[^"])*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])+\'|//[^\n]*|/\*.*?\*/', re.S)

    def repl(m):
        s = m.group(0)
        if s.startswith("//") or s.startswith("/*"):
            return re.sub(r"[^\n]", " ", s)
        return s
    return pattern.sub(repl, text)


def main():
    root = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), ".."))
    valheim = sys.argv[2] if len(sys.argv) > 2 else os.environ.get("VALHEIM_INSTALL", "")
    bepinex = sys.argv[3] if len(sys.argv) > 3 else os.environ.get("BEPINEX_PATH", "")
    if not valheim and os.path.isdir("/workspace/valheim-classes/deps/valheim"):
        valheim = "/workspace/valheim-classes/deps/valheim"
    if not valheim and os.path.isdir(r"C:\Program Files (x86)\Steam\steamapps\common\Valheim"):
        valheim = r"C:\Program Files (x86)\Steam\steamapps\common\Valheim"
    if not bepinex and os.path.isdir("/workspace/valheim-classes/deps/bepinex"):
        bepinex = "/workspace/valheim-classes/deps/bepinex"
    managed = os.path.join(valheim, "valheim_Data", "Managed")
    if not os.path.isdir(managed):
        managed = valheim
    if not os.path.isfile(os.path.join(managed, "assembly_valheim.dll")):
        print("FAIL: assembly_valheim.dll not found; pass the Valheim install or Managed directory, or set VALHEIM_INSTALL.")
        return 2

    meta = Meta()
    dirs = [managed]
    if bepinex:
        dirs.append(os.path.join(bepinex, "core") if os.path.isdir(os.path.join(bepinex, "core")) else bepinex)
    for d in dirs:
        for fn in sorted(os.listdir(d)):
            if fn.lower().endswith(".dll"):
                read_assembly(os.path.join(d, fn), meta)

    sources = {}
    for base, subdirs, files in os.walk(root):
        subdirs[:] = [d for d in subdirs if d not in SKIP_DIRS]
        for fn in files:
            if fn.endswith(".cs"):
                path = os.path.join(base, fn)
                with open(path, encoding="utf-8-sig") as fh:
                    sources[os.path.relpath(path, root)] = strip_comments(fh.read())

    # Use source declarations for the mod's own fields, so the check also works before a build.
    read_mod_source(meta, sources)
    built = os.path.join(root, "bin", "ValheimClasses.dll")
    if os.path.isfile(built):
        compiled = Meta()
        read_assembly(built, compiled)
        for name, info in compiled.types.items():
            current = meta.types.get(name)
            if current is None or (current.get("source") and not info.get("source")):
                if current is not None and current.get("source"):
                    meta.types[name] = info
                else:
                    meta.types.setdefault(name, info)

    errors = []
    counts = {"FieldRefAccess": 0, "AccessTools.Field": 0, "Traverse": 0, "GetField": 0}

    def check(path, src, pos, kind, owner_src, field_src, expected):
        line = src.count("\n", 0, pos) + 1
        where = "%s:%d" % (path, line)
        counts[kind] += 1
        if owner_src is None:
            errors.append("%s: cannot determine the type for %s %s" % (where, kind, field_src))
            return
        owner = meta.resolve(owner_src)
        if owner is None:
            errors.append("%s: unknown type %s (%s)" % (where, owner_src, kind))
            return
        fs = field_src.strip()
        literal = re.fullmatch(r'"([^"]*)"', fs)
        if literal:
            fields = [literal.group(1)]
        else:
            fields = dynamic_fields(path, src, fs, pos)
            if not fields:
                errors.append("%s: cannot determine the field name %s (%s)" % (where, fs, kind))
                return
        for name in fields:
            found = meta.field(owner, name)
            if found is None:
                errors.append("%s: %s.%s does not exist (%s)" % (where, owner, name, kind))
                continue
            actual, static, declared = found
            if kind == "FieldRefAccess" and static:
                errors.append("%s: %s.%s is static but read as an instance field" % (where, owner, name))
            for exp in expected:
                resolved = meta.resolve(exp)
                if resolved is None:
                    errors.append("%s: cannot resolve expected type %s for %s.%s" % (where, exp, owner, name))
                    continue
                if normalize(actual) != normalize(resolved):
                    # A Traverse read converts nothing either; require the same type.
                    errors.append("%s: %s.%s is %s, but %s expects %s" % (where, owner, name, actual, kind, resolved))

    for path, src in sorted(sources.items()):
        seen = set()
        for m in re.finditer(r"\b(?:AccessTools\s*\.\s*)(FieldRefAccess|StructFieldRefAccess)\s*<", src):
            seen.add(m.start())
            gen, end = balanced(src, m.end(), "<", ">")
            args = split_args(gen)
            rest = re.match(r"\s*\(", src[end + 1:])
            if not rest:
                errors.append("%s: unrecognized field reference" % location(path, src, m.start()))
                continue
            call, _ = balanced(src, end + 1 + rest.end(), "(", ")")
            ca = split_args(call)
            if len(ca) == 1:
                check(path, src, m.start(), "FieldRefAccess", args[0], ca[0], [args[1]])
            elif len(ca) == 2:
                owner = arg_type(src, m.start(), ca[0], meta)
                check(path, src, m.start(), "FieldRefAccess", owner, ca[1], [args[1]])
            else:
                errors.append(location(path, src, m.start()) + ": unrecognized FieldRefAccess")

        for m in re.finditer(r"\bAccessTools\s*\.\s*(Field|DeclaredField)\s*\(", src):
            call, end = balanced(src, m.end(), "(", ")")
            ca = split_args(call)
            owner = arg_type(src, m.start(), ca[0], meta) if ca else None
            field = ca[1] if len(ca) > 1 else '""'
            before = src[max(0, src.rfind("\n", 0, m.start()) + 1):m.start()]
            assign = re.search(r"(\w+)\s*=\s*(?:HarmonyLib\.)?$", before)
            expected = []
            if assign:
                expected = fieldinfo_uses(src, assign.group(1))
            else:
                cast = re.search(r"\(([A-Za-z_][\w.<>,\[\] ]*)\)\s*(?:HarmonyLib\.)?$", before)
                if cast:
                    expected = [cast.group(1)]
            check(path, src, m.start(), "AccessTools.Field", owner, field, expected)

        for m in re.finditer(r"typeof\s*\(([\w.]+)\)\s*\.\s*GetField\s*\(", src):
            call, _ = balanced(src, m.end(), "(", ")")
            ca = split_args(call)
            before = src[max(0, src.rfind("\n", 0, m.start()) + 1):m.start()]
            assign = re.search(r"(\w+)\s*=\s*$", before)
            expected = fieldinfo_uses(src, assign.group(1)) if assign else []
            check(path, src, m.start(), "GetField", m.group(1), ca[0], expected)

        trav = {}
        for m in re.finditer(r"\b(?:Traverse|var)\s+(\w+)\s*=\s*(?:HarmonyLib\.)?Traverse\.Create\s*\(", src):
            call, _ = balanced(src, m.end(), "(", ")")
            trav.setdefault(m.group(1), []).append((m.start(), call))

        for m in re.finditer(r"\.\s*Field\s*\(", src):
            if re.search(r"\bAccessTools\s*$", src[:m.start()]):
                continue
            call, end = balanced(src, m.end(), "(", ")")
            # Direct Traverse.Create(...).Field(...)
            owner = None
            prefix = src[:m.start()]
            direct = None
            if prefix.rstrip().endswith(")"):
                close = len(prefix.rstrip()) - 1
                depth = 0
                for j in range(close, -1, -1):
                    if src[j] == ")":
                        depth += 1
                    elif src[j] == "(":
                        depth -= 1
                        if depth == 0:
                            break
                if re.search(r"\bTraverse\.Create\s*$", src[:j]):
                    direct = src[j + 1:close]
            if direct is not None:
                owner = arg_type(src, m.start(), direct, meta)
            else:
                var = re.search(r"(\w+)\s*$", prefix)
                if var and var.group(1) in trav:
                    candidates = [c for p, c in trav[var.group(1)] if p < m.start()]
                    if candidates:
                        owner = arg_type(src, m.start(), candidates[-1], meta)
                else:
                    # Harmony Attrs and unrelated Field methods are not skipped silently.
                    errors.append("%s: unrecognized Traverse field access %s" % (location(path, src, m.start()), call))
                    continue
            expected = []
            tail = src[end + 1:]
            get = re.match(r"\s*\.\s*GetValue\s*<", tail)
            if get:
                exp, _ = balanced(tail, get.end(), "<", ">")
                expected.append(exp)
            check(path, src, m.start(), "Traverse", owner, call, expected)

    for e in errors:
        print("FAIL: " + e)
    total = sum(counts.values())
    summary = ", ".join("%s %d" % (k, v) for k, v in counts.items())
    if errors:
        print("FAIL: %d problem(s) in %d reflected field lookups (%s)." % (len(errors), total, summary))
        return 1
    print("OK: %d reflected field lookups match the game DLLs (%s)." % (total, summary))
    return 0


def normalize(name):
    return re.sub(r"`\d+", "", name.replace("/", ".").replace("+", "."))


def location(path, src, pos):
    return "%s:%d" % (path, src.count("\n", 0, pos) + 1)


def arg_type(src, pos, expr, meta):
    expr = expr.strip()
    m = re.fullmatch(r"typeof\s*\(\s*([\w.]+)\s*\)", expr)
    if m:
        return m.group(1)
    m = re.fullmatch(r'"([\w.]+)"', expr)
    if m:
        return m.group(1)
    m = re.fullmatch(r"([\w]+)\s*\.\s*GetType\s*\(\s*\)", expr)
    if m:
        expr = m.group(1)
    if not re.fullmatch(r"\w+", expr):
        return None
    if expr == "this":
        classes = list(re.finditer(r"\bclass\s+(\w+)", src[:pos]))
        return classes[-1].group(1) if classes else None

    # Harmony patches inject __instance as the patched class.
    if expr == "__instance":
        patches = list(re.finditer(r"HarmonyPatch\s*\(\s*typeof\s*\(\s*([\w.]+)", src[:pos]))
        explicit = declarations(src, pos, expr)
        if explicit:
            return explicit
        if patches:
            return patches[-1].group(1)

    return declarations(src, pos, expr)


def declarations(src, pos, name):
    found = None
    pattern = re.compile(
        r"(?:^|[\s(,;])((?:[A-Za-z_][\w.]*)(?:\s*<[^;=()]*?>)?(?:\[\])?)\s+" + re.escape(name) + r"\b\s*(?=[,)=;]|\s+in\b)"
    )
    for m in pattern.finditer(src, 0, pos):
        typ = m.group(1).strip()
        if typ in ("return", "new", "out", "ref", "in", "is", "as", "var", "case", "else", "await", "using", "throw", "yield"):
            continue
        found = typ
    # Also consider component assignments through var.
    for m in re.finditer(r"\bvar\s+" + re.escape(name) + r"\s*=\s*([^;]+);", src[:pos]):
        init = m.group(1)
        c = re.search(r"(?:GetComponent|AddComponent)\s*<\s*([\w.]+)\s*>|(?:new)\s+([\w.]+)|\bas\s+([\w.]+)", init)
        if c:
            found = next(g for g in c.groups() if g)
    return found


def fieldinfo_uses(src, var):
    """Find explicit types used for values read or written through a FieldInfo."""
    expected = []

    def add(typ):
        typ = typ.strip()
        if typ and typ not in ("object", "var") and typ not in expected:
            expected.append(typ)

    v = re.escape(var)
    ref = r"\b" + v + r"\s*(?:\?\.|\.)\s*"
    args = r"\((?:[^()]|\([^()]*\))*\)"
    typepat = r"[A-Za-z_][\w.]*(?:\s*<[^()]*?>)?(?:\[\])*"
    patterns = [
        r"\(\s*(" + typepat + r")\s*\)\s*" + ref + r"GetValue\s*\(",
        ref + r"GetValue\s*" + args + r"\s*(?:as|is)\s+(" + typepat + r")",
        ref + r"FieldType\s*[!=]=\s*typeof\s*\(([^)]+)\)",
        r"\b(?:[A-Z]\w*(?:\.\w+)*|bool|int|float|string)\b",
    ]
    for pat in patterns[:3]:
        for m in re.finditer(pat, src):
            add(m.group(1))

    # Typed declaration: Container open = CurrentContainerField.GetValue(...);
    for m in re.finditer(r"^\s*(" + typepat + r")\s+\w+\s*=\s*" + ref + r"GetValue\s*\(", src, re.M):
        if m.group(1) not in ("return",):
            add(m.group(1))

    for m in re.finditer(ref + r"SetValue\s*\(", src):
        call, _ = balanced(src, m.end(), "(", ")")
        parts = split_args(call)
        if len(parts) != 2:
            continue
        value = parts[1].strip()
        if re.fullmatch(r"-?\d+(?:\.\d+)?[fF]", value):
            add("float")
        elif re.fullmatch(r"-?\d+", value):
            add("int")
        elif value in ("true", "false"):
            add("bool")
        elif re.fullmatch(r'"(?:[^"\\]|\\.)*"', value):
            add("string")
        elif re.search(r"\.transform\.position$", value):
            add("Vector3")
        elif re.fullmatch(r"\w+", value) and value != "null":
            typ = declarations(src, m.start(), value)
            if typ:
                add(typ)
    return expected


def dynamic_fields(path, src, expr, pos):
    # A helper that forwards its parameter: inspect the literal arguments of its callers.
    helpers = [
        h for h in re.finditer(r"\b(\w+)\s*\(\s*string\s+" + re.escape(expr) + r"\s*\)", src[:pos])
    ]
    out = []
    if helpers:
        h = helpers[-1]
        for c in re.finditer(r"\b" + re.escape(h.group(1)) + r'\s*\(\s*"([^"]+)"\s*\)', src):
            if c.group(1) not in out:
                out.append(c.group(1))
    return out


def read_mod_source(meta, sources):
    # Register mod types and their fields. Full definitions from the built assembly,
    # when present, are added by the caller afterwards only if absent.
    for path, src in sources.items():
        ns_match = re.search(r"\bnamespace\s+([\w.]+)", src)
        ns = ns_match.group(1) if ns_match else ""
        for m in re.finditer(r"\b(?:class|struct|enum|interface)\s+(\w+)(?:<[^>{}]*>)?\s*(?::\s*([A-Za-z_][\w.]*))?", src):
            full = (ns + "." if ns else "") + m.group(1)
            meta.types.setdefault(full, {"base": m.group(2), "fields": {}, "path": path, "source": True})
    # Resolve source base classes after all types are known.
    for info in meta.types.values():
        if info.get("source") and info["base"]:
            info["base"] = meta.resolve(info["base"]) or info["base"]

    for path, src in sources.items():
        ns_match = re.search(r"\bnamespace\s+([\w.]+)", src)
        ns = ns_match.group(1) if ns_match else ""
        classes = list(re.finditer(r"\b(?:class|struct)\s+(\w+)", src))
        for m in re.finditer(
            r"^\s*(?:(?:public|private|protected|internal|static|readonly|const|volatile|new)\s+)+"
            r"([A-Za-z_][\w.]*(?:<[^;=(){}]*?>)?(?:\[\])?)\s+(\w+)\s*(?:=|;)",
            src, re.M):
            owner = None
            for c in classes:
                if c.start() < m.start():
                    owner = c.group(1)
                else:
                    break
            if owner:
                full = (ns + "." if ns else "") + owner
                if full in meta.types and meta.types[full].get("source"):
                    resolved = meta.resolve(m.group(1)) or m.group(1)
                    meta.types[full]["fields"][m.group(2)] = (resolved, "static" in m.group(0).split(m.group(2))[0])


if __name__ == "__main__":
    sys.exit(main())
