"""Filter between the headset and the Whisper server.

On unclear audio Whisper falls into loops and echoes its own bias prompt
("the king the queen the king the the ..."). The app shows whatever comes back,
so this proxy cleans the transcript before it reaches the headset:

  - immediate repeats are collapsed ("the the king" -> "the king")
  - output that is still loop-like or far longer than any chess command is
    replaced by an empty text, which the app silently ignores

    python voice-proxy.py [--listen 8011] [--upstream http://127.0.0.1:8001]

The headset reaches it through 'adb reverse tcp:8001 tcp:8011'.
"""

import argparse
import json
import re
import sys
import time
import urllib.error
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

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
        with open(LOG_PATH, "a", encoding="utf-8") as f:
            f.write(f"{stamp} {line}\n")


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


def main():
    global LOG_PATH
    parser = argparse.ArgumentParser()
    parser.add_argument("--listen", type=int, default=8011)
    parser.add_argument("--upstream", default="http://127.0.0.1:8001")
    parser.add_argument("--log")
    args = parser.parse_args()
    Proxy.upstream = args.upstream.rstrip("/")
    LOG_PATH = args.log
    server = ThreadingHTTPServer(("127.0.0.1", args.listen), Proxy)
    log(f"voice-proxy on 127.0.0.1:{args.listen} -> {Proxy.upstream}")
    server.serve_forever()


if __name__ == "__main__":
    sys.exit(main())
