"""Serve a published browser build and the desktop campaigns over loopback."""

import argparse
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlsplit


DATA = Path(__file__).resolve().parents[1] / "data"
DESKTOP_FILES = {
    f"/local-classical/{name}": DATA / name
    for name in (
        "scenarios/classical-mediterranean.json",
        "scenarios/example-classical-improved.json",
        "worlds/classical-mediterranean.json",
        "worlds/classical-mediterranean.terrain.b64",
        "rulesets/classical-faithful.json",
        "rulesets/improved.json",
    )
}


class LocalClassicalHandler(SimpleHTTPRequestHandler):
    def parse_request(self):
        if not super().parse_request():
            return False
        port = self.server.server_address[1]
        if self.headers.get("Host") not in (f"127.0.0.1:{port}", f"localhost:{port}"):
            self.send_error(403, "Use the local preview address")
            return False
        return True

    def translate_path(self, path):
        desktop = DESKTOP_FILES.get(urlsplit(path).path)
        return str(desktop) if desktop is not None else super().translate_path(path)

    def end_headers(self):
        if urlsplit(self.path).path in DESKTOP_FILES:
            self.send_header("Cache-Control", "no-store")
        super().end_headers()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("wwwroot", type=Path, help="wwwroot of the local-enabled browser publish")
    parser.add_argument("--port", type=int, default=8818)
    args = parser.parse_args()
    root = args.wwwroot.resolve()
    if not (root / "index.html").is_file() or not (root / "_framework").is_dir():
        parser.error(f"{root} is not a published browser wwwroot")
    for path in DESKTOP_FILES.values():
        if not path.is_file():
            parser.error(f"missing desktop campaign input: {path}")
    handler = partial(LocalClassicalHandler, directory=str(root))
    with ThreadingHTTPServer(("127.0.0.1", args.port), handler) as server:
        print(f"Desktop Classical preview: http://127.0.0.1:{server.server_address[1]}/", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass


if __name__ == "__main__":
    main()
