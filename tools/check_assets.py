"""Check that every asset Tinkers Revived loads exists in the installed files.

Usage: python -P -E tools/check_assets.py <TinkersSatchel.dll> <catalog.json> <asset-paths.txt>
(-P -E rather than -I: UnityPy lives in the user site, which -I turns off.)

Plain lines in asset-paths.txt are container paths in the asset bundle that TinkersSatchel.dll carries
inside it. Lines starting with "key " are Addressables keys that must be in the game's catalog.
Prints PASS, FAIL or SKIP per line, then a RESULT line. Exit code 0 only when nothing failed.
"""
import base64
import json
import struct
import sys
from pathlib import Path

failures = 0
skips = 0


def check(name: str, ok: bool) -> None:
    global failures
    print(("PASS " if ok else "FAIL ") + name)
    if not ok:
        failures += 1


def skip(name: str) -> None:
    global skips
    print("SKIP " + name)
    skips += 1


def bundle_from_dll(data: bytes) -> bytes:
    """Slice the UnityFS bundle out of the DLL; its header carries the total size."""
    start = data.find(b"UnityFS\x00")
    if start < 0:
        raise ValueError("no UnityFS bundle in the DLL")
    # signature\0, uint32 format, version\0, revision\0, int64 size (big endian)
    p = start + len(b"UnityFS\x00") + 4
    p = data.index(b"\x00", p) + 1
    p = data.index(b"\x00", p) + 1
    size = struct.unpack(">q", data[p:p + 8])[0]
    return data[start:start + size]


def key_in_catalog(key_data: bytes, key: str) -> bool:
    """A string key is stored as a type byte (0 ASCII, 1 UTF-16), an int32 byte length, then the bytes."""
    ascii_form = key.encode("ascii")
    utf16_form = key.encode("utf-16-le")
    return (struct.pack("<bi", 0, len(ascii_form)) + ascii_form in key_data
            or struct.pack("<bi", 1, len(utf16_form)) + utf16_form in key_data)


def read_list(path: Path) -> tuple[list[str], list[str]]:
    bundle_paths, keys = [], []
    for raw in path.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        if line.startswith("key "):
            keys.append(line[4:].strip())
        else:
            bundle_paths.append(line)
    return bundle_paths, keys


def main(argv: list[str]) -> int:
    if len(argv) != 4:
        print(__doc__)
        return 2
    dll, catalog, listing = (Path(a) for a in argv[1:])
    bundle_paths, keys = read_list(listing)

    if not dll.is_file():
        for p in bundle_paths:
            skip(f"bundle {p} (TinkersSatchel.dll not found: {dll})")
    else:
        try:
            import UnityPy
        except ImportError:
            UnityPy = None
        if UnityPy is None:
            for p in bundle_paths:
                skip(f"bundle {p} (UnityPy not installed)")
        else:
            env = UnityPy.load(bundle_from_dll(dll.read_bytes()))
            container = {c.lower() for c in env.container.keys()}
            for p in bundle_paths:
                check(f"bundle {p}", p.lower() in container)

    if not catalog.is_file():
        for k in keys:
            skip(f"key {k} (catalog not found: {catalog})")
    else:
        key_data = base64.b64decode(json.loads(catalog.read_text(encoding="utf-8"))["m_KeyDataString"])
        for k in keys:
            check(f"key {k}", key_in_catalog(key_data, k))

    print(f"RESULT assets: {failures} failed, {skips} skipped")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
