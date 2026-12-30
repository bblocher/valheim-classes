#!/usr/bin/env python3
"""Verify every class Passive, Aura, and stats Upgrade row renders in Active Effects.

Checks:
1. PassiveEffectsList.cs includes Passive, Aura, and op=="stats" Upgrade rows.
2. Every stat key in Catalog/skills_a.txt and skills_b.txt (excluding intentional non-stat
   condition/unused keys 'need' and 'ping') has an explicit display formatter in
   SkillCast.AddClassStatLine, SkillCast.AddStatLines, BardKit.StatLine, or SentinelBulwark.
3. Every Passive/Aura/stats-Upgrade row with an empty or '-' arg has an explicit handler in
   SkillCast.PassiveStatLines.

Usage: python3 testing/check_active_effects.py [repo root]
Exit code 0 when every passive row and stat key is covered, 1 otherwise.
"""
import os
import re
import sys


INTENTIONALLY_SKIPPED_KEYS = {"need", "ping"}


def read_text(path):
    with open(path, encoding="utf-8") as fh:
        return fh.read()


def load_passive_rows(root):
    rows = []
    for name in ("skills_a.txt", "skills_b.txt"):
        for line in read_text(os.path.join(root, "Catalog", name)).splitlines():
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            parts = line.split("|")
            if len(parts) < 11:
                continue
            cls, lvl, sname, kind, _, btn, op, _, _, _, arg = parts[:11]
            if kind in ("Passive", "Aura") or (kind == "Upgrade" and op == "stats"):
                rows.append((cls, int(lvl), sname, kind, btn, op, arg.strip()))
    return rows


def collect_formatted_keys(root):
    keys = set()
    skill_cast = read_text(os.path.join(root, "Gameplay", "SkillCast.cs"))
    bard_kit = read_text(os.path.join(root, "Gameplay", "BardKit.cs"))

    m = re.search(r"private static bool AddClassStatLine\b.*?\n        \}", skill_cast, re.S)
    if m:
        keys.update(re.findall(r'case "([^"]+)":', m.group(0)))

    m = re.search(r"private static void AddStatLines\b.*?\n        \}", skill_cast, re.S)
    if m:
        keys.update(re.findall(r'key == "([^"]+)"', m.group(0)))
        if "SentinelBulwark.Is(skill)" in m.group(0):
            keys.add("bulwarkArmor")

    m = re.search(r"internal static bool StatLine\b.*?\n        \}", bard_kit, re.S)
    if m:
        keys.update(re.findall(r'case "([^"]+)":', m.group(0)))

    return keys


def check_empty_arg_handlers(root, rows):
    pel = read_text(os.path.join(root, "Gameplay", "PassiveEffectsList.cs"))
    errors = []
    if 'skill.Kind == "Upgrade" && skill.Op == "stats"' not in pel:
        errors.append('PassiveEffectsList.cs does not include Upgrade rows with Op == "stats"')

    for cls, lvl, sname, kind, btn, op, arg in rows:
        if not arg or arg == "-":
            handled = (
                (cls == "necromancer" and btn == "convert" and "ConvertUndead.Is(skill)" in pel)
                or (f'"{cls}"' in pel and (f'"{btn}"' in pel or f'"{sname}"' in pel))
            )
            if not handled:
                errors.append(f"Empty/dash arg passive not handled in PassiveStatLines: {cls} L{lvl} {sname} (btn={btn})")
    return errors


def main():
    root = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    rows = load_passive_rows(root)
    formatted = collect_formatted_keys(root)
    errors = check_empty_arg_handlers(root, rows)

    seen_keys = set()
    for cls, lvl, sname, kind, btn, op, arg in rows:
        if op != "stats" or not arg or arg == "-":
            continue
        for part in arg.split(";"):
            if "=" not in part:
                continue
            key = part.split("=", 1)[0].strip()
            seen_keys.add(key)
            if key in INTENTIONALLY_SKIPPED_KEYS:
                continue
            if key not in formatted:
                errors.append(f"Missing explicit formatter for stat key '{key}' ({cls} L{lvl} {sname})")

    if errors:
        for e in errors:
            print("FAIL:", e)
        return 1

    print(f"OK: {len(rows)} passive/aura/upgrade rows and {len(seen_keys - INTENTIONALLY_SKIPPED_KEYS)} active stat keys all have explicit Active Effects formatters.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
