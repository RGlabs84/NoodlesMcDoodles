#!/usr/bin/env python3
"""Fold the NoodlesMcDoodles release package (adapted 2026-12-23 from Fatty/fold-package.py; replaces pack_hexium.py).

One zip, uploaded unchanged to Hexium AND Thunderstore: HexiumDist/NoodlesMcDoodles-v<ver>.zip, holding manifest.json,
icon.png, README, CHANGELOG, LICENSE and plugins/NoodlesMcDoodles.dll + .pdb. The README is forged from README.src.md
(README schema v4.1).

USAGE
    python3 tools/fold.py --build DIR [--check-badges]   take the TESTED DLL and PDB from DIR, forge, check, fold
    --force        rebuild a zip that exists (never one that was uploaded)
    --out-dir DIR  write the zip there instead (trial)

Every entry carries the time of the fold (owner, 2026-12-13): BepInEx reuses its cached plugin entry when a DLL's path and
write time match, so a fixed stamp made an update run under the old version's metadata. The zip that is tested is the zip
that ships, never a refold. Each fold is recorded in RELEASE-FOLDS.tsv.
"""
import glob
import hashlib
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import time
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def _libs_tools():
    for c in (os.environ.get("LIBS_TOOLS", ""), os.path.join(ROOT, "..", "libs-Tools"),
              os.path.expanduser("~/WubarrkCODING/libs-Tools")):
        if c and os.path.isfile(os.path.join(c, "pdb_match.py")):
            return os.path.abspath(c)
    raise SystemExit("libs-Tools/pdb_match.py not found (set LIBS_TOOLS)")


LIBS = _libs_tools()
sys.dont_write_bytecode = True
sys.path.insert(0, LIBS)
from pdb_match import check as pdb_check  # noqa: E402

NAME = "NoodlesMcDoodles"
HEX = os.path.join(ROOT, "HexiumDist")
BUILD = os.path.abspath(sys.argv[sys.argv.index("--build") + 1]) if "--build" in sys.argv else os.path.join(ROOT, "bin")
BUILT_DLL = os.path.join(BUILD, f"{NAME}.dll")
BUILT_PDB = os.path.join(BUILD, f"{NAME}.pdb")
FORGE = os.path.join(LIBS, "readme-forge", "forge_readme.py")

ENTRIES = ["manifest.json", "icon.png", "README.md", "CHANGELOG.md", "LICENSE.md",
           f"plugins/{NAME}.dll", f"plugins/{NAME}.pdb"]
MAX_DESCRIPTION = 250   # Thunderstore's limit
PRE_RELEASE = r"-(alpha|beta|rc)\.[1-9][0-9]*"

# What goes into the DLL. A build older than any of these is not the code that would ship.
SOURCES = ["src/*.cs", "src/*/*.cs", "src/*/*/*.cs", f"{NAME}.csproj", "Directory.Build.props"]

# DebuggableAttribute(DisableOptimizations | ...) as it sits in a Debug build; bin/ is the same folder for both.
DEBUG_BUILD_MARK = b"\x01\x00\x07\x01\x00\x00\x00\x00"


def md5(data):
    return hashlib.md5(data).hexdigest()


def read(path):
    with open(path, "rb") as fh:
        return fh.read()


def text(path):
    return read(path).decode("utf-8-sig") if os.path.isfile(path) else ""


def code_versions():
    csproj = re.search(r"<Version>([^<]+)</Version>", text(os.path.join(ROOT, f"{NAME}.csproj")))
    plugin = re.search(r'const string PLUGIN_VERSION\s*=\s*"([^"]+)"', text(os.path.join(ROOT, "src", "Core", "PluginInfo.cs")))
    return (csproj.group(1) if csproj else None, plugin.group(1) if plugin else None)


def newer_sources():
    built = os.path.getmtime(BUILT_DLL)
    found = [p for pattern in SOURCES for p in glob.glob(os.path.join(ROOT, pattern))]
    return sorted(os.path.relpath(p, ROOT) for p in found if os.path.getmtime(p) > built)


