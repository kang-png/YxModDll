from pathlib import Path
import argparse
import functools
import hashlib
import http.server
import json
import subprocess
import threading
import time
from PIL import Image, ImageDraw

parser = argparse.ArgumentParser()
parser.add_argument('--work', type=Path, required=True)
parser.add_argument('--report', type=Path, required=True)
parser.add_argument('--frames', type=int, default=3600)
args = parser.parse_args()
args.report.mkdir(parents=True, exist_ok=True)
runtime = args.work / 'runtime'
media = args.work / 'media'
media.mkdir(exist_ok=True)
frames = []
for color in ['#80d8ed', '#ffd778', '#ff95b9']:
    image = Image.new('RGB', (48, 48), color)
    draw = ImageDraw.Draw(image)
    draw.ellipse((10, 10, 38, 38), fill='white')
    frames.append(image)
frames[0].save(media / 'test.png')
frames[0].save(media / 'test.gif', save_all=True, append_images=frames[1:], duration=120, loop=0)
large_frames = [Image.new('RGB', (512, 512), color) for color in ('#80d8ed', '#ffd778', '#ff95b9')]
large_frames[0].save(media / 'large.gif', save_all=True, append_images=large_frames[1:], duration=120, loop=0)
class Handler(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass
server = http.server.ThreadingHTTPServer(('127.0.0.1', 0), functools.partial(Handler, directory=str(media)))
threading.Thread(target=server.serve_forever, daemon=True).start()
startup = subprocess.STARTUPINFO()
startup.dwFlags = subprocess.STARTF_USESHOWWINDOW
startup.wShowWindow = 0
command = [str(runtime / 'Human.exe'), '-batchmode', '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
           '-logFile', str(args.report / 'engine.txt'), '-probe-output', str(args.report), '-probe-frames', str(args.frames),
           '-probe-media', 'http://127.0.0.1:' + str(server.server_port)]
start = time.monotonic()
(args.report / 'results.txt').unlink(missing_ok=True)
(args.report / 'summary.json').unlink(missing_ok=True)
process = subprocess.Popen(command, cwd=runtime, startupinfo=startup, creationflags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS)
print('START isolated Unity UI probe pid=' + str(process.pid), flush=True)
last = ''
try:
    while process.poll() is None and time.monotonic() - start < max(150, args.frames / 60 * 4 + 90):
        time.sleep(3)
        report = args.report / 'results.txt'
        lines = report.read_text(encoding='utf-8-sig', errors='replace').splitlines() if report.exists() else []
        current = lines[-1] if lines else 'starting'
        if current != last:
            print(current, flush=True)
            last = current
    if process.poll() is None:
        process.kill()
    code = process.wait()
    report = args.report / 'results.txt'
    if report.exists():
        lines = report.read_text(encoding='utf-8-sig', errors='replace').strip().splitlines()
        last = lines[-1] if lines else last
finally:
    server.shutdown()
summary = {'pid': process.pid, 'exit_code': code, 'seconds': round(time.monotonic() - start, 2),
           'product_sha256': hashlib.sha256((runtime / 'Product.dll').read_bytes()).hexdigest(),
           'last': last, 'screenshots': sorted(p.name for p in args.report.glob('*.png'))}
(args.report / 'summary.json').write_text(json.dumps(summary, indent=2), encoding='utf-8')
print(json.dumps(summary), flush=True)
raise SystemExit(0 if code == 0 and last.startswith('DONE ') else 1)
