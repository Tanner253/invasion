"""Serves the web build on this machine the way the host does: Brotli files with the right headers.

    python serve.py [port]
"""
import http.server
import os
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Builds", "Web")


class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *a, **k):
        super().__init__(*a, directory=ROOT, **k)

    def guess_type(self, path):
        p = path[:-3] if path.endswith(".br") else path
        return {".wasm": "application/wasm", ".js": "application/javascript", ".data": "application/octet-stream"}.get(os.path.splitext(p)[1]) or super().guess_type(p)

    def end_headers(self):
        if self.path.split("?")[0].endswith(".br"):
            self.send_header("Content-Encoding", "br")
        self.send_header("Cache-Control", "no-store")
        super().end_headers()

    def log_message(self, *a):
        pass

    # GET /api/... goes to the ranked server, as the host's rewrite does (vercel.json), so the board and the
    # season read live. Only reads: tickets and runs need the page and the server on one site (the cookie).
    def do_GET(self):
        if API and self.path.startswith("/api/"):
            import urllib.error
            import urllib.request
            try:
                with urllib.request.urlopen(API + self.path, timeout=20) as r:
                    body, code, kind = r.read(), r.status, r.headers.get("Content-Type", "application/json")
            except urllib.error.HTTPError as e:
                body, code, kind = e.read(), e.code, e.headers.get("Content-Type", "application/json")
            except Exception:
                body, code, kind = b'{"ok":false,"reason":"offline"}', 502, "application/json"
            self.send_response(code)
            self.send_header("Content-Type", kind)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return
        super().do_GET()


# Where GET /api/... is sent: HORDE_API if set. INVASION has no ranked server yet, so by default it is off (the
# page then serves the game alone; RANKED and the board say they are offline).
API = os.environ.get("HORDE_API", "").rstrip("/")


port = int(sys.argv[1]) if len(sys.argv) > 1 else 8123
print("serving", os.path.abspath(ROOT), "on", port, flush=True)
http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler).serve_forever()