def pdb_documents(path):
    """The source paths a portable PDB records. pdb_match.py searches for "/home/" as one string, but these are stored
    split into parts, so a full source path gets past it: they are read out here."""
    data = read(path)
    pos = 16 + struct.unpack_from("<I", data, 12)[0]
    count = struct.unpack_from("<H", data, pos + 2)[0]
    pos += 4
    streams = {}
    for _ in range(count):
        off, size = struct.unpack_from("<II", data, pos)
        pos += 8
        end = data.index(b"\0", pos)
        streams[data[pos:end].decode("ascii")] = data[off:off + size]
        pos = (end + 4) & ~3

    blob, table = streams["#Blob"], streams["#~"]

    def compressed(i):
        x = blob[i]
        if x & 0x80 == 0:
            return x, i + 1
        if x & 0xC0 == 0x80:
            return ((x & 0x3F) << 8) | blob[i + 1], i + 2
        return ((x & 0x1F) << 24) | (blob[i + 1] << 16) | (blob[i + 2] << 8) | blob[i + 3], i + 4

    heaps = table[6]
    valid = struct.unpack_from("<Q", table, 8)[0]
    at, rows = 24, {}
    for i in range(64):
        if valid >> i & 1:
            rows[i] = struct.unpack_from("<I", table, at)[0]
            at += 4
    if not rows or min(rows) != 0x30:   # Document is the first table of a stand-alone portable PDB
        raise ValueError("no Document table")
    blob_index = 4 if heaps & 4 else 2
    guid_index = 4 if heaps & 2 else 2
    row_size = 2 * blob_index + 2 * guid_index

    names = []
    for r in range(rows[0x30]):
        index = struct.unpack_from("<I" if blob_index == 4 else "<H", table, at + r * row_size)[0]
        length, i = compressed(index)
        end = i + length
        separator = chr(blob[i]) if blob[i] else ""
        i += 1
        parts = []
        while i < end:
            part, i = compressed(i)
            if part == 0:
                parts.append("")
            else:
                n, j = compressed(part)
                parts.append(blob[j:j + n].decode("utf-8", "replace"))
        names.append(separator.join(parts))
    return names


def stage():
    """Copy the build into HexiumDist/plugins/, after the checks that say it is the build to ship."""
    missing = [os.path.relpath(p, ROOT) for p in (BUILT_DLL, BUILT_PDB) if not os.path.isfile(p)]
    if missing:
        return [f"no build: {', '.join(missing)} (dotnet build -c Release)"]
    errors = []
    stale = newer_sources()
    if stale:
        errors.append(f"the build is older than {', '.join(stale[:6])}{' ...' if len(stale) > 6 else ''} - rebuild")
    if DEBUG_BUILD_MARK in read(BUILT_DLL):
        errors.append("bin/ holds a Debug build (dotnet build -c Release)")
    if not errors:
        os.makedirs(os.path.join(HEX, "plugins"), exist_ok=True)
        for src in (BUILT_DLL, BUILT_PDB):
            shutil.copy2(src, os.path.join(HEX, "plugins", os.path.basename(src)))
    return errors


