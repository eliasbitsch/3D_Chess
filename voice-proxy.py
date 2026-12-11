"""Filter between the headset and the Whisper server.

On unclear audio Whisper falls into loops and echoes its own bias prompt
("the king the queen the king the the ..."). The app shows whatever comes back,
so this proxy cleans the transcript before it reaches the headset:

  - immediate repeats are collapsed ("the the king" -> "the king")
  - output that is still loop-like or far longer than any chess command is
    replaced by an empty text, which the app silently ignores

    python voice-proxy.py [--listen 8011] [--upstream http://127.0.0.1:8006] [--local-only]

The headset reaches it in one of two ways, and tries them in this order:

  1. 'adb reverse tcp:8001 tcp:8011' (USB or wireless adb) - needs no firewall rule.
  2. Over the WLAN. The proxy broadcasts a beacon "WIZCHESS-VOICE 1 <port>" to UDP
     BEACON_PORT once a second from every LAN address of this machine; the headset takes
     the sender address of the beacon, so a new DHCP address is found within a second.
     Outgoing broadcasts pass the firewall; the inbound TCP port needs the one-time rule
     from tools/allow-voice-firewall.ps1.
"""

import argparse
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
import ipaddress
import socket
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

BEACON_PORT = 8012
BEACON_EVERY_SEC = 1.0

# Longest real commands are around eight words ("move the knight from g1 to f3").
MAX_WORDS = 12
# Below this share of distinct words a transcript of MIN_WORDS_FOR_RATIO or more is a loop.
MIN_UNIQUE_RATIO = 0.5
MIN_WORDS_FOR_RATIO = 6

LOG_PATH = None


def _norm(word):
    return re.sub(r"[^\w]", "", word.lower())


def collapse_repeats(words):
    """Drops immediately repeated n-grams (n = 4 down to 1), keeping the first copy."""
    changed = True
    while changed:
        changed = False
        for n in range(4, 0, -1):
            i = 0
            out = []
            while i < len(words):
                gram = [_norm(w) for w in words[i:i + n]]
                prev = [_norm(w) for w in out[-n:]] if len(out) >= n else None
                if len(gram) == n and prev == gram and any(gram):
                    i += n
                    changed = True
                    continue
                out.append(words[i])
                i += 1
            words = out
    return words


def clean(text):
    """Returns (cleaned_text, reason). Empty text means: drop it."""
    words = text.split()
    if not words:
        return "", "empty"

    norm = [w for w in (_norm(w) for w in words) if w]
    if len(norm) >= MIN_WORDS_FOR_RATIO and len(set(norm)) / len(norm) < MIN_UNIQUE_RATIO:
        return "", f"loop ({len(set(norm))}/{len(norm)} distinct)"

    collapsed = collapse_repeats(words)
    if len(collapsed) > MAX_WORDS:
        return "", f"too long ({len(collapsed)} words)"

    result = " ".join(collapsed)
    return result, "ok" if result == text.strip() else "collapsed"


def log(line):
    stamp = time.strftime("%H:%M:%S")
    print(f"{stamp} {line}", flush=True)
    if LOG_PATH:
        # A log file that cannot be written must not take the proxy (or the beacon thread)
        # down: start-voice.sh points it into 3D_Chess/Builds, which only exists after a build.
        try:
            with open(LOG_PATH, "a", encoding="utf-8") as f:
                f.write(f"{stamp} {line}\n")
        except OSError as error:
            print(f"{stamp} (log file {LOG_PATH} not writable: {error})", flush=True)


