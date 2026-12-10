"""Builds the mod in Release with the .NET 11 SDK against Meitou 0.27.0 (the newest Meitou, the one game the mod is built for) and copies the
package into dist/, then checks both shipped DLLs against 0.27.0: RefCheck (every game member they reference exists in the game's metadata)
and JitAll (both DLLs loaded with the game's DLLs and every method JIT-compiled: a missing member or a changed signature shows).

    python3 tools/package.py

Prints OK only when both checks pass for both DLLs; exits 1 otherwise. layouts/*.layout are copied once there are any.
Also writes dist/source.zip, the GPLv3 corresponding source of the two DLLs: `git archive` of HEAD (no history) holding SOURCE_PATHS
under ProvingGrounds/, and BUILD.txt. It stops when any of those paths has uncommitted changes, so the zip always matches the DLLs built
from the same tree. The two check tools are the author's (not part of this source; fixed paths of the author's PC).
"""
import io, os, re, shutil, subprocess, sys, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MODS = ROOT.parent
DOTNET = MODS / "_sdk/dotnet11/dotnet.exe"   # the .NET 11 SDK (Meitou 0.27.0 is a .NET 11 game)
CMD = "/mnt/c/Windows/System32/cmd.exe"


def game_folder() -> Path:
    """Meitou 0.27.0 (the game the DLLs are built and checked against): PG_GAME_DIR (a path as this Python sees it), else the 0.27.0 folder of
    the first Windows user that has one (WSL), else %LOCALAPPDATA% (Windows Python)."""
    if os.environ.get("PG_GAME_DIR"):
        return Path(os.environ["PG_GAME_DIR"])
    found = sorted(Path("/mnt/c/Users").glob("*/AppData/Local/Meitou/versions/0.27.0")) if Path("/mnt/c/Users").exists() else []
    return found[0] if found else Path(os.environ.get("LOCALAPPDATA", "")) / "Meitou" / "versions" / "0.27.0"


GAME = game_folder()
REFCHECK = MODS / "_dual/RefCheck/bin/Release/net10.0/RefCheck.exe"   # a check tool only: nothing of _dual is built in or shipped
JITALL = MODS / "_n23-tools/JitAll/bin/Release/net11.0/JitAll.dll"
BUILD = ROOT / "bin/Release/net11.0"
CORE = ROOT / "Core/bin/Release/net11.0"
DLLS = [("ProvingGrounds.Core.dll", CORE), ("ProvingGroundsMeitou.dll", BUILD)]
REQUIRED = ["meitou.json", "ProvingGroundsMeitou.mod", "README.txt", "LICENSE", "NOTICE.md"]
# Written by the mod on its first start in the player's mod folder (task 2.6, like the original); a shipped copy would overwrite the
# player's edits on every update. recovered/ (task 2.4) is the player's too.
# The three logs (task 2.7: pg_debug.log, pg_combat_debug.log, pg_challenge_debug.log) are written there too.
NEVER_SHIP = ["pg_config.json*", "recovered", "pg_*debug.log"]   # globs: pg_config.json and its .tmp / .write.tmp / .restore companions
# What builds the two DLLs, plus the licences and the docs README.txt and NOTICE.md point at (task 9.4c). Not: Tests/ (Tests/Golden is
# 53 MB of generated data), Check/, golden/, upstream/ (Shutori's own public source, linked from NOTICE.md), the rest of docs/, tools/scenarios.
SOURCE_PATHS = ["Core", "src", "ProvingGroundsMeitou.csproj", "Directory.Build.props", "meitou.json", "ProvingGroundsMeitou.mod",
                "README.txt", "LICENSE", "NOTICE.md", "tools/package.py", "tools/notice.py", "docs/port-map.md", "docs/divergences.md",
                "docs/versions.md", "docs/api.md"]
BUILD_TXT = """Proving Grounds for Meitou: building from this source (GPLv3, see ProvingGrounds/LICENSE and ProvingGrounds/NOTICE.md)

Layout: ProvingGrounds/ is the mod's source; it needs nothing outside that folder.

Needs: the .NET 11 SDK and Meitou 0.27.0 installed (the build references that game's MeitouClient.dll, Meitou.Simulation.dll,
Meitou.Data.dll, Meitou.Core.dll and 0Harmony.dll and does not copy them). Directory.Build.props looks for the game in
%LOCALAPPDATA%\\Meitou\\versions\\0.27.0. Another folder: dotnet build -p:GameDir=<folder holding MeitouClient.dll>.

Build:   cd ProvingGrounds
         dotnet build -c Release ProvingGroundsMeitou.csproj
Output:  bin/Release/net11.0/ProvingGroundsMeitou.dll and bin/Release/net11.0/ProvingGrounds.Core.dll (net11.0)
Install: copy those two DLLs with meitou.json, ProvingGroundsMeitou.mod, README.txt, LICENSE and NOTICE.md into one mod folder.
The mod needs the original Proving Grounds (Steam Workshop 3774745195) enabled above it, and Meitou 0.27.0 or newer.

tools/package.py is the script the release uses (it also runs two check tools that are not part of this source and use
fixed paths of the author's PC). tools/notice.py regenerates NOTICE.md's list from docs/port-map.md.
"""