def validate():
    errors, notes = [], []

    def need(ok, message):
        if not ok:
            errors.append(message)

    csproj_version, plugin_version = code_versions()
    need(csproj_version and csproj_version == plugin_version,
         f"csproj <Version> ({csproj_version}) and PluginInfo.PLUGIN_VERSION ({plugin_version}) disagree")
    need(re.fullmatch(r"\d+\.\d+\.\d+", plugin_version or "") is not None,
         f"PluginInfo.PLUGIN_VERSION {plugin_version!r} must stay plain Major.Minor.Patch")

    for name in ENTRIES:
        need(os.path.isfile(os.path.join(HEX, name)), f"missing: HexiumDist/{name}")

    staged = os.path.join(HEX, "plugins", f"{NAME}.dll")
    staged_pdb = os.path.join(HEX, "plugins", f"{NAME}.pdb")
    if os.path.isfile(staged) and os.path.isfile(BUILT_DLL):
        need(md5(read(staged)) == md5(read(BUILT_DLL)), "HexiumDist/plugins DLL is not the build in bin/ (stale copy)")
    if os.path.isfile(staged) and os.path.isfile(staged_pdb):
        ok, msg = pdb_check(staged, staged_pdb)
        need(ok, "PDB: " + msg)
        if ok:
            notes.append(msg)
            try:
                documents = pdb_documents(staged_pdb)
                # "/_/" is the neutral root libs-Tools/pdb_match.py allows; it is no folder on any machine.
                full = [d for d in documents if (d.startswith(("/", "\\")) and not d.startswith("/_/")) or re.match(r"[A-Za-z]:", d)]
                need(documents and not full,
                     f"PDB records {len(full)} of {len(documents)} source paths in full (add a <PathMap> entry): {full[:3]}")
                if documents and not full:
                    notes.append(f"PDB source paths: 0 full paths in {len(documents)}")
            except Exception as e:
                need(False, f"PDB source paths could not be read ({e})")

    m = json.loads(text(os.path.join(HEX, "manifest.json")))
    v = m.get("version_number") or ""
    need(m.get("name") == NAME, f"manifest name is {m.get('name')!r}, expected {NAME!r}")
    need(re.fullmatch(re.escape(csproj_version or "") + "(" + PRE_RELEASE + ")?", v) is not None,
         f"manifest version {v!r} does not match the plugin version {csproj_version}")
    need(len(m.get("description", "")) <= MAX_DESCRIPTION, f"description is over {MAX_DESCRIPTION} characters")
    need(bool(m.get("dependencies")), "manifest lists no dependencies")
    need(re.fullmatch(r"[A-Za-z0-9_]+", m.get("name") or "") is not None, "name may only hold letters, digits and _")
    need(m.get("website_url", "").startswith("https://"), "website_url must be https://")
    icon = read(os.path.join(HEX, "icon.png")) if os.path.isfile(os.path.join(HEX, "icon.png")) else b""
    need(icon[:8] == b"\x89PNG\r\n\x1a\n" and icon[16:24] == (256).to_bytes(4, "big") * 2, "icon.png must be a 256x256 PNG")

    readme = text(os.path.join(HEX, "README.md"))
    # README schema v4.1 since 1.1.1: the page is FORGED from README.src.md (forge_readme() below), with the four markers.
    lines = readme.splitlines()
    need(lines[:4] == ["<!-- README schema v3 -->", "<!-- README schema v3.1 -->", "<!-- README schema v4 -->", "<!-- README schema v4.1 -->"],
         "README lines 1-4 are not the schema v3 / v3.1 / v4 / v4.1 markers (README.src.md must declare v4.1 on its first line; forge it)")
    need("](#" not in readme and '<a href="#' not in readme, "README has jump links (stores break them)")
    need(re.search(r"!\[[^\]]*\]\((?!https://)", readme) is None, "README has an image without an https:// address")
    need(f"VERSION-{v.replace('-', '--')}-" in readme, f"README VERSION badge does not say {v}")
    need(f"NEW_IN_{v.replace('-', '--')}-" in readme, f"README has no NEW IN {v} banner")
    changelog = text(os.path.join(HEX, "CHANGELOG.md"))
    need(f"## [{v}]" in changelog, f"CHANGELOG has no '## [{v}]' section")

    release = re.fullmatch(r"\d+\.\d+\.\d+", v) is not None
    notes.append("RELEASE: one zip for Hexium AND Thunderstore" if release
                 else "PRE-RELEASE: Hexium only (Thunderstore takes plain Major.Minor.Patch only)")
    return m, release, errors, notes


# The fold's one entry time, set once at the start of main(). A zip time is DOS time: two-second resolution and no time
# zone. It is written in LOCAL time because that is how every extractor reads it back (.NET's ZipFile, Windows' Explorer and
# tar all treat it as local), so an extracted file shows the real time it was packed on this machine's clock. BepInEx only
# needs it to differ from the last release's; the odd second is dropped because the format cannot hold it.
FOLD_TIME = None


def fold_time_now():
    t = time.localtime()
    return (t.tm_year, t.tm_mon, t.tm_mday, t.tm_hour, t.tm_min, t.tm_sec - t.tm_sec % 2)


def fold(out_path):
    tmp = out_path + ".tmp"
    with zipfile.ZipFile(tmp, "w", zipfile.ZIP_DEFLATED) as zf:
        for entry in ENTRIES:
            info = zipfile.ZipInfo(entry, date_time=FOLD_TIME)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            zf.writestr(info, read(os.path.join(HEX, entry)))
    with zipfile.ZipFile(tmp) as zf:
        assert zf.testzip() is None, "zip integrity check failed"
        assert zf.namelist() == ENTRIES, f"unexpected entries: {zf.namelist()}"
        for entry in ENTRIES:
            assert zf.read(entry) == read(os.path.join(HEX, entry)), f"{entry} in the zip differs from the file on disk"
    os.replace(tmp, out_path)


