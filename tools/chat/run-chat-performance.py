"""Sequential A/B UI benchmarks. This measures isolated UI cost, not gameplay FPS."""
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
parser.add_argument('--seconds', type=float, default=5)
parser.add_argument('--variants', default='vanilla,enhanced')
parser.add_argument('--width', type=int, default=1920)
parser.add_argument('--height', type=int, default=1080)
args = parser.parse_args()
runtime = args.work / 'runtime'
media = args.work / 'media'
media.mkdir(exist_ok=True)
frames = []
for index in range(12):
    im = Image.new('RGB', (256, 256), ('#80d8ed', '#ffd778', '#ff95b9')[index % 3])
    draw = ImageDraw.Draw(im)
    for x in range(0, 256, 8):
        draw.line((x, 0, (x + index * 9) % 256, 255), fill=(index * 19 % 255, x, 180), width=3)
    draw.ellipse((30 + index, 30, 190 + index, 220), fill='white')
    frames.append(im)
frames[0].save(media / 'test.png')
frames[0].save(media / 'test.gif', save_all=True, append_images=frames[1:], duration=80, loop=0)
class Handler(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass
server = http.server.ThreadingHTTPServer(('127.0.0.1', 0), functools.partial(Handler, directory=str(media)))
threading.Thread(target=server.serve_forever, daemon=True).start()
summaries = []
try:
    for run_index, variant in enumerate(args.variants.split(',')):
        output = args.report / f'{run_index + 1}-{variant}-{args.width}x{args.height}'
        output.mkdir(parents=True, exist_ok=True)
        command = [str(runtime / 'Human.exe'), '-screen-fullscreen', '0', '-screen-width', str(args.width), '-screen-height', str(args.height),
                   '-logFile', str(output / 'engine.txt'), '-probe-output', str(output), '-probe-performance', variant,
                   '-probe-width', str(args.width), '-probe-height', str(args.height), '-perf-seconds', str(args.seconds),
                   '-probe-media', 'http://127.0.0.1:' + str(server.server_port)]
        startup = subprocess.STARTUPINFO()
        startup.dwFlags = subprocess.STARTF_USESHOWWINDOW
        startup.wShowWindow = 0
        started = time.monotonic()
        process = subprocess.Popen(command, cwd=runtime, startupinfo=startup, creationflags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS)
        print('START', variant, 'pid=' + str(process.pid), flush=True)
        last = ''
        while process.poll() is None and time.monotonic() - started < 300:
            time.sleep(3)
            report = output / 'results.txt'
            text = report.read_text(encoding='utf-8-sig', errors='replace') if report.exists() else ''
            current = text.strip().splitlines()[-1] if text.strip() else 'starting'
            if current != last:
                print(variant, current, flush=True)
                last = current
        if process.poll() is None:
            process.kill()
        code = process.wait()
        report = output / 'results.txt'
        if report.exists():
            lines = report.read_text(encoding='utf-8-sig', errors='replace').strip().splitlines()
            last = lines[-1] if lines else last
        passed = code == 0 and last.startswith('DONE ') and 'errors=0' in last
        summary = dict(variant=variant, passed=passed, pid=process.pid, exit_code=code, seconds=round(time.monotonic() - started, 2),
                       product_sha256=hashlib.sha256((runtime / 'Product.dll').read_bytes()).hexdigest(), output=str(output), last=last)
        summaries.append(summary)
        (args.report / 'runs.json').write_text(json.dumps(summaries, indent=2), encoding='utf-8')
        print(json.dumps(summary), flush=True)
        if not passed:
            raise SystemExit(1)
finally:
    server.shutdown()
