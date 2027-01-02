#!/usr/bin/env python3
"""Fail on every direct non-public external field, method, or type access in the compiled mod.

Usage:
  python3 testing/check_il_access.py [repo root] [Valheim install or Managed dir] [BepInEx dir] [mod dll]

Build the mod first. Uses Mono.Cecil from the BepInEx installation and reads metadata
without running the game.
"""
import os
import shutil
import subprocess
import sys
import tempfile
from xml.sax.saxutils import escape


def first_dir(candidates):
    for c in candidates:
        if c and os.path.isdir(c):
            return os.path.abspath(c)
    return None


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    root = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 else os.path.dirname(here)
    valheim = sys.argv[2] if len(sys.argv) > 2 else os.environ.get("VALHEIM_INSTALL")
    bepinex = sys.argv[3] if len(sys.argv) > 3 else os.environ.get("BEPINEX_PATH")
    default_deps = os.path.join(os.path.dirname(root), "deps")

    managed = None
    if valheim:
        managed = first_dir([os.path.join(valheim, "valheim_Data", "Managed"), valheim])
    else:
        managed = first_dir([os.path.join(default_deps, "valheim", "valheim_Data", "Managed"),
                             os.path.join("/workspace/valheim-classes", "deps", "valheim", "valheim_Data", "Managed")])
    if not managed or not os.path.isfile(os.path.join(managed, "assembly_valheim.dll")):
        print("FAIL: assembly_valheim.dll not found; pass the Valheim install or set VALHEIM_INSTALL.")
        return 1

    if bepinex:
        core = first_dir([os.path.join(bepinex, "core"), bepinex])
    else:
        core = first_dir([os.path.join(default_deps, "bepinex", "core"),
                          "/workspace/valheim-classes/deps/bepinex/core"])
    if not core or not os.path.isfile(os.path.join(core, "Mono.Cecil.dll")):
        print("FAIL: Mono.Cecil.dll not found; pass the BepInEx directory or set BEPINEX_PATH.")
        return 1

    mod = os.path.abspath(sys.argv[4]) if len(sys.argv) > 4 else os.path.join(root, "bin", "ValheimClasses.dll")
    if not os.path.isfile(mod):
        print("FAIL: built mod not found: " + mod)
        return 1

    env = dict(os.environ)
    dotnet = shutil.which("dotnet")
    if not dotnet:
        for home in [os.environ.get("DOTNET_ROOT"), "/home/box/dotnet", os.path.expanduser("~/.dotnet"),
                     r"C:Program Filesdotnet"]:
            if home:
                for name in ("dotnet", "dotnet.exe"):
                    candidate = os.path.join(home, name)
                    if os.path.isfile(candidate):
                        dotnet = candidate
                        break
            if dotnet:
                break
    if not dotnet:
        print("FAIL: dotnet not found.")
        return 1
    env.setdefault("DOTNET_ROOT", os.path.dirname(os.path.realpath(dotnet)))
    env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    env["DOTNET_NOLOGO"] = "1"

    versions = subprocess.run([dotnet, "--list-sdks"], text=True, capture_output=True, env=env)
    majors = []
    for line in versions.stdout.splitlines():
        head = line.split(".", 1)[0]
        if head.isdigit():
            majors.append(int(head))
    usable = sorted(v for v in majors if v >= 8)
    if not usable:
        print("FAIL: .NET 8 or newer SDK is required.")
        return 1
    framework = "net%d.0" % usable[-1]

    extra = []
    bepi_parent = os.path.dirname(core) if os.path.basename(core) == "core" else core
    extra.append(os.path.join(bepi_parent, "plugins"))
    nuget = os.environ.get("NUGET_PACKAGES") or os.path.join(os.path.expanduser("~"), ".nuget", "packages")
    jotunn = os.path.join(nuget, "jotunnlib")
    if os.path.isdir(jotunn):
        for base, _, files in os.walk(jotunn):
            if "JotunnLib.dll" in files:
                extra.append(base)

    import json
    assets = os.path.join(root, "obj", "project.assets.json")
    if os.path.isfile(assets):
        with open(assets, encoding="utf-8") as f:
            data = json.load(f)
        folders = list(data.get("packageFolders", {}).keys()) or [nuget]
        for name, lib in data.get("libraries", {}).items():
            rel = lib.get("path")
            if not rel:
                continue
            for folder in folders:
                for tf in ("net462", "net461", "net460", "netstandard2.0", "net48"):
                    candidate = os.path.join(folder, rel, "lib", tf)
                    if os.path.isdir(candidate) and candidate not in extra:
                        extra.append(candidate)

    with tempfile.TemporaryDirectory(prefix="vc-il-access-") as tmp:
        shutil.copyfile(os.path.join(here, "check_il_access.cs"), os.path.join(tmp, "Program.cs"))
        cecil = escape(os.path.join(core, "Mono.Cecil.dll"), {'"': "&quot;"})
        project = """<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>%s</TargetFramework>
<LangVersion>8.0</LangVersion><Nullable>disable</Nullable><NoWarn>CS0168</NoWarn></PropertyGroup>
<ItemGroup><Reference Include="Mono.Cecil"><HintPath>%s</HintPath></Reference></ItemGroup>
</Project>""" % (framework, cecil)
        with open(os.path.join(tmp, "check.csproj"), "w", encoding="utf-8") as f:
            f.write(project)
        # No package sources are needed; the checker uses only the installed assemblies.
        with open(os.path.join(tmp, "NuGet.Config"), "w", encoding="utf-8") as f:
            f.write('<configuration><packageSources><clear /></packageSources></configuration>')
        out = os.path.join(tmp, "out")
        build = subprocess.run([dotnet, "build", os.path.join(tmp, "check.csproj"), "-o", out,
                                "--nologo", "-v", "q", "-p:RestoreConfigFile=" + os.path.join(tmp, "NuGet.Config")],
                               text=True, capture_output=True, env=env)
        if build.returncode:
            print(build.stdout)
            print(build.stderr, file=sys.stderr)
            print("FAIL: could not build the IL access checker.")
            return 1
        result = subprocess.run([dotnet, os.path.join(out, "check.dll"), mod, managed, core] + [d for d in extra if os.path.isdir(d)], env=env)
        return result.returncode


if __name__ == "__main__":
    sys.exit(main())
