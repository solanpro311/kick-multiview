"""Local server for Kick Multiview.

Serves index.html and proxies ONE thing: the master .m3u8 of a Kick stream
(its CORS only allows kick.com origins). Variant playlists and video segments
are CORS-open, so the browser fetches those directly.

Run: python server.py   ->  http://127.0.0.1:8765/
"""
import json
import urllib.parse
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

HOST, PORT = "127.0.0.1", 8765
HERE = Path(__file__).resolve().parent
UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36"
ALLOWED_SUFFIX = ".live-video.net"


def get(url, accept="*/*"):
    req = urllib.request.Request(url, headers={"User-Agent": UA, "Accept": accept})
    with urllib.request.urlopen(req, timeout=15) as r:
        return r.read()


class H(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def send(self, code, body, ctype):
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        u = urllib.parse.urlparse(self.path)
        q = urllib.parse.parse_qs(u.query)
        try:
            if u.path in ("/", "/index.html"):
                return self.send(200, (HERE / "index.html").read_bytes(), "text/html; charset=utf-8")
            if u.path == "/ping":
                return self.send(200, b"ok", "text/plain")
            if u.path == "/master":
                # ?u=<playback_url from kick api>  (only *.live-video.net allowed)
                target = q.get("u", [""])[0]
                host = urllib.parse.urlparse(target).hostname or ""
                if not (target.startswith("https://") and host.endswith(ALLOWED_SUFFIX)):
                    return self.send(400, b"bad url", "text/plain")
                return self.send(200, get(target), "application/vnd.apple.mpegurl")
            if u.path == "/channel":
                # fallback if the browser can't reach kick api directly
                slug = "".join(c for c in q.get("s", [""])[0] if c.isalnum() or c in "_-")
                data = get(f"https://kick.com/api/v2/channels/{slug}", "application/json")
                json.loads(data)
                return self.send(200, data, "application/json")
            self.send(404, b"not found", "text/plain")
        except Exception as e:
            self.send(502, str(e).encode(), "text/plain")


if __name__ == "__main__":
    ThreadingHTTPServer((HOST, PORT), H).serve_forever()