def describe(path):
    with zipfile.ZipFile(path) as zf:
        m = json.loads(zf.read("manifest.json").decode("utf-8-sig"))
        dll = md5(zf.read(f"plugins/{NAME}.dll"))
        print(f"    {os.path.relpath(path, ROOT)}  {os.path.getsize(path):,} bytes  md5 {md5(read(path))[:12]}")
        for i in zf.infolist():
            print(f"      {i.file_size:>11,}  {i.filename}")
    print(f"    manifest: name={m['name']}  version={m['version_number']}  dependencies={', '.join(m['dependencies'])}")
    print(f"    inner DLL md5 {dll}")
    zip_sha = hashlib.sha256(read(path)).hexdigest()
    stamp = "%04d-%02d-%02d %02d:%02d:%02d local" % FOLD_TIME
    with zipfile.ZipFile(path) as zf:
        dll_sha = hashlib.sha256(zf.read(f"plugins/{NAME}.dll")).hexdigest()
    print(f"    entry time {stamp} (every entry)")
    print(f"    zip sha256 {zip_sha}")
    print(f"    inner DLL sha256 {dll_sha}")
    # The release record: one row per fold, appended, never rewritten (the zip's own hash changes on every fold now).
    rec = os.path.join(ROOT, "RELEASE-FOLDS.tsv")
    new = not os.path.exists(rec)
    with open(rec, "a", encoding="utf-8", newline="\n") as f:
        if new:
            f.write("# folded_at\tversion\tzip\tbytes\tzip_sha256\tdll_sha256  (fold.py appends one row per fold; owner, 2026-12-13)\n")
        f.write(f"{stamp}\t{m['version_number']}\t{os.path.basename(path)}\t{os.path.getsize(path)}\t{zip_sha}\t{dll_sha}\n")
    print(f"    recorded in {os.path.relpath(rec, ROOT)}")


def forge_readme(check_badges):
    """HexiumDist/README.md is FORGED from README.src.md (README schema v4.1 since 1.1.1, libs-Tools/readme-forge), never edited
    by hand. Runs AFTER stage(): the forge compares each shot's dll_sha256 with plugins/NoodlesMcDoodles.dll beside the manifest."""
    src = os.path.join(ROOT, "README.src.md")
    if not os.path.isfile(src):
        return ["no README.src.md: the README would not be forged"]
    if not os.path.isfile(FORGE):
        return [f"no README forge at {FORGE}"]
    # -X utf8: -I ignores PYTHONUTF8, and the forge's rune summary dies on a cp1252 pipe (Let It Grow 0.5.0).
    cmd = [sys.executable, "-X", "utf8", "-I", FORGE, src, os.path.join(HEX, "README.md"),
           "--manifest", os.path.join(HEX, "manifest.json"), "--code-root", ROOT, "--schema", "4"] + (["--check-badges"] if check_badges else [])
    return [] if subprocess.call(cmd) == 0 else ["the README did not forge (every reason is printed above)"]


def store_texts():
    """README schema v4.1.2 rules 3 and 4: README and CHANGELOG fit Thunderstore, and the changelog headings are the studio's format."""
    checker = os.path.join(LIBS, "readme-forge", "check_store_texts.py")
    if not os.path.isfile(checker):
        return [f"no store-text checker at {checker}"]
    return [] if subprocess.call([sys.executable, "-X", "utf8", "-I", checker, HEX]) == 0 else ["store texts FAIL (printed above)"]


def main(argv):
    global FOLD_TIME
    FOLD_TIME = fold_time_now()   # one time for every entry of this fold, taken once, at the start
    force = "--force" in argv
    out_dir = None
    if "--out-dir" in argv:
        out_dir = os.path.abspath(argv[argv.index("--out-dir") + 1])
        os.makedirs(out_dir, exist_ok=True)

    # A frozen zip is checked for nothing and touched by nothing, its staged files included.
    version = json.loads(text(os.path.join(HEX, "manifest.json"))).get("version_number", "")
    release = re.fullmatch(r"\d+\.\d+\.\d+", version) is not None
    out_path = os.path.join(out_dir or HEX, f"{NAME}-v{version}.zip" if release else f"{NAME}-v{version}-hexium.zip")
    if os.path.exists(out_path) and not force:
        print(f"    {os.path.relpath(out_path, ROOT)} already exists - left alone (--force to rebuild; "
              "an uploaded version is frozen, bump the version instead)")
        return 0

    errors = stage()
    if not errors:
        errors = forge_readme("--check-badges" in argv)
    if not errors:
        errors = store_texts()
    if not errors:
        _, release, errors, notes = validate()
        for note in notes:
            print("note:", note)
    if errors:
        print("NOT FOLDING - fix these first:")
        for e in errors:
            print("  -", e)
        return 1

    fold(out_path)
    describe(out_path)
    print("Upload this same zip to Hexium AND Thunderstore." if release else "Pre-release: upload to Hexium only.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
