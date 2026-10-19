"""Send plain-text commit/release notices through the existing OneBot service."""
import argparse
import json
import os
from pathlib import Path
import urllib.request


def commit_message(event, repository, branch, sha):
    channel = 'x64 / 64位' if branch == 'x64' else 'x32 / 32位' if branch == 'master' else branch
    commits = event.get('commits') or [event.get('head_commit') or {}]
    lines = [f'[GitHub · {channel}] {repository} 有新的提交。']
    for commit in commits[-5:]:
        author = (commit.get('author') or {}).get('name', 'GitHub')
        title = (commit.get('message') or '手动提交提醒').splitlines()[0][:500]
        short = (commit.get('id') or sha)[:7]
        lines.append(f'- {short} {author}：{title}')
    if len(commits) > 5:
        lines.append(f'共 {len(commits)} 个提交，仅显示最后 5 个。')
    lines.append(f'https://github.com/{repository}/commit/{sha}')
    lines.append('提交提醒；实际发布结果另行通知。')
    return '\n'.join(lines)


def release_message(repository, sha, failed=False):
    if failed:
        return (f'[YxMod x64] QQ 群文件同步失败（{sha[:7]}）。\n'
                '已发布的 OSS / Static / GitHub 文件可正常下载：\nhttps://yxmod.cc/#downloads\n'
                f'https://github.com/{repository}/actions/runs/{os.environ.get("GITHUB_RUN_ID", "")}')
    return (f'[YxMod x64] 新版本已发布：{sha[:7]}\n'
            'QQ 群文件已更新，EXE / ZIP 任选一种：\n'
            'YxMod-x64-Setup.exe（安装器）\nYxModRelease-x64.zip（完整解压包）\n'
            '32位版保持独立。下载与图文安装教程：\nhttps://yxmod.cc/#downloads')


def send(message, base_url, token, group_id):
    if not token or not group_id:
        raise ValueError('Missing ONEBOT_TOKEN or ONEBOT_GROUP_ID.')
    # A text segment keeps commit messages containing CQ codes literal.
    payload = {'group_id': int(group_id), 'message': [{'type': 'text', 'data': {'text': message}}]}
    request = urllib.request.Request(
        base_url.rstrip('/') + '/send_group_msg',
        data=json.dumps(payload, ensure_ascii=False).encode('utf-8'),
        headers={'Authorization': 'Bearer ' + token, 'Content-Type': 'application/json; charset=utf-8'})
    with urllib.request.urlopen(request, timeout=30) as response:
        result = json.load(response)
    if result.get('status') != 'ok' or result.get('retcode') != 0:
        raise RuntimeError('OneBot rejected the QQ notice: retcode=' + str(result.get('retcode')))
    print('QQ notice delivered.')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--kind', choices=['commit', 'release', 'release-failed'], default='commit')
    args = parser.parse_args()
    repository, sha = os.environ['GITHUB_REPOSITORY'], os.environ['GITHUB_SHA']
    if args.kind == 'commit':
        event = json.loads(Path(os.environ['GITHUB_EVENT_PATH']).read_text(encoding='utf-8'))
        if event.get('deleted'):
            return
        message = commit_message(event, repository, os.environ['GITHUB_REF_NAME'], sha)
        group_id = os.environ.get('ONEBOT_GROUP_ID', '')
    else:
        message = release_message(repository, sha, args.kind == 'release-failed')
        group_id = '385272989'  # The existing YxMod release group.
    send(message, os.environ.get('NAPCAT_BASE_URL') or 'http://a.mc1.top:8083',
         os.environ.get('ONEBOT_TOKEN', ''), group_id)


if __name__ == '__main__':
    main()