class Proxy(BaseHTTPRequestHandler):
    upstream = "http://127.0.0.1:8001"

    def _forward(self, method):
        length = int(self.headers.get("Content-Length") or 0)
        body = self.rfile.read(length) if length else None
        headers = {k: v for k, v in self.headers.items()
                   if k.lower() not in ("host", "content-length", "connection")}
        request = urllib.request.Request(self.upstream + self.path, data=body,
                                         headers=headers, method=method)
        try:
            with urllib.request.urlopen(request, timeout=120) as response:
                status, payload = response.status, response.read()
                content_type = response.headers.get("Content-Type", "application/json")
        except urllib.error.HTTPError as error:
            status, payload = error.code, error.read()
            content_type = error.headers.get("Content-Type", "application/json")
        except Exception as error:  # upstream down
            status, payload, content_type = 502, json.dumps({"error": str(error)}).encode(), "application/json"

        # whisper.cpp's server has no /v1/models; the headset uses that path to check that
        # the laptop is there, so answer it here as long as the upstream itself is alive.
        if method == "GET" and self.path.startswith("/v1/models") and status == 404:
            status, content_type = 200, "application/json"
            payload = json.dumps({"object": "list", "data": [{"id": "whisper", "object": "model"}]}).encode()

        if method == "POST" and "transcriptions" in self.path and status == 200:
            payload = self._filter(payload)

        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    def _filter(self, payload):
        try:
            data = json.loads(payload)
        except ValueError:
            return payload
        text = data.get("text")
        if not isinstance(text, str) or not text.strip():
            return payload
        cleaned, reason = clean(text)
        if reason != "ok":
            log(f"{reason}: {text.strip()!r} -> {cleaned!r}")
        data["text"] = cleaned
        return json.dumps(data).encode()

    def do_GET(self):
        self._forward("GET")

    def do_POST(self):
        self._forward("POST")

    def log_message(self, *args):
        pass


def lan_addresses():
    """IPv4 addresses a headset on the same WLAN could reach. Loopback, link-local
    (169.254, unconfigured adapters), CGNAT (100.64/10, Tailscale) and the Hyper-V/WSL
    switch (172.16/12) are left out: a beacon from those would never arrive anyway."""
    try:
        candidates = socket.gethostbyname_ex(socket.gethostname())[2]
    except OSError:
        return []
    out = []
    for a in candidates:
        ip = ipaddress.ip_address(a)
        if ip.is_loopback or ip.is_link_local:
            continue
        if ip in ipaddress.ip_network("100.64.0.0/10") or ip in ipaddress.ip_network("172.16.0.0/12"):
            continue
        out.append(a)
    return out


def beacon(port):
    """Announces the proxy on every LAN address, re-reading the addresses each round so
    a DHCP change or a switch of WLAN is picked up without a restart."""
    message = f"WIZCHESS-VOICE 1 {port}".encode()
    announced = None
    while True:
        addresses = lan_addresses()
        if addresses != announced:
            log(f"beacon on {', '.join(addresses) or 'no LAN address'} -> udp/{BEACON_PORT}")
            announced = addresses
        for a in addresses:
            try:
                with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
                    s.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
                    s.bind((a, 0))  # picks the interface the broadcast leaves on
                    s.sendto(message, ("255.255.255.255", BEACON_PORT))
            except OSError:
                pass  # address vanished between lookup and send; next round fixes it
        time.sleep(BEACON_EVERY_SEC)


def main():
    global LOG_PATH
    parser = argparse.ArgumentParser()
    parser.add_argument("--listen", type=int, default=8011)
    parser.add_argument("--upstream", default="http://127.0.0.1:8006")
    parser.add_argument("--log")
    parser.add_argument("--local-only", action="store_true",
                        help="listen on 127.0.0.1 only (adb tunnel), no LAN access, no beacon")
    args = parser.parse_args()
    Proxy.upstream = args.upstream.rstrip("/")
    LOG_PATH = args.log
    if LOG_PATH:
        os.makedirs(os.path.dirname(os.path.abspath(LOG_PATH)), exist_ok=True)
    host = "127.0.0.1" if args.local_only else "0.0.0.0"
    server = ThreadingHTTPServer((host, args.listen), Proxy)
    log(f"voice-proxy on {host}:{args.listen} -> {Proxy.upstream}")
    if not args.local_only:
        threading.Thread(target=beacon, args=(args.listen,), daemon=True).start()
    server.serve_forever()


if __name__ == "__main__":
    sys.exit(main())
