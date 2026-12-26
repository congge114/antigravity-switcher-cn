"""Opt-in setup for AGY Switch on macOS. No credentials are read or exported."""
import argparse
import json
import os
import shlex
import sys
import tempfile
from pathlib import Path

import task_resume

GROUP = 'agy-switch-task-resume'


def load_object(path):
    if not path.exists():
        return {}
    value = json.loads(path.read_text(encoding='utf-8'))
    if not isinstance(value, dict):
        raise ValueError(f'Expected an object in {path}')
    return value


def write_object(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile('w', encoding='utf-8', dir=path.parent, delete=False) as f:
        json.dump(value, f, ensure_ascii=False, indent=2)
    os.replace(f.name, path)


def main():
    parser = argparse.ArgumentParser(description='设置 macOS 自动切号与任务续跑')
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument('--enable-for-saved-accounts', action='store_true',
                      help='允许当前已保存账号共享续跑上下文，开启自动刷新、自动切号和续跑')
    mode.add_argument('--disable', action='store_true', help='关闭自动续跑和自动切号，移除本工具的 Hooks')
    args = parser.parse_args()
    if sys.platform != 'darwin':
        parser.error('此功能仅支持 macOS')
    hook_path = task_resume.BASE / 'config' / 'hooks.json'
    settings_path = task_resume.ACCOUNTS / 'settings.json'
    hooks = load_object(hook_path)
    settings = load_object(settings_path)
    if args.disable:
        settings.update(auto_resume=False, auto_switch=False)
        settings.pop('resume_accounts', None)
        hooks.pop(GROUP, None)
        write_object(settings_path, settings)
        write_object(hook_path, hooks)
        print('已关闭自动切号和续跑。已提交的任务不受影响。')
        return

    keys = load_object(task_resume.ACCOUNTS / 'manifest.json')
    scope = sorted({task_resume.fingerprint(key) for key in keys})
    if len(scope) < 2 or len(scope) != len(keys) or not all(scope):
        parser.error('请先保存至少两个可区分的账号，并检查是否有重复项。')
    script = Path(task_resume.__file__).resolve()
    handler = dict(type='command', command='/usr/bin/python3 -I ' + shlex.quote(str(script)), timeout=5)
    hooks[GROUP] = {
        'enabled': True,
        'PreInvocation': [handler],
        'PreToolUse': [dict(matcher='^ask_question$', hooks=[handler])],
        'Stop': [handler],
    }
    settings.update(auto_resume=True, auto_refresh=True, auto_switch=True, resume_accounts=scope)
    settings.setdefault('auto_threshold', 5)
    settings.setdefault('auto_family', 'gemini')
    write_object(hook_path, hooks)
    write_object(settings_path, settings)
    print(f'已为 {len(scope)} 个已保存账号启用自动切号与任务续跑。')


if __name__ == '__main__':
    main()