def win(p):
    m = re.match(r"^/mnt/([a-z])/(.*)$", str(Path(p).resolve()))
    if not m:
        sys.exit(f"not a Windows drive path: {p}")
    return f"{m.group(1).upper()}:\\" + m.group(2).replace("/", "\\")


def write_source_zip(path):
    """dist/source.zip: HEAD's SOURCE_PATHS under ProvingGrounds/ and BUILD.txt (no git history)."""
    r = subprocess.run(["git", "archive", "--format=zip", "--prefix=ProvingGrounds/", "HEAD", "--"] + SOURCE_PATHS, cwd=ROOT,
                       capture_output=True)
    if r.returncode != 0:
        sys.exit("git archive failed: " + r.stderr.decode(errors="replace"))
    with zipfile.ZipFile(io.BytesIO(r.stdout)) as src, zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as out:
        for info in src.infolist():
            out.writestr(info, src.read(info), compress_type=zipfile.ZIP_DEFLATED)
        out.writestr("BUILD.txt", BUILD_TXT.replace("\n", "\r\n"))
    print(f"  source.zip: {path.stat().st_size // 1024} KB")


def jitall(dlls):
    """JitAll over the shipped DLLs with the game's DLLs (a .bat: WSL passes no environment to a Windows program, and cmd cannot start in a
    WSL path). Returns (ok, last line, the problem lines)."""
    work = ROOT / "obj"
    work.mkdir(exist_ok=True)
    out = work / "jitall.txt"
    bat = work / "jitall.bat"
    out.unlink(missing_ok=True)
    args = " ".join(f'"{win(d)}"' for d in dlls)
    bat.write_bytes((f"@echo off\r\nset DOTNET_ROOT={win(DOTNET.parent)}\r\ncd /d {win(work)}\r\n"
                     f'"{win(DOTNET)}" "{win(JITALL)}" "{win(GAME)}" {args} > "{win(out)}" 2>&1\r\n').encode())
    r = subprocess.run([CMD, "/c", win(bat)], cwd="/mnt/c/Users", capture_output=True, text=True, errors="replace")
    text = out.read_text(errors="replace").strip() if out.is_file() else ""
    lines = text.splitlines()
    last = lines[-1] if lines else "(no output from JitAll)"
    return r.returncode == 0 and last.startswith("OK ") and last.endswith(" 0 problems"), last, lines[:-1]


def main():
    if not REFCHECK.is_file():
        sys.exit(f"RefCheck not found at {REFCHECK}")
    if not JITALL.is_file():
        sys.exit(f"JitAll not found at {JITALL}")
    if not (GAME / "MeitouClient.dll").is_file():
        sys.exit(f"Meitou 0.27.0 not found at {GAME} (set PG_GAME_DIR)")
    missing = [n for n in REQUIRED if not (ROOT / n).is_file()]
    if missing:
        sys.exit(f"missing from the source folder: {', '.join(missing)}")
    dirty = subprocess.run(["git", "status", "--porcelain", "--"] + SOURCE_PATHS, cwd=ROOT, capture_output=True, text=True).stdout
    if dirty.strip():
        sys.exit("uncommitted changes in the shipped source (source.zip is made from HEAD): commit them first\n" + dirty)
    r = subprocess.run([str(DOTNET), "build", "-c", "Release", "-nologo", "-v:q", f"-p:GameDir={win(GAME)}", "ProvingGroundsMeitou.csproj"], cwd=ROOT,
                       capture_output=True, text=True, errors="replace")
    if r.returncode != 0:
        print((r.stdout + r.stderr)[-3000:])
        sys.exit("build failed")
    missing = [str(folder / name) for name, folder in DLLS if not (folder / name).is_file()]
    if missing:
        sys.exit(f"the build did not produce: {', '.join(missing)}")
    dist = ROOT / "dist"
    if dist.exists():
        shutil.rmtree(dist)
    dist.mkdir()
    for name, folder in DLLS:
        shutil.copy2(folder / name, dist / name)
    for name in REQUIRED:
        shutil.copy2(ROOT / name, dist / name)
    layouts = sorted((ROOT / "layouts").glob("*.layout"))
    if layouts:
        (dist / "layouts").mkdir()
        for f in layouts:
            shutil.copy2(f, dist / "layouts" / f.name)
    write_source_zip(dist / "source.zip")
    failed = 0
    print(f"  checked against {win(GAME)}")
    for name, _ in DLLS:
        r = subprocess.run([str(REFCHECK), win(dist / name), win(GAME), win(dist)], capture_output=True, text=True, errors="replace")
        out = (r.stdout + r.stderr).strip()
        print(f"  RefCheck {name}: {out.splitlines()[-1] if out else '(no output from RefCheck)'}")
        if r.returncode != 0 or not out:
            failed += 1
            print("\n".join("      " + l for l in out.splitlines()[:-1][:25]))
    ok, last, problems = jitall([dist / name for name, _ in DLLS])
    print(f"  JitAll: {last}")
    if not ok:
        failed += 1
        print("\n".join("      " + l for l in problems[:25]))
    print(f"  dist: {', '.join(sorted(p.name for p in dist.iterdir()))}")
    shipped = sorted({p.name for n in NEVER_SHIP for p in dist.glob(n)})
    if shipped:
        sys.exit(f"dist holds {', '.join(shipped)}: the player's files must never ship")
    if failed:
        sys.exit(f"{failed} check(s) failed")
    print("OK")


if __name__ == "__main__":
    main()
