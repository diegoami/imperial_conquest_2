#!/usr/bin/env python3
"""Check that packaged web assets match the reviewed uncompressed publish."""

from pathlib import Path
import sys
from zipfile import ZipFile


def main():
    apk, published = map(Path, sys.argv[1:])
    prefix = ("base/" if apk.suffix == ".aab" else "") + "assets/wwwroot/"
    expected = {
        file.relative_to(published).as_posix()
        for file in published.rglob("*")
        if file.is_file() and file.suffix not in (".br", ".gz")
    }
    assert any(name.startswith("_framework/") and name.endswith(".wasm") for name in expected), (
        "The reference publish must contain the WASM framework"
    )
    with ZipFile(apk) as archive:
        actual = {
            name.removeprefix(prefix)
            for name in archive.namelist()
            if name.startswith(prefix) and not name.endswith("/")
        }
        assert actual == expected, (
            f"Missing assets {sorted(expected - actual)}; unexpected assets {sorted(actual - expected)}"
        )
        for name in sorted(expected):
            assert archive.read(prefix + name) == (published / name).read_bytes(), name
    print(f"{apk.name} contains the {len(expected)} byte-identical local web assets.")


if __name__ == "__main__":
    main()
