"""Deploy the upload endpoint to the existing download host; never print secrets."""
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SSH = ['ssh', '-F', 'E:/Server/.private-connections/ssh_config', 'aliyun-server']


def cloud(command, data=None):
    result = subprocess.run(SSH + [command], input=data, capture_output=True, check=True)
    return result.stdout.decode().strip()


def main():
    print(cloud('id -u yxmod-emoji >/dev/null 2>&1 || useradd --system --no-create-home --shell /usr/sbin/nologin yxmod-emoji; install -d -m 755 /usr/local/lib/yxmod-emoji; install -d -m 750 -o yxmod-emoji -g yxmod-emoji /etc/yxmod-emoji'))
    cloud('test -s /etc/yxmod-emoji/config.json')
    for source, destination in [('server.py', '/usr/local/lib/yxmod-emoji/server.py'),
                                ('yxmod-emoji.service', '/etc/systemd/system/yxmod-emoji.service'),
                                ('nginx.conf', '/etc/nginx/snippets/yxmod-emoji.conf')]:
        cloud('cat > ' + destination, (ROOT / 'tools/emoji-service' / source).read_bytes())
    print(cloud('DEBIAN_FRONTEND=noninteractive apt-get install -y python3-pil >/dev/null && python3 -m py_compile /usr/local/lib/yxmod-emoji/server.py && systemctl daemon-reload && systemctl enable --now yxmod-emoji && systemctl is-active yxmod-emoji'))
    path = '/etc/nginx/sites-available/yxmod-download'
    original = cloud('cat ' + path) + '\n'
    line = '    include /etc/nginx/snippets/yxmod-emoji.conf;\n'
    if line not in original:
        marker = original.index('listen 443 ssl;')
        position = original.index('\n', original.index('server_name download.mc1.top;', marker)) + 1
        updated = original[:position] + line + original[position:]
        cloud('test -e ' + path + '.pre-emoji || cp -p ' + path + ' ' + path + '.pre-emoji')
        cloud('cat > ' + path, updated.encode())
        try:
            print(cloud('nginx -t && systemctl reload nginx'))
        except Exception:
            cloud('cat > ' + path, original.encode())
            cloud('nginx -t && systemctl reload nginx')
            raise
    print(cloud('nginx -t && systemctl reload nginx && systemctl restart yxmod-emoji && systemctl is-active yxmod-emoji'))
    print('Deployed emoji and panorama uploads')


if __name__ == '__main__':
    main()
