import http.server, json
T = {'ghostsone01': 'Nine Inch Nails - 1 Ghosts I (Official Audio)', 'ghoststwo02': 'some random upload title [HD]', 'vibeace0001': 'Kevin MacLeod - Vibe Ace (Official Video) ft. Nobody', 'sheeran0001': 'Ed Sheeran – Shape of You (Official Music Video)', 'tonetone001': 'Somebody - Unknown: "Tone"? (Lyrics)'}
B = 'http://127.0.0.1:8123/'; D = r'C:\pt\srv' + '\\'
class H(http.server.BaseHTTPRequestHandler):
    def log_message(s, *a): pass
    def do_HEAD(s): s.do_GET()
    def do_GET(s):
        n = s.path[1:].split('?')[0]; i = n[:11]
        if n.endswith('.html') and i in T:
            d = ('<html><head><meta charset=utf-8><title>x</title><script type="application/ld+json">' + json.dumps({"@context": "https://schema.org", "@type": "VideoObject", "name": T[i], "contentUrl": B + i + '.m4a', "thumbnailUrl": B + 't.jpg'}) + '</script></head></html>').encode(); c = 'text/html'
        elif n.endswith('.m4a') and i in T: d = open(D + n, 'rb').read(); c = 'audio/mp4'
        elif n == 't.jpg': d = open(D + n, 'rb').read(); c = 'image/jpeg'
        else: s.send_error(404); return
        s.send_response(200); s.send_header('Content-Type', c); s.send_header('Content-Length', str(len(d))); s.end_headers()
        if s.command != 'HEAD': s.wfile.write(d)
http.server.ThreadingHTTPServer(('127.0.0.1', 8123), H).serve_forever()
