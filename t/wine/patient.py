"""Stands between the app and MusicBrainz, and asks again when it is busy, so that a test doesn't depend on that.

With "canned" as an argument it makes up the answers for one song, for places where MusicBrainz can't be reached.
With "stall" it does that too, but leaves the first question about an album without an answer.
"""
import collections, http.server, json, subprocess, sys, threading, time

STALL = threading.Lock() if 'stall' in sys.argv else None
CANNED = STALL or 'canned' in sys.argv
lock, seen, last = threading.Lock(), collections.Counter(), [0.0]
REL, REC = 'aaaaaaaa-0000-4000-8000-000000000001', 'aaaaaaaa-0000-4000-8000-000000000002'
ARTIST = [{'name': 'Coldplay', 'joinphrase': '', 'artist': {'id': 'aaaaaaaa-0000-4000-8000-000000000003', 'name': 'Coldplay', 'sort-name': 'Coldplay'}}]
GROUP = {'id': 'aaaaaaaa-0000-4000-8000-000000000004', 'title': 'Parachutes', 'primary-type': 'Album', 'secondary-types': [], 'first-release-date': '2000-07-10', 'artist-credit': ARTIST}


def canned(path):
    if path.startswith('/ws/2/recording?'):
        return {'count': 1, 'recordings': [{'id': REC, 'score': 100, 'title': 'Yellow', 'length': 5000, 'artist-credit': ARTIST,
            'first-release-date': '2000-06-26', 'releases': [{'id': REL, 'title': 'Parachutes', 'status': 'Official', 'date': '2000-07-10',
            'country': 'GB', 'release-group': GROUP, 'artist-credit': ARTIST, 'media': [{'position': 1, 'format': 'CD', 'track-count': 1}]}]}]}
    recording = {'id': REC, 'title': 'Yellow', 'length': 5000, 'artist-credit': ARTIST, 'video': False}
    return {'id': REL, 'title': 'Parachutes', 'status': 'Official', 'date': '2000-07-10', 'country': 'GB', 'release-group': GROUP, 'artist-credit': ARTIST,
        'cover-art-archive': {'artwork': False, 'front': False, 'back': False, 'count': 0}, 'label-info': [], 'media': [{'position': 1, 'format': 'CD',
        'track-count': 1, 'track-offset': 0, 'tracks': [{'id': 'aaaaaaaa-0000-4000-8000-000000000005', 'position': 1, 'number': '1', 'title': 'Yellow',
        'length': 5000, 'artist-credit': ARTIST, 'recording': recording}]}]}


def ask(path, agent):
    if STALL and '/release/' in path and STALL.acquire(blocking=False): time.sleep(600)
    if CANNED: return 200, 'application/json', json.dumps(canned(path)).encode()
    for _ in range(60):
        with lock:  # MusicBrainz allows one question a second
            time.sleep(max(0, last[0] + 1.1 - time.time()))
            out = subprocess.run(['curl', '-s', '--max-time', '25', '-A', agent, '-w', '\n%{http_code} %{content_type}', 'https://musicbrainz.org' + path], capture_output=True).stdout
            last[0] = time.time()
        body, _, info = out.rpartition(b'\n')
        code, _, kind = info.decode().partition(' ')
        seen[code] += 1
        if code not in ('503', '429', '000'): return int(code), kind or 'application/json', body
    return 503, 'text/plain', b'still busy'


class Handler(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'

    def do_GET(self):
        if self.path == '/seen': code, kind, body = 200, 'text/plain', ', '.join(f'{k}: {v}x' for k, v in seen.items()).encode()
        else:
            start = time.time(); code, kind, body = ask(self.path, self.headers.get('User-Agent', 'SongNamer/1.0'))
            print(f'{time.strftime("%H:%M:%S")} {code} after {time.time() - start:.0f} s {self.path[:70]}', flush=True)
        self.send_response(code); self.send_header('Content-Type', kind); self.send_header('Content-Length', str(len(body))); self.end_headers(); self.wfile.write(body)

    def log_message(self, *_): pass


http.server.ThreadingHTTPServer(('127.0.0.1', 8124), Handler).serve_forever()
