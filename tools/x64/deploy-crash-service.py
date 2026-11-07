"""Deploy the crash service to the existing Aliyun host, without client cloud keys."""
from pathlib import Path
import json
import secrets
import shlex
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'tools/crash-service'
SSH = ['ssh', '-F', 'E:/Server/.private-connections/ssh_config', 'aliyun-server']
ADMIN_FILE = Path('E:/Server/.private-connections/yxmod-crash-admin.txt')


def cloud(command, data=None):
    result = subprocess.run(SSH + [command], input=data, capture_output=True)
    if result.returncode:
        raise RuntimeError(result.stderr.decode(errors='replace')[-1800:] or 'Remote command failed')
    return result.stdout.decode().strip()


def put(source, destination):
    cloud('cat > ' + shlex.quote(destination), source.read_bytes())


def configure_admin():
    exists = cloud('test -s /etc/yxmod-crash/htpasswd && printf yes || printf no') == 'yes'
    if exists:
        return
    if ADMIN_FILE.exists():
        raise RuntimeError('Local admin information already exists; verify it before creating a new login')
    password = secrets.token_urlsafe(24)
    # Keep the plaintext login only in the user's existing private connection folder.
    ADMIN_FILE.write_text('YxMod 崩溃后台\n地址：https://download.mc1.top/crashes/\n用户名：yxmod\n密码：' + password + '\n', encoding='utf-8')
    code = """import grp,json,os,pathlib,subprocess,sys
value=json.load(sys.stdin)
digest=subprocess.run(['openssl','passwd','-6','-stdin'],input=value['password'].encode(),capture_output=True,check=True).stdout.decode().strip()
path=pathlib.Path('/etc/yxmod-crash/htpasswd')
path.write_text(value['username']+':'+digest+'\\n')
os.chown(path,0,grp.getgrnam('www-data').gr_gid)
os.chmod(path,0o640)
"""
    cloud('python3 -c ' + shlex.quote(code), json.dumps({'username': 'yxmod', 'password': password}).encode())


def main():
    cloud('id -u yxmod-crash >/dev/null 2>&1 || useradd --system --no-create-home --shell /usr/sbin/nologin yxmod-crash')
    cloud('install -d -m 755 /usr/local/lib/yxmod-crash /usr/local/lib/yxmod-crash/web; install -d -m 750 -o root -g www-data /etc/yxmod-crash; install -d -m 750 -o yxmod-crash -g yxmod-crash /var/lib/yxmod-crash')
    for name in ('server.py', 'requirements.txt'):
        put(SOURCE / name, '/usr/local/lib/yxmod-crash/' + name)
    for name in ('index.html', 'app.js', 'style.css'):
        put(SOURCE / 'web' / name, '/usr/local/lib/yxmod-crash/web/' + name)
    for name in ('yxmod-crash.service', 'yxmod-crash-cleanup.service', 'yxmod-crash-cleanup.timer'):
        put(SOURCE / name, '/etc/systemd/system/' + name)
    configure_admin()
    cloud('python3 -m py_compile /usr/local/lib/yxmod-crash/server.py')
    ready = cloud('/usr/local/lib/yxmod-crash/venv/bin/python -m pip --version >/dev/null 2>&1 && printf yes || printf no')
    if ready != 'yes':
        cloud('DEBIAN_FRONTEND=noninteractive apt-get install -y python3-venv')
        cloud('python3 -m venv /usr/local/lib/yxmod-crash/venv')
    cloud('/usr/local/lib/yxmod-crash/venv/bin/python -m pip install --disable-pip-version-check --index-url https://pypi.org/simple -r /usr/local/lib/yxmod-crash/requirements.txt')
    put(SOURCE / 'nginx-limits.conf', '/etc/nginx/conf.d/yxmod-crash-limits.conf')
    put(SOURCE / 'nginx.conf', '/etc/nginx/snippets/yxmod-crash.conf')
    site = '/etc/nginx/sites-available/yxmod-download'
    original = cloud('cat ' + site) + '\n'
    line = '    include /etc/nginx/snippets/yxmod-crash.conf;\n'
    if line not in original:
        marker = original.index('listen 443 ssl;')
        position = original.index('\n', original.index('server_name download.mc1.top;', marker)) + 1
        cloud('test -e ' + site + '.pre-crash || cp -p ' + site + ' ' + site + '.pre-crash')
        cloud('cat > ' + site, (original[:position] + line + original[position:]).encode())
    try:
        cloud('nginx -t')
        cloud('systemctl daemon-reload && systemctl enable yxmod-crash.service yxmod-crash-cleanup.timer && systemctl restart yxmod-crash.service && systemctl start yxmod-crash-cleanup.timer')
        cloud('systemctl is-active --quiet yxmod-crash && systemctl is-active --quiet yxmod-crash-cleanup.timer')
        cloud('systemctl reload nginx')
        cloud('systemctl start yxmod-crash-cleanup.service')
    except Exception:
        cloud('cat > ' + site, original.encode())
        cloud('nginx -t && systemctl reload nginx')
        raise
    print(json.dumps({'deployed': True, 'url': 'https://download.mc1.top/crashes/',
                      'admin_file': str(ADMIN_FILE), 'retention_days': 30}, ensure_ascii=False))


if __name__ == '__main__':
    main()
