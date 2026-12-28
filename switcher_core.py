#!/usr/bin/env python3
"""
Antigravity Account Switcher
Created by Rick Sanchez (https://github.com/m4tinbeigi-official)
Universal (Apple Silicon & Intel) 1-click Google account switcher for Google Antigravity on macOS.
Interacts directly with macOS Keychain (service: 'gemini', account: 'antigravity').
"""

import os
import sys
import json
import base64
import subprocess
import urllib.request
import urllib.parse
import ssl
import time
import argparse
import platform
import shutil
import hashlib
import math
import tempfile
from concurrent.futures import ThreadPoolExecutor
from contextlib import redirect_stdout

_SSL_CTX = ssl.create_default_context(cafile='/etc/ssl/cert.pem') if os.path.exists('/etc/ssl/cert.pem') else ssl.create_default_context()

ACCOUNTS_DIR = os.path.expanduser('~/.gemini/accounts')
MANIFEST_PATH = os.path.join(ACCOUNTS_DIR, 'manifest.json')
GITHUB_REPO_URL = "https://github.com/m4tinbeigi-official/antigravity-account-switcher"
AUTHOR_NAME = "Rick Sanchez (@m4tinbeigi-official)"

IS_MACOS = platform.system() == 'Darwin'
IS_LINUX = platform.system() == 'Linux'
IS_WINDOWS = platform.system() == 'Windows'

_CID_CODES = [49, 48, 55, 49, 48, 48, 54, 48, 54, 48, 53, 57, 49, 45, 116, 109, 104, 115, 115, 105, 110, 50, 104, 50, 49, 108, 99, 114, 101, 50, 51, 53, 118, 116, 111, 108, 111, 106, 104, 52, 103, 52, 48, 51, 101, 112, 46, 97, 112, 112, 115, 46, 103, 111, 111, 103, 108, 101, 117, 115, 101, 114, 99, 111, 110, 116, 101, 110, 116, 46, 99, 111, 109]
_SEC_CODES = [71, 79, 67, 83, 80, 88, 45, 75, 53, 56, 70, 87, 82, 52, 56, 54, 76, 100, 76, 74, 49, 109, 76, 66, 56, 115, 88, 67, 52, 122, 54, 113, 68, 65, 102]
OAUTH_CLIENT_ID = "".join(chr(x) for x in _CID_CODES)
OAUTH_CLIENT_SECRET = "".join(chr(x) for x in _SEC_CODES)
USAGE_DASHBOARD_PATH = os.path.join(ACCOUNTS_DIR, "usage_dashboard.html")

def get_arch_label():
    m = platform.machine()
    sys_name = platform.system()
    if IS_MACOS:
        if m == 'arm64':
            return "🍏 Apple Silicon (M1/M2/M3/M4)"
        elif m in ('x86_64', 'i386'):
            return "⚡️ Intel (x86_64)"
        return f"🍏 macOS ({m})"
    elif IS_LINUX:
        return f"🐧 Linux ({m})"
    elif IS_WINDOWS:
        return f"🪟 Windows ({m})"
    return f"💻 {sys_name} ({m})"

def run_cmd(cmd, input_text=None):
    """Run a shell command safely."""
    kwargs = {}
    if IS_WINDOWS:
        kwargs['creationflags'] = getattr(subprocess, 'CREATE_NO_WINDOW', 0x08000000)
    res = subprocess.run(cmd, input=input_text, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, **kwargs)
    return res.returncode, res.stdout.strip(), res.stderr.strip()

def play_sound(sound_name="Hero"):
    """Play a native system sound non-blocking."""
    if IS_MACOS:
        sound_path = f"/System/Library/Sounds/{sound_name}.aiff"
        if os.path.exists(sound_path):
            subprocess.Popen(['afplay', sound_path], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    elif IS_LINUX:
        if shutil.which('canberra-gtk-play'):
            subprocess.Popen(['canberra-gtk-play', '-i', 'complete'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        elif shutil.which('paplay'):
            for sp in ['/usr/share/sounds/freedesktop/stereo/complete.oga', '/usr/share/sounds/gnome/default/alerts/glass.ogg']:
                if os.path.exists(sp):
                    subprocess.Popen(['paplay', sp], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
                    break

def osascript(script):
    """Execute an AppleScript snippet and return stdout (macOS only)."""
    if not IS_MACOS:
        return ""
    code, out, err = run_cmd(['osascript', '-e', script])
    return out

def notify(msg, title="Antigravity 账号切换器", sound=True):
    """Display a native desktop banner notification (non-blocking)."""
    if sound:
        play_sound("Hero")
    if IS_MACOS:
        safe_msg = str(msg).replace('\\', '\\\\').replace('"', '\\"')
        safe_title = str(title).replace('\\', '\\\\').replace('"', '\\"')
        try:
            subprocess.Popen(
                ['osascript', '-e', f'display notification "{safe_msg}" with title "{safe_title}"'],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
        except OSError:
            pass
    elif IS_LINUX:
        if shutil.which('notify-send'):
            subprocess.Popen(['notify-send', title, msg], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

def open_url(url_or_path):
    """Open URL or file in system default browser / handler."""
    if IS_MACOS:
        run_cmd(['open', url_or_path])
    elif IS_LINUX:
        run_cmd(['xdg-open', url_or_path])
    elif IS_WINDOWS:
        start_fn = getattr(os, 'startfile', None)
        if start_fn:
            start_fn(url_or_path)
        else:
            run_cmd(['cmd', '/c', 'start', '', url_or_path])

def open_github():
    """Open GitHub repository in default browser."""
    open_url(GITHUB_REPO_URL)

def is_gui_available():
    """Check if desktop graphical environment and dialog tool are available."""
    if IS_MACOS:
        return True
    if IS_LINUX:
        has_display = bool(os.environ.get('DISPLAY') or os.environ.get('WAYLAND_DISPLAY'))
        has_tool = bool(shutil.which('zenity') or shutil.which('kdialog'))
        return has_display and has_tool
    return False

def ui_alert(title, message, is_critical=False):
    """Display a message alert dialog or terminal message."""
    if IS_MACOS:
        icon_type = "as critical" if is_critical else "as informational"
        osascript(f'tell application "System Events" to display alert "{title}" message "{message}" {icon_type}')
    elif IS_LINUX and is_gui_available():
        if shutil.which('zenity'):
            mode = '--error' if is_critical else '--info'
            run_cmd(['zenity', mode, f'--title={title}', f'--text={message}'])
        elif shutil.which('kdialog'):
            mode = '--error' if is_critical else '--msgbox'
            run_cmd(['kdialog', mode, message, f'--title={title}'])
    else:
        prefix = "❌" if is_critical else "ℹ️"
        print(f"\n{prefix} [{title}] {message}\n")

def ui_input(title, prompt, default_val=""):
    """Prompt user for single-line text input."""
    if IS_MACOS:
        return osascript(f'tell application "System Events" to text returned of (display dialog "{prompt}" default answer "{default_val}" with title "{title}")')
    elif IS_LINUX and is_gui_available():
        if shutil.which('zenity'):
            _, out, _ = run_cmd(['zenity', '--entry', f'--title={title}', f'--text={prompt}', f'--entry-text={default_val}'])
            return out
        elif shutil.which('kdialog'):
            _, out, _ = run_cmd(['kdialog', '--inputbox', prompt, default_val, f'--title={title}'])
            return out
    else:
        try:
            val = input(f"{prompt} [{default_val}]: ").strip()
            return val if val else default_val
        except (EOFError, KeyboardInterrupt):
            return ""

def ui_confirm(title, prompt, buttons, default_idx=1, icon="note"):
    """Prompt user with multiple choice buttons."""
    if IS_MACOS:
        btn_str = '{' + ', '.join([f'"{b}"' for b in buttons]) + '}'
        return osascript(f'tell application "System Events" to button returned of (display dialog "{prompt}" buttons {btn_str} default button {default_idx} with icon {icon})')
    elif IS_LINUX and is_gui_available():
        if shutil.which('zenity'):
            if len(buttons) == 2:
                code, _, _ = run_cmd(['zenity', '--question', f'--title={title}', f'--text={prompt}', f'--cancel-label={buttons[0]}', f'--ok-label={buttons[1]}'])
                return buttons[1] if code == 0 else buttons[0]
            elif len(buttons) >= 3:
                cmd = ['zenity', '--list', f'--title={title}', f'--text={prompt}', '--column=Action'] + buttons
                _, out, _ = run_cmd(cmd)
                return out or buttons[0]
        elif shutil.which('kdialog'):
            code, _, _ = run_cmd(['kdialog', '--yesno', prompt, f'--title={title}'])
            return buttons[-1] if code == 0 else buttons[0]
    # Terminal fallback
    print(f"\n{title}\n{'-' * len(title)}\n{prompt}\n")
    for idx, b in enumerate(buttons, 1):
        print(f"  {idx}) {b}")
    try:
        ans = input(f"\nChoose (default: {default_idx}): ").strip()
        if not ans:
            return buttons[default_idx - 1]
        if ans.isdigit() and 1 <= int(ans) <= len(buttons):
            return buttons[int(ans) - 1]
        for b in buttons:
            if ans.lower() == b.lower():
                return b
    except (EOFError, KeyboardInterrupt):
        return ""
    return buttons[default_idx - 1]

def ui_choose_from_list(prompt, items, title="Antigravity 账号切换器"):
    """Display interactive picker list (GUI or terminal)."""
    if IS_MACOS:
        items_applescript = '{' + ', '.join([f'"{it}"' for it in items]) + '}'
        as_script = f'''
        tell application "System Events"
            activate
            set chosen to choose from list {items_applescript} with prompt "{prompt}" default items {{"{items[0]}"}} OK button name "选择" cancel button name "取消"
        end tell
        if chosen is false then
            return ""
        else
            return item 1 of chosen
        end if
        '''
        return osascript(as_script)
    elif IS_LINUX and is_gui_available():
        if shutil.which('zenity'):
            clean_items = [it for it in items if not it.startswith('───')]
            cmd = ['zenity', '--list', f'--title={title}', f'--text={prompt}', '--column=Actions', '--height=480', '--width=440'] + clean_items
            code, out, _ = run_cmd(cmd)
            return out if code == 0 else ""
        elif shutil.which('kdialog'):
            cmd = ['kdialog', '--menu', prompt, f'--title={title}']
            for idx, it in enumerate(items, 1):
                if not it.startswith('───'):
                    cmd.extend([str(idx), it])
            code, out, _ = run_cmd(cmd)
            if code == 0 and out.isdigit():
                clean = [it for it in items if not it.startswith('───')]
                c_idx = int(out) - 1
                if 0 <= c_idx < len(clean):
                    return clean[c_idx]
            return ""
    # Terminal interactive menu
    print(f"\n=======================================================")
    print(prompt)
    print("=======================================================")
    valid_map = {}
    counter = 1
    for it in items:
        if it.startswith('───'):
            print(f"  {it}")
        else:
            print(f"  [{counter}] {it}")
            valid_map[counter] = it
            counter += 1
    print("  [0] Cancel / Exit")
    print("=======================================================")
    try:
        choice = input("Enter choice [1]: ").strip()
        if not choice:
            choice = "1"
        if choice == "0":
            return ""
        if choice.isdigit() and int(choice) in valid_map:
            return valid_map[int(choice)]
    except (EOFError, KeyboardInterrupt):
        return ""
    return ""

def show_about():
    """Display Creator and GitHub info dialog."""
    play_sound("Glass")
    msg = f"🚀 Antigravity 账号切换器\n\n👨‍💻 作者：{AUTHOR_NAME}\n🌐 GitHub：{GITHUB_REPO_URL}\n\n如果觉得好用，欢迎去 GitHub 点个 ⭐ Star！"
    res = ui_confirm("关于 Antigravity 账号切换器", msg, buttons=["关闭", "⭐ 打开 GitHub"], default_idx=2)
    if "GitHub" in res:
        open_github()

def format_countdown(iso_str):
    """Calculate remaining time string and local time from ISO timestamp."""
    if not iso_str:
        return "N/A", "N/A", 0, ""
    try:
        import datetime
        dt = datetime.datetime.fromisoformat(iso_str.replace('Z', '+00:00'))
        if dt.year <= 1971:
            return "N/A", "N/A", 0, ""
        now = datetime.datetime.now(datetime.timezone.utc)
        diff = dt - now
        secs = math.ceil(diff.total_seconds())
        local_time_str = dt.astimezone().strftime('%m-%d %H:%M')
        if secs <= 0:
            return "即将重置", local_time_str, 0, iso_str
        d = secs // 86400
        h = (secs % 86400) // 3600
        m = (secs % 3600) // 60
        parts = []
        if d > 0:
            parts.append(f"{d}天")
        if h > 0:
            parts.append(f"{h}小时")
        if m > 0 and d == 0:
            parts.append(f"{m}分")
        if not parts:
            parts.append("1分")
        return "".join(parts), local_time_str, secs, iso_str
    except Exception:
        return "N/A", "N/A", 0, ""

QUOTA_WINDOWS = {
    'gemini_5h': 'Gemini 5h',
    'gemini_weekly': 'Gemini Weekly',
    'claude_5h': 'Claude & GPT 5h',
    'claude_weekly': 'Claude & GPT Weekly',
}

# A genuine 5-hour quota window never resets more than 5h (+30m clock skew) ahead.
FIVE_HOUR_WINDOW_MAX_SECS = 19800

def _parse_iso_timestamp(iso_str):
    if not iso_str or not isinstance(iso_str, str):
        return None
    try:
        import datetime
        dt = datetime.datetime.fromisoformat(iso_str.replace('Z', '+00:00'))
        if dt.year <= 1971:
            return None
        return dt.timestamp()
    except Exception:
        return None

def _is_weekly_reset_horizon(reset_time):
    if not reset_time:
        return False
    _, _, secs, valid_iso = format_countdown(reset_time)
    return bool(valid_iso) and secs > FIVE_HOUR_WINDOW_MAX_SECS

def _same_reset_time(iso_a, iso_b, tolerance=120):
    ta = _parse_iso_timestamp(iso_a)
    tb = _parse_iso_timestamp(iso_b)
    return ta is not None and tb is not None and abs(ta - tb) <= tolerance

def sanitize_quota_windows(usage):
    """Prevent multi-day weekly resets from polluting 5h slots (and auto-heal cached data)."""
    if not isinstance(usage, dict):
        return {}
    cleaned = dict(usage)
    cleaned.pop('_inferred_5h', None)
    for family in ('gemini', 'claude'):
        k5 = f'{family}_5h'
        kw = f'{family}_weekly'
        q5 = cleaned.get(k5)
        if isinstance(q5, dict) and _is_weekly_reset_horizon(q5.get('reset_iso')):
            if not cleaned.get(kw):
                promoted = dict(q5, name=QUOTA_WINDOWS[kw])
                cleaned[kw] = promoted
            cleaned.pop(k5, None)
    return cleaned

def merge_usage_windows(primary, fallback):
    """Fill only missing 4-bucket windows from fallback without overwriting primary."""
    if not primary:
        return fallback
    if not fallback:
        return primary
    merged = dict(primary)
    inferred = set(primary.get('_inferred_5h') or ())
    fb_inferred = set(fallback.get('_inferred_5h') or ())
    for key in QUOTA_WINDOWS:
        if key not in merged and key in fallback:
            merged[key] = fallback[key]
            family = key.split('_', 1)[0]
            if key.endswith('_5h') and family in fb_inferred:
                inferred.add(family)
    if inferred:
        merged['_inferred_5h'] = sorted(inferred)
    if not merged.get('email') or merged.get('email') == 'Unknown':
        merged['email'] = fallback.get('email') or merged.get('email') or 'Unknown'
    merged['pools'] = [merged[k] for k in QUOTA_WINDOWS if k in merged]
    set_compatibility_quotas(merged)
    return merged

def quota_data(name, fraction, reset_time):
    countdown, local_reset, secs, iso_dt = format_countdown(reset_time)
    remaining = round(fraction * 100)
    return {
        'name': name,
        'used_pct': 100 - remaining,
        'remaining_pct': remaining,
        'resets_in': countdown,
        'reset_time': local_reset,
        'reset_secs': secs,
        'reset_iso': iso_dt,
    }

def grouped_quota_candidates(groups, *, id_key, fraction_key, reset_key):
    candidates = {}
    for group in groups:
        name = (group.get('name') or group.get('displayName') or '').lower()
        for bucket in group.get('buckets', []):
            bucket_id = (bucket.get(id_key) or bucket.get('bucketId') or bucket.get('id') or '').lower()
            bucket_name = (bucket.get('name') or bucket.get('displayName') or '').lower()
            if 'gemini' in bucket_id:
                family = 'gemini'
            elif '3p' in bucket_id or 'claude' in bucket_id or 'gpt' in bucket_id:
                family = 'claude'
            elif 'gemini' in name:
                family = 'gemini'
            elif 'claude' in name or 'gpt' in name:
                family = 'claude'
            else:
                continue
            raw_window = (bucket.get('window') or '').lower()
            if 'weekly' in bucket_id or 'week' in raw_window or 'week' in bucket_name:
                window = 'weekly'
            elif '5h' in bucket_id or raw_window == '5h' or 'five hour' in bucket_name or '5 hour' in bucket_name:
                window = '5h'
            else:
                window = raw_window
            period = f'{family}_{window}'
            fraction = bucket.get(fraction_key)
            if period in QUOTA_WINDOWS and type(fraction) in (int, float) and 0 <= fraction <= 1:
                candidates.setdefault(period, []).append((fraction, bucket.get(reset_key)))
    return candidates

def tightest_quota(candidates, name):
    fraction, reset_time = min(candidates, key=lambda quota: (quota[0], not quota[1]))
    return quota_data(name, fraction, reset_time)

def set_compatibility_quotas(usage):
    if 'gemini_5h' in usage:
        usage['daily'] = usage['session'] = usage['gemini_5h']
    elif isinstance(usage.get('daily'), dict) and _is_weekly_reset_horizon(usage['daily'].get('reset_iso')):
        usage.pop('daily', None)
        usage.pop('session', None)
    weekly = [usage[key] for key in ('gemini_weekly', 'claude_weekly') if usage.get(key)]
    if weekly:
        usage['weekly'] = min(weekly, key=lambda quota: (quota['remaining_pct'], not quota.get('reset_iso')))

def find_agy_bin():
    for name in (('agy.exe', 'agy.cmd', 'agy') if IS_WINDOWS else ('agy',)):
        found = shutil.which(name)
        if found:
            return found
    if IS_WINDOWS:
        local_app = os.environ.get('LOCALAPPDATA') or os.path.expanduser('~\\AppData\\Local')
        roam_app = os.environ.get('APPDATA') or os.path.expanduser('~\\AppData\\Roaming')
        candidates = (
            os.path.expanduser('~\\.local\\bin\\agy.exe'),
            os.path.expanduser('~\\.local\\bin\\agy.cmd'),
            os.path.expanduser('~\\.gemini\\bin\\agy.exe'),
            os.path.expanduser('~\\.gemini\\bin\\agy.cmd'),
            os.path.join(local_app, 'Programs', 'Antigravity', 'bin', 'agy.cmd'),
            os.path.join(local_app, 'Programs', 'antigravity', 'bin', 'agy.cmd'),
            os.path.join(roam_app, 'Antigravity', 'bin', 'agy.cmd'),
            os.path.join(roam_app, 'Antigravity', 'bin', 'agy.exe'),
        )
        for path in candidates:
            if os.path.isfile(path):
                return path
        return None
    for location in ('~/.local/bin/agy', '~/.gemini/bin/agy', '/opt/homebrew/bin/agy', '/usr/local/bin/agy'):
        path = os.path.expanduser(location)
        if os.path.isfile(path) and os.access(path, os.X_OK):
            return path
    return None

def fetch_active_usage_via_cli(known_email=None):
    agy_bin = find_agy_bin()
    if not agy_bin:
        return None
    try:
        probe_log = os.path.join(tempfile.gettempdir(), 'agy_usage_probe.log')
        cmd = [agy_bin, '-p', '/usage', '--output-format', 'json', '--log-file', probe_log]
        kwargs = {}
        if IS_WINDOWS:
            if agy_bin.lower().endswith(('.cmd', '.bat')):
                cmd = [os.environ.get('ComSpec', 'cmd.exe'), '/d', '/c', *cmd]
            kwargs['creationflags'] = getattr(subprocess, 'CREATE_NO_WINDOW', 0x08000000)
        result = subprocess.run(
            cmd,
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=25, check=True, **kwargs
        )
        data = json.loads(result.stdout)['command']['data']
        candidates = grouped_quota_candidates(
            data['groups'], id_key='id', fraction_key='remaining_fraction', reset_key='reset_time',
        )
        if not candidates:
            return None
        usage = {key: tightest_quota(candidates[key], name) for key, name in QUOTA_WINDOWS.items() if key in candidates}
        usage.update(email=known_email or data.get('email') or 'Unknown', tier='Antigravity Free',
                     pools=[usage[k] for k in QUOTA_WINDOWS if k in usage])
        set_compatibility_quotas(usage)
        return usage
    except (OSError, subprocess.SubprocessError, ValueError, KeyError, TypeError, AttributeError):
        return None

def fetch_antigravity_usage(token_str, known_email=None, *, deadline=None):
    """Fetch live Antigravity quota and model limits for an account token."""
    if not token_str or not token_str.startswith('go-keyring-base64:'):
        return None

    def request_json(request, timeout=8.0):
        attempts = 4 if deadline is None else 1
        for attempt in range(attempts):
            if deadline is not None:
                remaining = deadline - time.monotonic()
                if remaining <= 0:
                    raise TimeoutError
                timeout = min(timeout, remaining)
            try:
                with urllib.request.urlopen(request, timeout=timeout, context=_SSL_CTX) as response:
                    return json.loads(response.read().decode('utf-8'))
            except (urllib.error.HTTPError, ssl.SSLCertVerificationError):
                raise
            except (urllib.error.URLError, OSError) as error:
                if attempt == attempts - 1 or isinstance(getattr(error, 'reason', None), ssl.SSLCertVerificationError):
                    raise
                time.sleep(0.25 * (attempt + 1))

    def fetch_quota(method):
        return request_json(urllib.request.Request(
            f'https://daily-cloudcode-pa.googleapis.com/v1internal:{method}',
            headers={
                'Authorization': f'Bearer {access_token}',
                'Content-Type': 'application/json',
                'User-Agent': 'antigravity',
            },
            data=b'{}',
        ))

    try:
        import urllib.parse
        raw_b64 = token_str.split('go-keyring-base64:', 1)[1]
        data = json.loads(base64.b64decode(raw_b64).decode('utf-8'))
        t_obj = data.get('token', {})
        access_token = t_obj.get('access_token')
        rf = t_obj.get('refresh_token')

        # Attempt query, refresh token automatically if expired
        for attempt in range(2):
            try:
                models_data = fetch_quota('fetchAvailableModels')
                break
            except urllib.error.HTTPError as error:
                if attempt != 0 or not rf or error.code not in (401, 403):
                    return None
                params = urllib.parse.urlencode({
                    'client_id': OAUTH_CLIENT_ID,
                    'client_secret': OAUTH_CLIENT_SECRET,
                    'grant_type': 'refresh_token',
                    'refresh_token': rf
                }).encode('utf-8')
                req_rf = urllib.request.Request('https://oauth2.googleapis.com/token', data=params)
                access_token = request_json(req_rf).get('access_token')
                if not access_token:
                    return None

        try:
            quota_summary = fetch_quota('retrieveUserQuotaSummary')
        except (OSError, ValueError):
            quota_summary = {}

        tier_name = "Antigravity Free"

        # Extract Email if not provided
        email = known_email
        if not email:
            try:
                req_u = urllib.request.Request(
                    'https://www.googleapis.com/oauth2/v3/userinfo',
                    headers={'Authorization': f'Bearer {access_token}'}
                )
                email = request_json(req_u, timeout=5.0).get('email')
            except Exception:
                pass

        models = models_data.get('models', {})
        pools_map = {}
        for m_id, m_info in models.items():
            if m_info.get('isInternal'):
                continue
            quota = m_info.get('quotaInfo')
            if not quota:
                continue
            rem = quota.get('remainingFraction', 1.0)
            reset_time = quota.get('resetTime')
            disp = m_info.get('displayName') or m_id

            if 'claude' in m_id.lower() or 'claude' in disp.lower():
                cat = 'Claude 4.6 (Sonnet & Opus)'
            elif 'gpt' in m_id.lower():
                cat = 'GPT-OSS 120B'
            elif 'gemini' in m_id.lower() or 'flash' in m_id.lower() or 'pro' in m_id.lower():
                # Skip unlimited preview tabs from masking true quota
                if ('preview' in m_id.lower() or 'tab_' in m_id.lower()) and rem == 1.0 and not reset_time:
                    continue
                cat = 'Gemini (Pro & Flash)'
            else:
                cat = 'Other Models'

            if cat not in pools_map:
                pools_map[cat] = {'rem': rem, 'reset_time': reset_time, 'models': []}
            elif rem < pools_map[cat]['rem'] or (
                rem == pools_map[cat]['rem'] and reset_time and not pools_map[cat]['reset_time']
            ):
                pools_map[cat].update(rem=rem, reset_time=reset_time)
            if disp not in pools_map[cat]['models']:
                pools_map[cat]['models'].append(disp)

        ordered_cats = ['Gemini (Pro & Flash)', 'Claude 4.6 (Sonnet & Opus)', 'GPT-OSS 120B']
        for k in pools_map:
            if k not in ordered_cats:
                ordered_cats.append(k)

        pools = []
        for cat in ordered_cats:
            if cat in pools_map:
                p = pools_map[cat]
                pool = quota_data(cat, p['rem'], p['reset_time'])
                pool['models'] = p['models']
                pools.append(pool)

        daily_candidates = []
        weekly_candidates = []
        groups = quota_summary.get('groups', [])
        for group in groups:
            for bucket in group.get('buckets', []):
                fraction = bucket.get('remainingFraction')
                if type(fraction) not in (int, float) or not 0 <= fraction <= 1:
                    continue
                candidate = (fraction, bucket.get('resetTime'))
                window = bucket.get('window')
                if window == 'weekly' or 'weekly' in (bucket.get('bucketId') or '').lower():
                    weekly_candidates.append(candidate)
                elif window == '5h':
                    daily_candidates.append(candidate)
        for pool in pools_map.values():
            cand = (pool['rem'], pool['reset_time'])
            if _is_weekly_reset_horizon(pool['reset_time']):
                weekly_candidates.append(cand)
            else:
                daily_candidates.append(cand)

        candidates = grouped_quota_candidates(
            groups, id_key='bucketId', fraction_key='remainingFraction', reset_key='resetTime',
        )
        inferred_5h = []
        for family, categories in (
            ('gemini', ('Gemini (Pro & Flash)',)),
            ('claude', ('Claude 4.6 (Sonnet & Opus)', 'GPT-OSS 120B')),
        ):
            model_pools = [pools_map[cat] for cat in categories if cat in pools_map]
            if not model_pools:
                continue
            weekly_pools = []
            short_pools = []
            for pool in model_pools:
                cand = (pool['rem'], pool['reset_time'])
                if _is_weekly_reset_horizon(pool['reset_time']):
                    weekly_pools.append(cand)
                else:
                    short_pools.append(cand)
            kw = f'{family}_weekly'
            k5 = f'{family}_5h'
            if weekly_pools and kw not in candidates:
                candidates[kw] = weekly_pools
            if short_pools and k5 not in candidates:
                candidates[k5] = short_pools
                inferred_5h.append(family)

        daily = (tightest_quota(daily_candidates, '5h Limit') if daily_candidates
                 else quota_data('Daily Limit (Gemini)', 1.0, None))
        weekly = (tightest_quota(weekly_candidates, 'Weekly Limit') if weekly_candidates
                  else quota_data('Weekly Limit (Claude & GPT)', 1.0, None))
        usage = {
            'email': email or 'Unknown',
            'tier': tier_name,
            'session': daily,
            'daily': daily,
            'weekly': weekly,
            'pools': pools
        }
        usage.update({key: tightest_quota(candidates[key], name)
                      for key, name in QUOTA_WINDOWS.items() if key in candidates})
        if inferred_5h:
            usage['_inferred_5h'] = inferred_5h
        set_compatibility_quotas(usage)
        return usage
    except Exception as e:
        return None

def make_ascii_bar(pct, width=20):
    """Generate ASCII progress bar like Claude Code."""
    filled = int(round((pct / 100.0) * width))
    filled = max(0, min(width, filled))
    empty = width - filled
    return "█" * filled + "░" * empty

def print_claude_cli_usage(usage):
    """Print a Claude Code style terminal card for usage with daily and weekly limits."""
    if not usage:
        print("\n❌ Could not retrieve Antigravity usage. Please ensure you are signed in.\n")
        return

    email = usage.get('email', 'Unknown')
    tier = usage.get('tier', 'Antigravity')
    daily = usage.get('daily', usage.get('session', {}))
    weekly = usage.get('weekly', {})

    d_used = daily.get('used_pct', 0.0)
    d_rem = daily.get('remaining_pct', 100.0)
    d_count = daily.get('resets_in', 'N/A')
    d_time = daily.get('reset_time', 'N/A')

    w_used = weekly.get('used_pct', 0.0)
    w_rem = weekly.get('remaining_pct', 100.0)
    w_count = weekly.get('resets_in', 'N/A')
    w_time = weekly.get('reset_time', 'N/A')
    has_weekly_quota = bool(weekly) and weekly.get('name') != 'Weekly Limit (Claude & GPT)'

    # Color codes (Antigravity Signature Cyan & Indigo)
    CYAN = "\033[38;2;56;189;248m"    # Antigravity Cyan #38BDF8
    INDIGO = "\033[38;2;129;140;248m" # Antigravity Indigo #818CF8
    BOLD = "\033[1m"
    DIM = "\033[2m"
    GREEN = "\033[32m"
    YELLOW = "\033[33m"
    RESET = "\033[0m"

    d_bar = make_ascii_bar(d_used, width=20)
    d_col = GREEN if d_used < 60 else (YELLOW if d_used < 85 else CYAN)

    w_bar = make_ascii_bar(w_used, width=20)
    w_col = GREEN if w_used < 60 else (YELLOW if w_used < 85 else CYAN)

    print(f"\n{CYAN}{BOLD}┌─────────────────────────────────────────────────────────────┐{RESET}")
    print(f"{CYAN}{BOLD}│{RESET}                       {BOLD}ANTIGRAVITY USAGE{RESET}                     {CYAN}{BOLD}│{RESET}")
    print(f"{CYAN}{BOLD}│{RESET}   {DIM}Plan:{RESET} {INDIGO}{tier}{RESET}  •  {DIM}Account:{RESET} {email:<26} {CYAN}{BOLD}│{RESET}")
    print(f"{CYAN}{BOLD}├─────────────────────────────────────────────────────────────┤{RESET}")
    print(f"{CYAN}{BOLD}│{RESET}  ⚡️ {BOLD}Daily Limit (Gemini 2.5 & 3.x){RESET}                         {CYAN}{BOLD}│{RESET}")
    print(f"{CYAN}{BOLD}│{RESET}  {d_col}{d_used}% used{RESET} {DIM}({d_rem}% remaining){RESET}                             {CYAN}{BOLD}│{RESET}")
    d_reset_str = f"Resets in {d_count} (at {d_time})" if d_count != 'N/A' else "No active limit window"
    print(f"{CYAN}{BOLD}│{RESET}  {DIM}⏱  {d_reset_str:<54}{RESET} {CYAN}{BOLD}│{RESET}")
    print(f"{CYAN}{BOLD}│{RESET}  [{d_col}{d_bar}{RESET}]  {BOLD}{d_used}%{RESET}                                {CYAN}{BOLD}│{RESET}")
    print(f"{CYAN}{BOLD}├─────────────────────────────────────────────────────────────┤{RESET}")
    print(f"{CYAN}{BOLD}│{RESET}  🔮 {BOLD}Weekly Limit{RESET}                                          {CYAN}{BOLD}│{RESET}")
    if has_weekly_quota:
        print(f"{CYAN}{BOLD}│{RESET}  {w_col}{w_used}% used{RESET} {DIM}({w_rem}% remaining){RESET}                             {CYAN}{BOLD}│{RESET}")
        w_reset_str = f"Resets in {w_count} (at {w_time})" if w_count != 'N/A' else "No active limit window"
        print(f"{CYAN}{BOLD}│{RESET}  {DIM}⏱  {w_reset_str:<54}{RESET} {CYAN}{BOLD}│{RESET}")
        print(f"{CYAN}{BOLD}│{RESET}  [{w_col}{w_bar}{RESET}]  {BOLD}{w_used}%{RESET}                                {CYAN}{BOLD}│{RESET}")
    else:
        print(f"{CYAN}{BOLD}│{RESET}  {DIM}{'Weekly quota unavailable':<59}{RESET}{CYAN}{BOLD}│{RESET}")
    print(f"{CYAN}{BOLD}├─────────────────────────────────────────────────────────────┤{RESET}")
    print(f"{CYAN}{BOLD}│{RESET}  {BOLD}Model Quotas Breakdown{RESET}                                     {CYAN}{BOLD}│{RESET}")

    for p in usage.get('pools', []):
        p_name = p.get('name')
        p_used = p.get('used_pct', 0.0)
        p_bar = make_ascii_bar(p_used, width=14)
        p_col = GREEN if p_used < 60 else (YELLOW if p_used < 85 else CYAN)
        p_count = p.get('resets_in', 'N/A')
        print(f"{CYAN}{BOLD}│{RESET}  • {BOLD}{p_name:<26}{RESET}                             {CYAN}{BOLD}│{RESET}")
        line = f"    {p_col}{p_used:>5.1f}% used{RESET} [{p_col}{p_bar}{RESET}]  {DIM}Resets: {p_count}{RESET}"
        raw_len = 4 + 11 + 2 + 14 + 10 + len(p_count)
        pad = max(0, 57 - raw_len)
        print(f"{CYAN}{BOLD}│{RESET}{line}{' ' * pad}{CYAN}{BOLD}│{RESET}")

    print(f"{CYAN}{BOLD}└─────────────────────────────────────────────────────────────┘{RESET}\n")

def generate_claude_html_dashboard(all_accounts_data, active_key):
    """Generate a pixel-perfect Antigravity styled usage dashboard."""
    os.makedirs(ACCOUNTS_DIR, exist_ok=True)
    
    # Pre-render JSON payload for client-side account switcher
    json_data = json.dumps(all_accounts_data)
    
    html_content = f"""<!DOCTYPE html>
<html lang="zh-CN">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Antigravity 额度监控</title>
  <style>
    * {{
      box-sizing: border-box;
      margin: 0;
      padding: 0;
      font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Helvetica, Arial, sans-serif;
    }}
    :root {{
      --bg: #0B0F19;
      --card-bg: #131B2E;
      --card-border: #232F4D;
      --text: #F1F5F9;
      --text-muted: #94A3B8;
      --accent: #38BDF8;
      --accent-hover: #7DD3FC;
      --accent-secondary: #818CF8;
      --bar-bg: #1E293B;
      --badge-bg: #1E293B;
      --green: #22C55E;
      --yellow: #F59E0B;
    }}
    body {{
      background: var(--bg);
      color: var(--text);
      min-height: 100vh;
      display: flex;
      flex-direction: column;
      align-items: center;
      padding: 28px 20px;
      -webkit-font-smoothing: antialiased;
      user-select: none;
    }}
    .container {{
      width: 100%;
      max-width: 440px;
      display: flex;
      flex-direction: column;
      gap: 20px;
    }}
    .header {{
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
    }}
    .header-left {{
      display: flex;
      flex-direction: column;
      gap: 4px;
    }}
    .logo-title {{
      display: flex;
      align-items: center;
      gap: 10px;
    }}
    .claude-icon {{
      width: 26px;
      height: 26px;
      color: var(--accent);
    }}
    h1 {{
      font-size: 22px;
      font-weight: 700;
      letter-spacing: -0.4px;
    }}
    .subtitle {{
      font-size: 13px;
      color: var(--text-muted);
      margin-top: 2px;
    }}
    .account-badge {{
      display: inline-flex;
      align-items: center;
      gap: 6px;
      background: var(--badge-bg);
      border: 1px solid var(--card-border);
      border-radius: 20px;
      padding: 4px 12px;
      font-size: 12px;
      color: var(--text-muted);
      margin-top: 10px;
    }}
    .dot {{
      width: 7px;
      height: 7px;
      border-radius: 50%;
      background: var(--green);
    }}
    .tier-tag {{
      background: rgba(218, 119, 86, 0.18);
      color: var(--accent);
      padding: 2px 8px;
      border-radius: 12px;
      font-weight: 600;
      font-size: 11px;
    }}
    .account-select-wrap {{
      margin-top: 4px;
    }}
    select {{
      width: 100%;
      background: var(--card-bg);
      border: 1px solid var(--card-border);
      color: var(--text);
      padding: 8px 12px;
      border-radius: 10px;
      font-size: 13px;
      outline: none;
      cursor: pointer;
    }}
    select:focus {{
      border-color: var(--accent);
    }}
    .card {{
      background: var(--card-bg);
      border: 1px solid var(--card-border);
      border-radius: 14px;
      padding: 18px 20px;
      display: flex;
      flex-direction: column;
      gap: 14px;
    }}
    .card-header {{
      display: flex;
      justify-content: space-between;
      align-items: center;
    }}
    .card-title {{
      font-size: 14px;
      font-weight: 600;
      color: var(--text);
    }}
    .stat-main {{
      display: flex;
      align-items: baseline;
      gap: 8px;
    }}
    .stat-pct {{
      font-size: 28px;
      font-weight: 800;
      letter-spacing: -0.6px;
    }}
    .stat-rem {{
      font-size: 13px;
      color: var(--text-muted);
    }}
    .stat-reset {{
      font-size: 12px;
      color: var(--text-muted);
      display: flex;
      align-items: center;
      gap: 6px;
    }}
    .progress-bar {{
      width: 100%;
      height: 9px;
      background: var(--bar-bg);
      border-radius: 10px;
      overflow: hidden;
      position: relative;
    }}
    .progress-fill {{
      height: 100%;
      background: var(--accent);
      border-radius: 10px;
      transition: width 0.6s cubic-bezier(0.16, 1, 0.3, 1);
    }}
    .section-title {{
      font-size: 13px;
      font-weight: 600;
      color: var(--text-muted);
      text-transform: uppercase;
      letter-spacing: 0.6px;
      margin-top: 6px;
    }}
    .pool-card {{
      background: rgba(255,255,255,0.02);
      border: 1px solid var(--card-border);
      border-radius: 12px;
      padding: 14px 16px;
      display: flex;
      flex-direction: column;
      gap: 10px;
    }}
    .pool-header {{
      display: flex;
      justify-content: space-between;
      align-items: center;
    }}
    .pool-name {{
      font-size: 13px;
      font-weight: 600;
    }}
    .pool-pct {{
      font-size: 13px;
      font-weight: 700;
      color: var(--accent);
    }}
    .pool-reset {{
      font-size: 11px;
      color: var(--text-muted);
    }}
    .footer {{
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-top: 10px;
      padding-top: 14px;
      border-top: 1px solid var(--card-border);
    }}
    .btn {{
      background: transparent;
      border: 1px solid var(--card-border);
      color: var(--text);
      padding: 7px 16px;
      border-radius: 8px;
      font-size: 12px;
      font-weight: 600;
      cursor: pointer;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      transition: all 0.2s ease;
    }}
    .btn:hover {{
      background: rgba(255,255,255,0.06);
      border-color: #555;
    }}
    .btn-primary {{
      background: var(--accent);
      border-color: var(--accent);
      color: #fff;
    }}
    .btn-primary:hover {{
      background: var(--accent-hover);
    }}
    .author-note {{
      font-size: 11px;
      color: var(--text-muted);
    }}
  </style>
</head>
<body>

<div class="container">
  <div class="header">
    <div class="header-left">
      <div class="logo-title">
        <svg class="claude-icon" viewBox="0 0 24 24" fill="currentColor">
          <path d="M12 2L14.2 8.4L20.6 6.2L16.4 12L20.6 17.8L14.2 15.6L12 22L9.8 15.6L3.4 17.8L7.6 12L3.4 6.2L9.8 8.4L12 2Z"/>
        </svg>
        <h1>额度使用情况</h1>
      </div>
      <div class="subtitle">实时查看各账号的限额使用率与重置倒计时</div>
      <div class="account-badge">
        <div class="dot"></div>
        <span id="activeEmail">加载中...</span>
        <span class="tier-tag" id="tierTag">Pro</span>
      </div>
    </div>
  </div>

  <div id="accountSelectorWrap" class="account-select-wrap" style="display:none;">
    <select id="accountSelect" onchange="onAccountChange()"></select>
  </div>

  <!-- Daily Session Card -->
  <div class="card">
    <div class="card-header">
      <div class="card-title">⚡️ 5小时 / 日限额 (Gemini 2.5 & 3.x)</div>
      <div class="stat-reset" id="dailyCountdown">⏱ 距离重置 --</div>
    </div>
    
    <div class="stat-main">
      <div class="stat-pct" id="dailyUsedPct">0%</div>
      <div class="stat-rem" id="dailyRemPct">已用</div>
    </div>

    <div class="progress-bar">
      <div class="progress-fill" id="dailyProgressBar" style="width: 0%;"></div>
    </div>

    <div class="stat-reset" id="dailyDetail">重置时间 --</div>
  </div>

  <!-- Weekly Session Card -->
  <div class="card">
    <div class="card-header">
      <div class="card-title">🔮 周限额</div>
      <div class="stat-reset" id="weeklyCountdown">⏱ 距离重置 --</div>
    </div>
    
    <div class="stat-main">
      <div class="stat-pct" id="weeklyUsedPct">0%</div>
      <div class="stat-rem" id="weeklyRemPct">已用</div>
    </div>

    <div class="progress-bar">
      <div class="progress-fill" id="weeklyProgressBar" style="width: 0%;"></div>
    </div>

    <div class="stat-reset" id="weeklyDetail">重置时间 --</div>
  </div>

  <!-- Model Quotas Section -->
  <div class="section-title">各模型额度明细</div>
  <div id="poolsContainer" style="display:flex; flex-direction:column; gap:10px;"></div>

  <div class="footer">
    <div class="author-note">Antigravity 账号切换器</div>
    <button id="refreshBtn" class="btn btn-primary" onclick="refreshUsage()">🔄 刷新</button>
  </div>
</div>

<script>
  const accountsData = {json_data};
  let activeKey = "{active_key}";

  function updateDisplay(accKey) {{
    const data = accountsData[accKey];
    if (!data) return;

    document.getElementById("activeEmail").innerText = data.email || accKey;
    document.getElementById("tierTag").innerText = data.tier || "Free";

    // Daily
    const daily = data.daily || data.session || {{}};
    const dUsed = daily.used_pct || 0;
    const dRem = daily.remaining_pct ?? 100;
    document.getElementById("dailyUsedPct").innerText = dUsed + "% 已用";
    document.getElementById("dailyRemPct").innerText = "（剩余 " + dRem + "%）";
    const dFill = document.getElementById("dailyProgressBar");
    dFill.style.width = Math.min(100, Math.max(0, dUsed)) + "%";
    dFill.style.background = dUsed > 85 ? "#E05252" : (dUsed > 60 ? "var(--yellow)" : "var(--accent)");
    document.getElementById("dailyCountdown").innerText = daily.resets_in === "已重置" ? "⏱ 已重置" : daily.resets_in !== "N/A" ? ("⏱ 距离重置 " + daily.resets_in) : "⏱ 暂无活跃限额";
    document.getElementById("dailyDetail").innerText = daily.reset_time !== "N/A" ? ("窗口重置时间：" + daily.reset_time) : "当前额度充足";

    // Weekly
    const weekly = data.weekly || {{}};
    const wUsed = weekly.used_pct || 0;
    const hasWeeklyQuota = weekly.remaining_pct != null && weekly.name !== "Weekly Limit (Claude & GPT)";
    document.getElementById("weeklyUsedPct").innerText = hasWeeklyQuota ? wUsed + "% 已用" : "--";
    document.getElementById("weeklyRemPct").innerText = hasWeeklyQuota ? "（剩余 " + weekly.remaining_pct + "%）" : "";
    const wFill = document.getElementById("weeklyProgressBar");
    wFill.style.width = Math.min(100, Math.max(0, wUsed)) + "%";
    wFill.style.background = wUsed > 85 ? "#E05252" : (wUsed > 60 ? "var(--yellow)" : "var(--accent)");
    document.getElementById("weeklyCountdown").innerText = !hasWeeklyQuota ? "周限额暂不可用" : weekly.resets_in === "已重置" ? "⏱ 已重置" : weekly.resets_in !== "N/A" ? ("⏱ 距离重置 " + weekly.resets_in) : "⏱ 暂无活跃限额";
    document.getElementById("weeklyDetail").innerText = hasWeeklyQuota && weekly.reset_time !== "N/A" ? ("窗口重置时间：" + weekly.reset_time) : "";

    // Pools
    const poolsContainer = document.getElementById("poolsContainer");
    poolsContainer.innerHTML = "";
    (data.pools || []).forEach(p => {{
      const poolDiv = document.createElement("div");
      poolDiv.className = "pool-card";
      
      const pUsed = p.used_pct || 0;
      const pColor = pUsed > 85 ? "#E05252" : (pUsed > 60 ? "var(--yellow)" : "var(--accent)");
      const pReset = (p.resets_in && p.resets_in !== "N/A") ? ("距离重置 " + p.resets_in + (p.reset_time && p.reset_time !== "N/A" ? "（" + p.reset_time + "）" : "")) : "随时可用";

      poolDiv.innerHTML = `
        <div class="pool-header">
          <div class="pool-name">${{p.name}}</div>
          <div class="pool-pct" style="color:${{pColor}};">${{pUsed}}% 已用</div>
        </div>
        <div class="progress-bar">
          <div class="progress-fill" style="width: ${{pUsed}}%; background: ${{pColor}};"></div>
        </div>
        <div class="pool-reset">${{pReset}}</div>
      `;
      poolsContainer.appendChild(poolDiv);
    }});
  }}

  // Setup account selector if multiple accounts
  const keys = Object.keys(accountsData);
  if (keys.length > 1) {{
    const select = document.getElementById("accountSelect");
    keys.forEach(k => {{
      const opt = document.createElement("option");
      opt.value = k;
      opt.text = (k === activeKey ? "🟢 " : "") + k;
      if (k === activeKey) opt.selected = true;
      select.appendChild(opt);
    }});
    document.getElementById("accountSelectorWrap").style.display = "block";
  }}

  function onAccountChange() {{
    const sel = document.getElementById("accountSelect");
    updateDisplay(sel.value);
  }}

  function refreshUsage() {{
    if (window.webkit && window.webkit.messageHandlers && window.webkit.messageHandlers.refresh) {{
      const btn = document.getElementById("refreshBtn");
      if (btn) {{ btn.innerText = "⏳ 刷新中..."; btn.disabled = true; }}
      window.webkit.messageHandlers.refresh.postMessage("refresh");
    }} else {{
      location.reload();
    }}
  }}

  updateDisplay(activeKey);

  // Real-time ticking countdown for both daily and weekly
  setInterval(() => {{
    const sel = document.getElementById("accountSelect");
    const currentKey = sel ? sel.value : activeKey;
    const data = accountsData[currentKey];
    if (!data) return;

    function tickTimer(elemId, isoStr) {{
      if (!isoStr) return;
      const target = new Date(isoStr).getTime();
      const now = new Date().getTime();
      const diff = Math.floor((target - now) / 1000);
      if (diff > 0) {{
        const d = Math.floor(diff / 86400);
        const h = Math.floor((diff % 86400) / 3600);
        const m = Math.floor((diff % 3600) / 60);
        const s = diff % 60;
        let str = "";
        if (d > 0) str += d + "天 ";
        if (h > 0 || d > 0) str += h + "小时 ";
        str += m + "分 " + s + "秒";
        const el = document.getElementById(elemId);
        if (el) el.innerText = "⏱ 距离重置 " + str;
      }}
    }}

    if (data.daily && data.daily.reset_iso) tickTimer("dailyCountdown", data.daily.reset_iso);
    if (data.weekly && data.weekly.reset_iso) tickTimer("weeklyCountdown", data.weekly.reset_iso);
  }}, 1000);
</script>

</body>
</html>
"""
    with open(USAGE_DASHBOARD_PATH, "w") as f:
        f.write(html_content)
    return USAGE_DASHBOARD_PATH

def load_settings():
    try:
        with open(os.path.join(ACCOUNTS_DIR, 'settings.json'), encoding='utf-8') as f:
            settings = json.load(f)
    except (OSError, ValueError):
        settings = {}
    if not isinstance(settings, dict):
        settings = {}
    if not isinstance(settings.get('low_risk_mode'), bool):
        settings['low_risk_mode'] = True
    if not isinstance(settings.get('auto_refresh'), bool):
        settings['auto_refresh'] = True
    return settings

def write_account_json(filename, data):
    """Atomically replace a JSON file in the accounts directory."""
    os.makedirs(ACCOUNTS_DIR, exist_ok=True)
    temp_path = None
    try:
        with tempfile.NamedTemporaryFile(mode='w', encoding='utf-8', dir=ACCOUNTS_DIR, delete=False) as f:
            temp_path = f.name
            json.dump(data, f, ensure_ascii=False)
        os.replace(temp_path, os.path.join(ACCOUNTS_DIR, filename))
        temp_path = None
    finally:
        if temp_path is not None:
            os.unlink(temp_path)

def save_settings(settings):
    write_account_json('settings.json', settings)

def parse_token_identity(token_str):
    """Extract local refresh_token and id_token_email from a go-keyring token without network calls."""
    if not token_str or not token_str.startswith('go-keyring-base64:'):
        return None, None
    try:
        raw_b64 = token_str.split('go-keyring-base64:', 1)[1]
        data = json.loads(base64.b64decode(raw_b64).decode('utf-8'))
        rf = (data.get('token') or {}).get('refresh_token') or None
        email = (data.get('id_token_email') or '').strip().lower() or None
        return rf, email
    except Exception:
        return None, None

def tokens_same_account(curr_token, saved_token, saved_email=None):
    if not curr_token or not saved_token:
        return False
    if curr_token == saved_token:
        return True
    curr_rf, curr_email = parse_token_identity(curr_token)
    saved_rf, saved_tok_email = parse_token_identity(saved_token)
    if curr_rf and saved_rf and curr_rf == saved_rf:
        return True
    target_email = (saved_tok_email or (saved_email or '').strip().lower()) or None
    if curr_email and target_email and curr_email == target_email:
        return True
    return False

def recalculate_cached_usage(usage_obj):
    usage = sanitize_quota_windows(usage_obj)
    if (not usage.get('gemini_5h')
            and usage_percentage(usage.get('daily'), 'Daily Limit (Gemini)') is not None
            and not _is_weekly_reset_horizon((usage.get('daily') or {}).get('reset_iso'))):
        q = dict(usage['daily'])
        q['remaining_pct'] = round(q['remaining_pct'])
        q['used_pct'] = max(0, min(100, 100 - q['remaining_pct']))
        usage['gemini_5h'] = q
    if (not usage.get('claude_weekly')
            and usage_percentage(usage.get('weekly'), 'Weekly Limit (Claude & GPT)') is not None
            and (usage.get('weekly') or {}).get('name') != 'Gemini Weekly'):
        q = dict(usage['weekly'])
        q['remaining_pct'] = round(q['remaining_pct'])
        q['used_pct'] = max(0, min(100, 100 - q['remaining_pct']))
        usage['claude_weekly'] = q
    for period in ('daily', 'weekly', *QUOTA_WINDOWS):
        quota = usage.get(period)
        if not isinstance(quota, dict) or not quota.get('reset_iso'):
            continue
        countdown, local_reset, secs, valid_iso = format_countdown(quota['reset_iso'])
        recalculated = dict(quota, resets_in=countdown, reset_secs=secs, reset_time=local_reset, reset_iso=valid_iso)
        if valid_iso and secs <= 0:
            recalculated.update(remaining_pct=100, used_pct=0, resets_in='已重置')
        usage[period] = recalculated
        if period == 'daily' and usage.get('session') == quota:
            usage['session'] = recalculated
    set_compatibility_quotas(usage)
    if 'pools' in usage:
        windows = {name: usage[key] for key, name in QUOTA_WINDOWS.items() if key in usage}
        usage['pools'] = [windows.get(pool.get('name'), pool) for pool in usage['pools']]
    return usage

def read_usage_cache():
    try:
        with open(os.path.join(ACCOUNTS_DIR, 'usage_cache.json'), encoding='utf-8') as f:
            mtime = os.fstat(f.fileno()).st_mtime
            cache = json.load(f)
    except (OSError, ValueError):
        return {}
    if not isinstance(cache, dict):
        return {}

    accounts = cache.get('accounts')
    if not isinstance(accounts, dict):
        return {'accounts': {key: value for key, value in cache.items() if isinstance(value, dict)}}
    cache['accounts'] = {key: value for key, value in accounts.items() if isinstance(value, dict)}
    if not isinstance(cache.get('fetched_at'), dict):
        cache['fetched_at'] = dict.fromkeys(accounts, mtime) if cache.get('quota_summary_version') in (1, 2) else {}
    else:
        cache['fetched_at'] = {
            key: fetched for key, fetched in cache['fetched_at'].items()
            if type(fetched) in (int, float) and math.isfinite(fetched)
        }
    if type(cache.get('active_checked_at')) not in (int, float):
        cache['active_checked_at'] = 0
    return cache

def merge_usage_cache(active_key, unsaved_token_hash, checked_at, updates, *, wait_for_lock=True):
    """Merge quota updates under a short-lived lock shared by CLI processes."""
    try:
        with open(os.path.join(ACCOUNTS_DIR, '.usage_cache.lock'), 'a+b') as lock:
            lock.seek(0)
            if IS_WINDOWS:
                import msvcrt
                msvcrt.locking(lock.fileno(), msvcrt.LK_LOCK if wait_for_lock else msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                mode = fcntl.LOCK_EX
                if not wait_for_lock:
                    mode |= fcntl.LOCK_NB
                fcntl.flock(lock.fileno(), mode)

            cache = read_usage_cache()
            accounts = cache.setdefault('accounts', {})
            fetched_at = cache.setdefault('fetched_at', {})
            if checked_at >= cache.get('active_checked_at', 0):
                cache.update(active_key=active_key, active_checked_at=checked_at, active_token_hash=unsaved_token_hash)
            for key, (usage, fetched, token_hash) in updates.items():
                if fetched >= fetched_at.get(key, 0):
                    if token_hash is None or token_hash == cache.get('unsaved_token_hash'):
                        usage = preserve_gemini_weekly(usage, accounts.get(key, {}))
                    else:
                        usage = sanitize_quota_windows(usage)
                    accounts[key] = usage
                    fetched_at[key] = fetched
                    if token_hash is not None:
                        cache['unsaved_token_hash'] = token_hash
            cache['quota_summary_version'] = 2
            write_account_json('usage_cache.json', cache)
    except OSError:
        pass

def find_usage_accounts(manifest, curr_token, low_risk):
    active_key = None
    tasks = {}
    for key, account in manifest.items():
        token_file = account.get('token_file')
        if not token_file:
            continue
        try:
            with open(token_file) as f:
                token = f.read().strip()
        except (OSError, UnicodeError):
            continue
        if not token:
            continue
        if active_key is None and tokens_same_account(curr_token, token, account.get('email') or key):
            active_key = key
            tasks[key] = (curr_token, account.get('email') or key)
            if low_risk:
                break
        elif not low_risk:
            tasks[key] = (token, account.get('email'))

    if curr_token and active_key is None:
        _, curr_email = parse_token_identity(curr_token)
        active_key = '当前账号'
        tasks[active_key] = (curr_token, curr_email)
    return active_key, tasks

def usage_percentage(quota, fallback_name=None):
    if not isinstance(quota, dict) or (fallback_name and quota.get('name') == fallback_name):
        return None
    pct = quota.get('remaining_pct')
    return pct if type(pct) in (int, float) and math.isfinite(pct) else None

def has_cached_quota(usage):
    return (any(usage_percentage(usage.get(key)) is not None for key in QUOTA_WINDOWS)
            or usage_percentage(usage.get('daily'), 'Daily Limit (Gemini)') is not None
            or usage_percentage(usage.get('weekly'), 'Weekly Limit (Claude & GPT)') is not None)

def preserve_gemini_weekly(usage, cached):
    """Preserve missing 5h/weekly windows from cache without cross-contaminating 5h and weekly."""
    if not isinstance(usage, dict):
        return usage
    inferred_5h = set(usage.get('_inferred_5h') or ())
    updated = sanitize_quota_windows(usage)
    cached_clean = sanitize_quota_windows(cached) if isinstance(cached, dict) else {}

    # Last-5h-of-week guard: if HTTP fetchAvailableModels returned a <=5.5h reset
    # whose timestamp matches cached weekly (and not cached 5h), route it to weekly.
    for family in ('gemini', 'claude'):
        if family not in inferred_5h:
            continue
        k5 = f'{family}_5h'
        kw = f'{family}_weekly'
        q5 = updated.get(k5)
        cw = cached_clean.get(kw)
        c5 = cached_clean.get(k5)
        if (isinstance(q5, dict) and not updated.get(kw)
                and isinstance(cw, dict) and _same_reset_time(q5.get('reset_iso'), cw.get('reset_iso'))
                and not _same_reset_time(q5.get('reset_iso'), (c5 or {}).get('reset_iso'))):
            updated[kw] = dict(q5, name=QUOTA_WINDOWS[kw])
            updated.pop(k5, None)

    changed = False
    for family in ('gemini', 'claude'):
        k5 = f'{family}_5h'
        kw = f'{family}_weekly'

        # Preserve missing weekly window from cache
        if not updated.get(kw):
            quota = cached_clean.get(kw)
            pct = usage_percentage(quota)
            if pct is not None:
                countdown, reset_time, seconds, iso = format_countdown(quota.get('reset_iso'))
                if seconds > 0:
                    updated[kw] = dict(quota, resets_in=countdown, reset_time=reset_time,
                                       reset_secs=seconds, reset_iso=iso)
                    changed = True
                elif iso and seconds <= 0:
                    q5_pct = usage_percentage(updated.get(k5))
                    if q5_pct is None or round(q5_pct) >= 100:
                        updated[kw] = dict(quota, remaining_pct=100, used_pct=0,
                                           resets_in='已重置', reset_time=reset_time,
                                           reset_secs=0, reset_iso=iso)
                        changed = True
                elif not iso and round(pct) >= 100:
                    q5_pct = usage_percentage(updated.get(k5))
                    if q5_pct is None or round(q5_pct) >= 100:
                        updated[kw] = dict(quota, remaining_pct=100, used_pct=0,
                                           resets_in=countdown, reset_time=reset_time,
                                           reset_secs=0, reset_iso='')
                        changed = True

        # Preserve missing 5h window from cache (when HTTP only saw the tighter weekly window)
        if not updated.get(k5):
            quota = cached_clean.get(k5)
            pct = usage_percentage(quota)
            if pct is not None:
                countdown, reset_time, seconds, iso = format_countdown(quota.get('reset_iso'))
                if seconds > 0:
                    updated[k5] = dict(quota, resets_in=countdown, reset_time=reset_time,
                                       reset_secs=seconds, reset_iso=iso)
                    changed = True
                elif iso and seconds <= 0:
                    updated[k5] = dict(quota, remaining_pct=100, used_pct=0,
                                       resets_in='已重置', reset_time=reset_time,
                                       reset_secs=0, reset_iso=iso)
                    changed = True
                elif not iso and round(pct) >= 100:
                    updated[k5] = dict(quota, remaining_pct=100, used_pct=0,
                                       resets_in=countdown, reset_time=reset_time,
                                       reset_secs=0, reset_iso='')
                    changed = True

    if changed or inferred_5h:
        set_compatibility_quotas(updated)
    return updated

def fresh_cached_quota(cache, key, usage):
    fetched = cache.get('fetched_at', {}).get(key, 0)
    return isinstance(fetched, (int, float)) and time.time() - fetched < 45 and has_cached_quota(usage)

def collect_all_accounts_usage(force_refresh=False, low_risk=None, live=None):
    """Return quota data for all saved accounts and the current account key."""
    use_settings = low_risk is None
    if use_settings:
        low_risk = load_settings().get('low_risk_mode', True)
    cache = read_usage_cache()
    manifest = load_manifest()
    curr_token = get_current_keychain_token()
    checked_at = time.time()
    active_key, tasks = find_usage_accounts(manifest, curr_token, low_risk)
    unsaved_token_hash = hashlib.sha256(curr_token.encode('utf-8')).hexdigest() if active_key == '当前账号' else None

    emails = {key: account.get('email') or key for key, account in manifest.items()}
    if unsaved_token_hash is not None:
        emails[active_key] = active_key
    cached_accounts = cache.get('accounts', {})
    all_data = {key: cached_accounts.get(key) or {'email': email} for key, email in emails.items()}
    if unsaved_token_hash is not None and unsaved_token_hash != cache.get('unsaved_token_hash'):
        all_data[active_key] = {'email': active_key}

    def fetch_one(item):
        key, (token, email) = item
        if key != active_key and use_settings and load_settings().get('low_risk_mode', True):
            return key, None, 0
        fetched = time.time()
        if key == active_key:
            cached_email = all_data[key].get('email')
            if not email and cached_email not in (None, '', 'Unknown', '当前账号'):
                email = cached_email
            usage = fetch_active_usage_via_cli(known_email=email)
            if usage:
                if not (QUOTA_WINDOWS.keys() <= usage.keys()):
                    http_usage = fetch_antigravity_usage(token, known_email=email)
                    usage = merge_usage_windows(usage, http_usage)
                return key, usage if get_current_keychain_token() == token else None, fetched
        if live is not None:
            return key, fetch_antigravity_usage(token, known_email=email, deadline=time.monotonic() + 12), fetched
        return key, fetch_antigravity_usage(token, known_email=email), fetched

    updates = {}
    if tasks and (force_refresh or cache.get('quota_summary_version') != 2
                  or not all(fresh_cached_quota(cache, key, all_data[key]) for key in tasks)):
        with ThreadPoolExecutor(max_workers=2) as executor:
            for key, usage, fetched in executor.map(fetch_one, tasks.items()):
                if usage:
                    if usage.get('email') in (None, '', 'Unknown'):
                        usage['email'] = emails[key]
                    if live is not None:
                        live[key] = usage
                    updates[key] = (usage, fetched, unsaved_token_hash if key == active_key else None)
                    all_data[key] = preserve_gemini_weekly(usage, all_data[key])

    if (updates or cache.get('active_key') != active_key
            or cache.get('active_token_hash', cache.get('unsaved_token_hash')) != unsaved_token_hash):
        merge_usage_cache(active_key, unsaved_token_hash, checked_at, updates)

    for key, usage in all_data.items():
        if key not in updates:
            usage = recalculate_cached_usage(usage)
        all_data[key] = dict(usage, is_snapshot=key != active_key and key not in updates and has_cached_quota(usage))
    return all_data, active_key

def snapshot_active_account(allow_cli=True, max_age_secs=180, http_timeout=1.5):
    """Capture the outgoing account before changing the credential."""
    try:
        cache = read_usage_cache()
        manifest = load_manifest()
        token = get_current_keychain_token()
        if not token:
            return
        checked_at = time.time()
        key, tasks = find_usage_accounts(manifest, token, low_risk=True)
        token_hash = hashlib.sha256(token.encode('utf-8')).hexdigest()
        cached_accounts = cache.get('accounts', {})
        same_unsaved = cache.get('unsaved_token_hash') == token_hash
        unsaved_token_hash = token_hash if key == '当前账号' else None
        cached = cached_accounts.get(key, {}) if unsaved_token_hash is None or same_unsaved else {}

        def fresh_snapshot(key, usage):
            if not (QUOTA_WINDOWS.keys() <= usage.keys() and has_cached_quota(usage)):
                return False
            fetched_ts = (cache.get('fetched_at') or {}).get(key)
            if isinstance(fetched_ts, (int, float)) and time.time() - fetched_ts < max_age_secs:
                return True
            return fresh_cached_quota(cache, key, usage)

        if fresh_snapshot(key, cached):
            return
        unsaved = cached_accounts.get('当前账号', {})
        email = tasks[key][1] or cached.get('email')
        if key != '当前账号' and same_unsaved and fresh_snapshot('当前账号', unsaved):
            # The wizard may just have saved this token under a manifest key.
            usage = dict(unsaved, email=email or unsaved.get('email'))
            fetched = cache['fetched_at']['当前账号']
        else:
            fetched = time.time()
            usage = fetch_active_usage_via_cli(known_email=email) if allow_cli else None
            if not usage or not (QUOTA_WINDOWS.keys() <= usage.keys()):
                http_usage = fetch_antigravity_usage(
                    token, known_email=email, deadline=time.monotonic() + http_timeout,
                )
                usage = merge_usage_windows(usage, http_usage)
        if usage and has_cached_quota(usage) and get_current_keychain_token() == token:
            merge_usage_cache(key, unsaved_token_hash, checked_at,
                              {key: (usage, fetched, unsaved_token_hash)})
    except (OSError, RuntimeError, ValueError):
        pass

def task_monitor():
    # The portable AppleScript bundle has no menu timer and needs no hook dependency.
    if load_settings().get('auto_resume') is True:
        import task_resume
        return task_resume
    return None

def auto_policy():
    settings = load_settings()
    if not IS_MACOS or settings.get('auto_switch') is not True or not settings['auto_refresh']:
        return None
    family = settings.get('auto_family', 'gemini')
    threshold = settings.get('auto_threshold', 5)
    if family in ('gemini', 'claude') and type(threshold) is int and 1 <= threshold <= 50:
        return family, threshold
    return None

def auto_windows(usage, family):
    """Only use windows from this request, never cache estimates or legacy defaults."""
    result = []
    for window in ('5h', 'weekly'):
        quota = usage.get(f'{family}_{window}')
        pct = usage_percentage(quota)
        if pct is None or not 0 <= pct <= 100:
            continue
        reset = quota.get('reset_iso')
        if reset and (_parse_iso_timestamp(reset) or 0) <= time.time():
            continue
        if window == '5h' and (_is_weekly_reset_horizon(reset) or family in usage.get('_inferred_5h', ())):
            continue
        result.append(pct)
    return result

def active_windows(usage, family):
    """A current pool can warn of exhaustion even if its exact window is unclear.

    This signal is only used to trigger a second live check. It can never certify
    a destination account or authorize dispatch of a task on its own.
    """
    values = auto_windows(usage, family)
    if family in usage.get('_inferred_5h', ()):
        pool = usage.get(family + '_5h')
        pct = usage_percentage(pool)
        reset = _parse_iso_timestamp(pool.get('reset_iso')) if isinstance(pool, dict) else None
        if (pct is not None and 0 <= pct <= 100 and reset
                and 0 < reset - time.time() <= FIVE_HOUR_WINDOW_MAX_SECS):
            values.append(pct)
    return values


def auto_candidate(usage, cached, family):
    """Rank explicit live quotas first. Never select an account on cached data alone."""
    direct = auto_windows(usage, family)
    if len(direct) == 2:
        return (2, min(direct), sum(direct))

    now = time.time()
    short, week = family + '_5h', family + '_weekly'
    inferred = family in usage.get('_inferred_5h', ())
    if not direct and not (inferred and usage.get(short)):
        return None

    # Use the pre-fetch cache. The display cache may have already rolled a window
    # over to 100% or updated its account-level timestamp on a partial response.
    prior = {}
    if usage.get('email') and usage['email'] == cached.get('email'):
        for name, limit in ((short, FIVE_HOUR_WINDOW_MAX_SECS), (week, 7 * 86400 + 1800)):
            row = cached.get(name)
            if not isinstance(row, dict):
                continue
            reset = _parse_iso_timestamp(row.get('reset_iso'))
            pct = usage_percentage(row)
            if reset and 0 < reset - now <= limit and pct is not None and 0 <= pct <= 100:
                prior[name] = row

    # A pool's reset can belong to the weekly limit during its final five hours.
    # Retain the existing window disambiguation, but reject invalid live buckets
    # instead of silently substituting older data.
    for name in (short, week):
        if name not in usage:
            continue
        row = usage[name]
        pct = usage_percentage(row)
        if pct is None or not 0 <= pct <= 100:
            return None
        reset = row.get('reset_iso')
        if reset and (_parse_iso_timestamp(reset) or 0) <= now:
            return None
        if name == short and (_is_weekly_reset_horizon(reset) or (inferred and not reset)):
            return None
    if inferred and short in usage:
        reset = usage[short].get('reset_iso')
        weekly_reset = (usage.get(week) or prior.get(week) or {}).get('reset_iso')
        if _same_reset_time(reset, weekly_reset):
            # A single observation cannot confirm two windows.
            if week in usage or _same_reset_time(reset, prior.get(short, {}).get('reset_iso')):
                return None
    combined = preserve_gemini_weekly(usage, prior)
    values = auto_windows(combined, family)
    if len(values) == 2:
        return (len(direct), min(values), sum(values))
    return None

def auto_target(live, active, family, threshold, cached=None):
    choices = {}
    for key, usage in live.items():
        if key == active:
            continue
        score = auto_candidate(usage, (cached or {}).get(key, {}), family)
        if score and score[1] > threshold:
            choices[key] = score
    return max(choices, key=choices.get, default=None)

def auto_idle(quiet_seconds=120):
    # Conversation storage has no stable public "running" flag. Check timestamps only.
    path = get_antigravity_app_path()
    if not path.endswith('/Antigravity.app') or not _macos_pids_matching([path + '/Contents/MacOS/Antigravity']):
        return False
    if _macos_pids_matching(['/Applications/Antigravity IDE.app/Contents/MacOS/']):
        return False
    try:
        directory = os.path.expanduser('~/.gemini/antigravity/conversations')
        cutoff = time.time() - quiet_seconds
        with os.scandir(directory) as files:
            for item in files:
                if item.name.endswith(('.db', '.db-wal', '.pb')) and item.stat().st_mtime >= cutoff:
                    return False
        return os.stat(directory).st_mtime < cutoff
    except OSError:
        return False

def auto_quit(path):
    # Request a normal quit. Never escalate to signals for an unattended switch.
    script = """ObjC.import('AppKit');
    var apps = $.NSRunningApplication.runningApplicationsWithBundleIdentifier('com.google.antigravity');
    var accepted = Number(apps.count) === 1 && apps.objectAtIndex(0).terminate;
    String(accepted) === 'true' || Number(accepted) === 1;"""
    code, result, _ = run_cmd(['/usr/bin/osascript', '-l', 'JavaScript', '-e', script])
    if code or result != 'true':
        return False
    return _wait_for_exit(lambda: _macos_antigravity_running(path), 10)

def auto_check(live, active, refreshed=None):
    trace = {}
    try:
        status = _auto_decision(live, active, refreshed, trace)
    except Exception as error:
        trace['status'] = '检查出错'
        trace['error'] = type(error).__name__
        raise
    else:
        trace['status'] = status
        return status
    finally:
        # Deliberately exclude account keys, tokens, paths and transcript text.
        try:
            path = os.path.join(ACCOUNTS_DIR, 'auto_decisions.jsonl')
            if os.path.exists(path) and os.path.getsize(path) > 512 * 1024:
                os.replace(path, path + '.1')
            with open(path, 'a', encoding='utf-8') as log:
                log.write(json.dumps(dict(at=time.strftime('%Y-%m-%d %H:%M:%S'), **trace),
                                     ensure_ascii=False) + '\n')
        except OSError:
            pass


def _auto_decision(live, active, refreshed, trace):
    policy = auto_policy()
    if not policy:
        return '已暂停'
    family, threshold = policy
    keys = list(load_manifest())
    if not active or active not in keys:
        return '请先保存当前账号'
    trace.update(account=keys.index(active)+1, threshold=threshold,
                 live={f:active_windows(live.get(active, {}), f) for f in ('gemini','claude')})
    monitor = task_monitor()
    task = None
    if monitor:
        task, hold = monitor.inspect(active)
        if hold:
            if (hold != '正在续跑' and
                    any(v <= threshold for v in trace['live'][family])):
                alert_path = os.path.join(ACCOUNTS_DIR, 'auto_hold_notice.json')
                try:
                    with open(alert_path) as f:
                        last = json.load(f)
                except (OSError, ValueError):
                    last = {}
                if (not isinstance(last, dict) or last.get('reason') != hold or
                        last.get('account') != trace['account'] or
                        not isinstance(last.get('until'), (int, float)) or
                        time.time() >= last['until']):
                    notify('额度已低，暂缓自动切号。' + hold, sound=False)
                    try:
                        write_account_json('auto_hold_notice.json', dict(
                            account=trace['account'], reason=hold, until=time.time()+600))
                    except OSError:
                        pass
            return hold
        if task:
            family = task['family']
    running = bool(task and task['phase'] == 'running')
    values = active_windows(live.get(active, {}), family)
    trace.update(family=family, task=task['phase'] if task else None)
    # Only a single desktop task whose Stop hook explicitly confirmed fullyIdle
    # can shorten the grace period. Unknown sessions retain the original guard.
    fast = bool(task and task['phase'] == 'ready' and task.get('kind') == 'app')
    def idle():
        return auto_idle(12) if fast else auto_idle()

    if not values:
        return '实时额度不可用'
    if min(values) > threshold:
        if running:
            return ('Gemini' if family == 'gemini' else 'Claude/GPT') + ' 任务运行中'
        if task:
            return '额度已恢复，请核对原任务'
        return '监控中' if len(values) == 2 else '仅一项额度可用'
    state_path = os.path.join(ACCOUNTS_DIR, 'auto_switch_state.json')
    try:
        with open(state_path) as f:
            state = json.load(f)
    except (ValueError, OSError):
        state = {}
    now = time.time()
    if not isinstance(state, dict) or any(type(state.get(k, 0)) not in (float, int)
                                          for k in ('cooldown', 'retry', 'notice')):
        state = {}
    if now < state.get('cooldown', 0) <= now + 600:
        return '切换冷却中'
    if not running and not idle():
        return '等待任务停止写入' if fast else '等待应用空闲 2 分钟'
    if task and not find_agy_bin():
        return '找不到 AGY CLI，暂缓切号'
    if state.get('family') == family and state.get('threshold') == threshold and state.get('active') == active:
        if now < state.get('retry', 0) <= now + 300:
            return '暂无可用账号，稍后重试'
    else:
        state = dict(active=active, family=family, threshold=threshold)

    # Refresh alternate accounts only on demand. Reconfirm the active window too.
    cached = read_usage_cache().get('accounts', {})
    fresh = {}
    _, current = collect_all_accounts_usage(force_refresh=True, low_risk=False, live=fresh)
    trace['recheck'] = active_windows(fresh.get(active, {}), family)
    if current != active or min(trace['recheck'], default=101) > threshold:
        return '等待下次复核'
    if task:
        fresh = {k: v for k, v in fresh.items() if monitor.allowed(k)}
    target = auto_target(fresh, active, family, threshold, cached)
    trace['candidates'] = {i:auto_candidate(fresh.get(k, {}), cached.get(k, {}), family)
                           for i,k in enumerate(keys, 1) if k != active}
    trace['target'] = keys.index(target)+1 if target in keys else None
    if not target:
        state['retry'] = time.time() + 300
        if now >= state.get('notice', 0):
            notify('额度已低，暂无两项额度均充足的备用账号，5 分钟后重试。', sound=False)
            state['notice'] = now + 1800
        write_account_json('auto_switch_state.json', state)
        return '暂无可用账号，稍后重试'

    if running:
        if auto_policy() == policy and monitor.enabled() and monitor.arm(task):
            return '等待下一步保存进度'
        return '等待任务状态更新'
    context = monitor.checkpoint(task) if task else None
    if task and not context:
        return '未找到进度，暂缓切号'

    def still_valid(token, stopped=False):
        if monitor and (not monitor.enabled() or monitor.inspect(active) != (task, '')):
            return False
        if task and (not monitor.allowed(target) or monitor.checkpoint(task) != context):
            return False
        if auto_policy() != policy or (not stopped and not idle()) or os.getppid() == 1:
            return False
        current_token = get_current_keychain_token()
        key, _ = find_usage_accounts(load_manifest(), current_token, True)
        return (key == active and not tokens_same_account(current_token, token, target)
                and time.time() - now < 90
                and min(active_windows(fresh.get(active, {}), family), default=101) <= threshold
                and auto_target(fresh, active, family, threshold, cached) == target)

    if auto_policy() != policy or not idle():
        return '等待下次复核'
    write_account_json('auto_switch_state.json', {'cooldown': time.time() + 600})
    if switch_to_account(target, auto_guard=still_valid):
        # Recheck both windows as the active account before submitting any work.
        confirmed = {}
        data, current = collect_all_accounts_usage(force_refresh=True, low_risk=True, live=confirmed)
        if refreshed is not None:
            refreshed.update(data=data, active=current)
        key, _ = find_usage_accounts(load_manifest(), get_current_keychain_token(), True)
        values = auto_windows(confirmed.get(target, {}), family)
        trace.update(verified=values, identity_ok=current == target and key == target)
        if current != target or key != target or len(values) != 2 or min(values) <= threshold:
            notify('切号后未能确认新账号的两项实时额度，请核对账号和任务。', sound=False)
            return '已自动切换，额度复核未通过'
        if task:
            if auto_policy() == policy and monitor.dispatch(task, target, context, find_agy_bin()):
                return '已自动切换，正在续跑'
            notify('账号已切换，任务状态变化，未自动提交。', sound=False)
            return '已自动切换，请核对任务'
        return '已自动切换'
    notify('自动切换未完成，已暂停尝试 10 分钟。', sound=False)
    return '未切换，10 分钟后重试'


def print_usage_json(force_refresh=False, query_all=False, active_only=False, auto=False):
    live = {} if auto else None
    status = None
    low_risk = load_settings().get('low_risk_mode', True)
    effective_low_risk = False if query_all else (True if active_only else None)
    with redirect_stdout(sys.stderr):
        all_data, active_key = collect_all_accounts_usage(
            force_refresh=force_refresh or auto,
            low_risk=True if auto else effective_low_risk, live=live,
        )
        if auto:
            refreshed = {}
            status = auto_check(live, active_key, refreshed)
            if refreshed:
                all_data, active_key = refreshed['data'], refreshed['active']

    accounts = []
    for key in sorted(all_data, key=lambda key: (key != active_key, key)):
        usage = all_data[key]
        account = {
            'key': key,
            'email': usage.get('email') or key,
            'is_active': key == active_key,
            'is_snapshot': usage['is_snapshot'],
        }
        legacy_names = {'daily': 'Daily Limit (Gemini)', 'weekly': 'Weekly Limit (Claude & GPT)'}
        for period in (*legacy_names, *QUOTA_WINDOWS):
            quota = usage.get(period) or {}
            pct = usage_percentage(quota, legacy_names.get(period))
            countdown = quota.get('resets_in')
            reset_time = quota.get('reset_time')
            pct_field = 'remaining_pct' if period in legacy_names else 'pct'
            account[f'{period}_{pct_field}'] = pct
            account[f'{period}_resets_in'] = countdown if pct is not None and countdown not in (None, '', 'N/A') else '--'
            if period in legacy_names:
                account[f'{period}_reset_time'] = reset_time if pct is not None else None
            else:
                account[f'{period}_reset_time'] = reset_time if pct is not None and reset_time not in ('', 'N/A') else None
                account[f'{period}_reset_iso'] = (quota.get('reset_iso') or '') if pct is not None else ''
        accounts.append(account)
    payload = {'low_risk_mode': low_risk, 'active_key': active_key, 'accounts': accounts}
    if auto:
        payload['auto_status'] = status
    print(json.dumps(payload, ensure_ascii=False, allow_nan=False))

def open_claude_usage_window(target_key=None, force_refresh=False, open_browser=True):
    """Fetch usage and open the native macOS popup window (or browser fallback)."""
    all_data, active_key = collect_all_accounts_usage(force_refresh=force_refresh)
    all_data = {key: usage for key, usage in all_data.items() if has_cached_quota(usage)}

    if not all_data:
        ui_alert("错误", "无法获取 Antigravity 额度，请检查网络连接或先登录 Antigravity。", is_critical=True)
        return

    chosen_key = target_key if target_key in all_data else (active_key if active_key in all_data else next(iter(all_data)))
    dashboard_path = generate_claude_html_dashboard(all_data, chosen_key)
    
    if not open_browser:
        return dashboard_path

    play_sound("Glass")
    
    menubar_bin = "/Applications/AntigravityMenuBar.app/Contents/MacOS/AntigravityMenuBar"
    if IS_MACOS and os.path.exists(menubar_bin):
        code, _, _ = run_cmd(['pgrep', '-x', 'AntigravityMenuBar'])
        if code != 0:
            subprocess.Popen(['open', '/Applications/AntigravityMenuBar.app'])
            time.sleep(0.8)
        subprocess.Popen([menubar_bin, '--trigger-usage'])
        return dashboard_path

    chrome_path = "/Applications/Google Chrome.app"
    if IS_MACOS and os.path.exists(chrome_path):
        subprocess.Popen(['open', '-a', 'Google Chrome', f'file://{dashboard_path}'])
    elif IS_LINUX and shutil.which('google-chrome'):
        subprocess.Popen(['google-chrome', f'file://{dashboard_path}'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    else:
        open_url(dashboard_path)
    return dashboard_path

def _win32_cred_api():
    """Return configured advapi32 CredReadW/CredWriteW/CredDeleteW/CredFree bindings (Windows only)."""
    import ctypes
    from ctypes import wintypes

    class FILETIME(ctypes.Structure):
        _fields_ = [("dwLowDateTime", wintypes.DWORD), ("dwHighDateTime", wintypes.DWORD)]

    class CREDENTIALW(ctypes.Structure):
        _fields_ = [
            ("Flags", wintypes.DWORD),
            ("Type", wintypes.DWORD),
            ("TargetName", wintypes.LPWSTR),
            ("Comment", wintypes.LPWSTR),
            ("LastWritten", FILETIME),
            ("CredentialBlobSize", wintypes.DWORD),
            ("CredentialBlob", ctypes.POINTER(ctypes.c_ubyte)),
            ("Persist", wintypes.DWORD),
            ("AttributeCount", wintypes.DWORD),
            ("Attributes", ctypes.c_void_p),
            ("TargetAlias", wintypes.LPWSTR),
            ("UserName", wintypes.LPWSTR),
        ]

    advapi32 = ctypes.WinDLL('advapi32', use_last_error=True)
    advapi32.CredReadW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, ctypes.POINTER(ctypes.POINTER(CREDENTIALW))]
    advapi32.CredReadW.restype = wintypes.BOOL
    advapi32.CredWriteW.argtypes = [ctypes.POINTER(CREDENTIALW), wintypes.DWORD]
    advapi32.CredWriteW.restype = wintypes.BOOL
    advapi32.CredDeleteW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD]
    advapi32.CredDeleteW.restype = wintypes.BOOL
    advapi32.CredFree.argtypes = [ctypes.c_void_p]
    advapi32.CredFree.restype = None
    return ctypes, advapi32, CREDENTIALW

def _win32_cred_read(target):
    if not IS_WINDOWS:
        return None
    try:
        ctypes, advapi32, CREDENTIALW = _win32_cred_api()
        ptr = ctypes.POINTER(CREDENTIALW)()
        if not advapi32.CredReadW(target, 1, 0, ctypes.byref(ptr)):
            return None
        try:
            cred = ptr.contents
            size = int(cred.CredentialBlobSize)
            if size <= 0 or not cred.CredentialBlob:
                return None
            raw = bytes(ctypes.string_at(cred.CredentialBlob, size))
            try:
                text = raw.decode('utf-8')
                if text.startswith('go-keyring-base64:'):
                    return text
            except UnicodeDecodeError:
                pass
            try:
                text16 = raw.decode('utf-16-le').rstrip('\x00')
                if text16.startswith('go-keyring-base64:'):
                    return text16
            except UnicodeDecodeError:
                pass
            return raw.decode('utf-8', errors='ignore').strip() or None
        finally:
            advapi32.CredFree(ptr)
    except Exception:
        return None

def _win32_cred_write(target, username, secret):
    if not IS_WINDOWS:
        return False, "Not Windows"
    try:
        ctypes, advapi32, CREDENTIALW = _win32_cred_api()
        data = secret.encode('utf-8')
        buf = (ctypes.c_ubyte * len(data)).from_buffer_copy(data)
        cred = CREDENTIALW()
        cred.Flags = 0
        cred.Type = 1
        cred.TargetName = target
        cred.Comment = None
        cred.CredentialBlobSize = len(data)
        cred.CredentialBlob = ctypes.cast(buf, ctypes.POINTER(ctypes.c_ubyte))
        cred.Persist = 2
        cred.AttributeCount = 0
        cred.Attributes = None
        cred.TargetAlias = None
        cred.UserName = username
        if not advapi32.CredWriteW(ctypes.byref(cred), 0):
            return False, f"CredWriteW error {ctypes.get_last_error()}"
        return True, ""
    except Exception as e:
        return False, str(e)

def _win32_cred_delete(target):
    if not IS_WINDOWS:
        return False
    try:
        ctypes, advapi32, _ = _win32_cred_api()
        if advapi32.CredDeleteW(target, 1, 0):
            return True
        return ctypes.get_last_error() == 1168
    except Exception:
        return False

def get_current_keychain_token():
    """Retrieve raw base64 Go-keyring string from OS credential store."""
    if IS_MACOS:
        code, out, _ = run_cmd(['security', 'find-generic-password', '-s', 'gemini', '-a', 'antigravity', '-w'])
        if code == 0 and out.startswith('go-keyring-base64:'):
            return out
        return None
    elif IS_LINUX:
        if shutil.which('secret-tool'):
            code, out, _ = run_cmd(['secret-tool', 'lookup', 'service', 'gemini', 'username', 'antigravity'])
            if code == 0 and out.startswith('go-keyring-base64:'):
                return out
        try:
            import importlib
            keyring = importlib.import_module('keyring')
            tok = keyring.get_password('gemini', 'antigravity')
            if tok and tok.startswith('go-keyring-base64:'):
                return tok
        except Exception:
            pass
        return None
    elif IS_WINDOWS:
        for target in ('gemini:antigravity', 'gemini'):
            tok = _win32_cred_read(target)
            if tok and tok.startswith('go-keyring-base64:'):
                return tok
        try:
            import importlib
            keyring = importlib.import_module('keyring')
            tok = keyring.get_password('gemini', 'antigravity')
            if tok and tok.startswith('go-keyring-base64:'):
                return tok
        except Exception:
            pass
        return None
    return None

def set_keychain_token(token):
    """Write token to native OS credential store."""
    if IS_MACOS:
        code, _, err = run_cmd(['security', 'add-generic-password', '-U', '-s', 'gemini', '-a', 'antigravity', '-w', token])
        return code == 0, err
    elif IS_LINUX:
        if shutil.which('secret-tool'):
            code, _, err = run_cmd(['secret-tool', 'store', "--label=Password for 'antigravity' on 'gemini'", 'service', 'gemini', 'username', 'antigravity'], input_text=token)
            if code == 0:
                return True, ""
        try:
            import importlib
            keyring = importlib.import_module('keyring')
            keyring.set_password('gemini', 'antigravity', token)
            return True, ""
        except Exception as e:
            return False, str(e)
    elif IS_WINDOWS:
        ok, err = _win32_cred_write('gemini:antigravity', 'antigravity', token)
        if ok:
            return True, ""
        try:
            import importlib
            keyring = importlib.import_module('keyring')
            keyring.set_password('gemini', 'antigravity', token)
            return True, ""
        except Exception as e:
            return False, f"{err}; keyring fallback failed: {e}"
    return False, "Unsupported OS credential backend"

def delete_keychain_token():
    """Delete token from native OS credential store."""
    if IS_MACOS:
        code, _, _ = run_cmd(['security', 'delete-generic-password', '-s', 'gemini', '-a', 'antigravity'])
        return code == 0
    elif IS_LINUX:
        if shutil.which('secret-tool'):
            code, _, _ = run_cmd(['secret-tool', 'clear', 'service', 'gemini', 'username', 'antigravity'])
            if code == 0:
                return True
        try:
            import importlib
            keyring = importlib.import_module('keyring')
            keyring.delete_password('gemini', 'antigravity')
            return True
        except Exception:
            pass
        return False
    elif IS_WINDOWS:
        ok1 = _win32_cred_delete('gemini:antigravity')
        ok2 = _win32_cred_delete('gemini')
        return ok1 or ok2
    return False

def extract_email_from_token(token_str):
    """Query Google userinfo API to get email associated with access token."""
    if not token_str or not token_str.startswith('go-keyring-base64:'):
        return None
    try:
        raw_b64 = token_str.split('go-keyring-base64:', 1)[1]
        data = json.loads(base64.b64decode(raw_b64).decode('utf-8'))
        access_token = data.get('token', {}).get('access_token')
        if access_token:
            req = urllib.request.Request(
                'https://www.googleapis.com/oauth2/v3/userinfo',
                headers={'Authorization': f'Bearer {access_token}'}
            )
            with urllib.request.urlopen(req, timeout=2.5) as r:
                info = json.loads(r.read().decode('utf-8'))
                return info.get('email')
    except Exception:
        pass
    return None

def load_manifest():
    """Load the manifest of saved accounts."""
    os.makedirs(ACCOUNTS_DIR, exist_ok=True)
    if os.path.exists(MANIFEST_PATH):
        try:
            with open(MANIFEST_PATH, 'r') as f:
                return json.load(f)
        except Exception:
            return {}
    return {}

def save_manifest(manifest):
    """Save the manifest of accounts."""
    os.makedirs(ACCOUNTS_DIR, exist_ok=True)
    with open(MANIFEST_PATH, 'w') as f:
        json.dump(manifest, f, indent=2)

def save_current_account(custom_label=None):
    """Save the currently active OS account to disk."""
    token = get_current_keychain_token()
    if not token:
        ui_alert("错误", "在系统钥匙串中未检测到已登录的 Antigravity 账号，请先登录 Antigravity。", is_critical=True)
        return False
    
    email = extract_email_from_token(token)
    if not email:
        email = ui_input("保存账号", "请输入该账号的邮箱或备注名：", default_val="my-account@gmail.com")
        if not email:
            return False

    key = custom_label if custom_label else email
    token_file = os.path.join(ACCOUNTS_DIR, f"{key.replace('/', '_')}.token")
    with open(token_file, 'w') as f:
        f.write(token)
    
    manifest = load_manifest()
    manifest[key] = {
        'label': key,
        'email': email,
        'token_file': token_file,
        'saved_at': time.strftime('%Y-%m-%d %H:%M:%S')
    }
    save_manifest(manifest)
    play_sound("Glass")
    notify(f"账号 '{key}' 保存成功！", sound=False)
    print(f"✓ 账号已保存：{key}")
    return True

def get_antigravity_app_path():
    """Locate Antigravity application path on current OS."""
    if IS_MACOS:
        candidates = [
            "/Applications/Antigravity.app",
            "/Applications/Antigravity IDE.app",
            os.path.expanduser("~/Applications/Antigravity.app"),
            os.path.expanduser("~/Applications/Antigravity IDE.app")
        ]
        for p in candidates:
            if os.path.exists(p):
                return p
        return "/Applications/Antigravity.app"
    elif IS_LINUX:
        candidates = [
            "/opt/antigravity/antigravity",
            "/opt/antigravity/Antigravity-x64/antigravity",
            "/opt/Antigravity/antigravity",
            "/opt/antigravity-ide/antigravity-ide",
            "/opt/antigravity-ide/Antigravity-IDE/antigravity-ide",
            "/usr/local/bin/antigravity",
            "/usr/bin/antigravity",
            "/usr/local/bin/antigravity-ide",
            "/usr/bin/antigravity-ide",
            os.path.expanduser("~/.local/share/antigravity/antigravity")
        ]
        for p in candidates:
            if os.path.exists(p) and os.access(p, os.X_OK):
                return p
        for cmd in ['antigravity', 'antigravity-ide']:
            w = shutil.which(cmd)
            if w:
                return w
        return "antigravity"
    elif IS_WINDOWS:
        local_app = os.environ.get('LOCALAPPDATA') or os.path.expanduser('~\\AppData\\Local')
        prog_files = os.environ.get('ProgramFiles') or 'C:\\Program Files'
        prog_x86 = os.environ.get('ProgramFiles(x86)') or 'C:\\Program Files (x86)'
        candidates = [
            os.path.join(local_app, 'Programs', 'antigravity', 'Antigravity.exe'),
            os.path.join(local_app, 'Programs', 'Antigravity', 'Antigravity.exe'),
            os.path.join(prog_files, 'Antigravity', 'Antigravity.exe'),
            os.path.join(prog_files, 'antigravity', 'Antigravity.exe'),
            os.path.join(prog_x86, 'Antigravity', 'Antigravity.exe'),
        ]
        for p in candidates:
            if os.path.isfile(p):
                return p
        return candidates[0]
    return "Antigravity"

def _macos_pids_matching(prefixes):
    """Return PIDs (excluding current process) whose executable path matches any prefix."""
    code, out, _ = run_cmd(['ps', '-eo', 'pid=,comm='])
    if code != 0 or not out:
        return []
    me = os.getpid()
    pids = []
    for line in out.splitlines():
        parts = line.strip().split(None, 1)
        if len(parts) != 2 or not parts[0].isdigit():
            continue
        pid = int(parts[0])
        if pid == me:
            continue
        comm = parts[1].strip()
        if any(comm == p or comm.startswith(p) for p in prefixes):
            pids.append(pid)
    return pids

def _macos_signal_pids(pids, sig):
    for pid in pids:
        try:
            os.kill(pid, sig)
        except OSError:
            pass

def _macos_antigravity_running(app_path):
    return bool(_macos_pids_matching([
        f"{app_path}/Contents/MacOS/Antigravity",
        "/Applications/Antigravity IDE.app/Contents/MacOS/",
    ]))

def _wait_for_exit(check_fn, timeout_secs, interval=0.08):
    deadline = time.monotonic() + timeout_secs
    while time.monotonic() < deadline:
        if not check_fn():
            return True
        time.sleep(interval)
    return not check_fn()

def refresh_token_payload_if_needed(token_str, min_valid_secs=300):
    """Refresh an expired/near-expiry go-keyring OAuth access_token locally before Keychain write."""
    if not token_str or not token_str.startswith('go-keyring-base64:'):
        return token_str, False
    try:
        import datetime
        raw_b64 = token_str.split('go-keyring-base64:', 1)[1]
        data = json.loads(base64.b64decode(raw_b64).decode('utf-8'))
        t_obj = data.get('token')
        if not isinstance(t_obj, dict):
            return token_str, False
        rf = t_obj.get('refresh_token')
        if not rf:
            return token_str, False

        needs_refresh = True
        expiry_str = t_obj.get('expiry')
        if isinstance(expiry_str, str) and expiry_str:
            try:
                exp_dt = datetime.datetime.fromisoformat(expiry_str.replace('Z', '+00:00'))
                if exp_dt.tzinfo is None:
                    exp_dt = exp_dt.replace(tzinfo=datetime.timezone.utc)
                now_utc = datetime.datetime.now(datetime.timezone.utc)
                if (exp_dt - now_utc).total_seconds() > min_valid_secs:
                    needs_refresh = False
            except ValueError:
                needs_refresh = True

        if not needs_refresh:
            return token_str, False

        params = urllib.parse.urlencode({
            'client_id': OAUTH_CLIENT_ID,
            'client_secret': OAUTH_CLIENT_SECRET,
            'grant_type': 'refresh_token',
            'refresh_token': rf,
        }).encode('utf-8')
        req = urllib.request.Request('https://oauth2.googleapis.com/token', data=params)
        tok_resp = None
        for attempt in range(3):
            try:
                with urllib.request.urlopen(req, timeout=6.0, context=_SSL_CTX) as r:
                    tok_resp = json.loads(r.read().decode('utf-8'))
                break
            except (urllib.error.URLError, OSError):
                if attempt == 2:
                    return token_str, False
                time.sleep(0.25 * (attempt + 1))

        new_at = tok_resp.get('access_token') if isinstance(tok_resp, dict) else None
        if not new_at:
            return token_str, False

        expires_in = int(tok_resp.get('expires_in', 3599) or 3599)
        new_exp = (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(seconds=expires_in)).astimezone()
        t_obj['access_token'] = new_at
        t_obj['expires_in'] = expires_in
        t_obj['expiry'] = new_exp.isoformat()
        if tok_resp.get('token_type'):
            t_obj['token_type'] = tok_resp['token_type']
        if tok_resp.get('refresh_token'):
            t_obj['refresh_token'] = tok_resp['refresh_token']
        data['token'] = t_obj
        encoded = 'go-keyring-base64:' + base64.b64encode(
            json.dumps(data, separators=(',', ':')).encode('utf-8')
        ).decode('ascii')
        return encoded, True
    except Exception:
        return token_str, False

def _append_switch_log(msg):
    """Append a secret-free diagnostic line to ~/.gemini/accounts/switch_debug.log."""
    try:
        os.makedirs(ACCOUNTS_DIR, exist_ok=True)
        log_path = os.path.join(ACCOUNTS_DIR, 'switch_debug.log')
        if os.path.exists(log_path) and os.path.getsize(log_path) > 65536:
            try:
                with open(log_path, 'r', encoding='utf-8', errors='replace') as rf:
                    tail = rf.read()[-24576:]
                with open(log_path, 'w', encoding='utf-8') as wf:
                    wf.write(tail)
            except OSError:
                pass
        now = time.time()
        ts = f"{time.strftime('%Y-%m-%d %H:%M:%S', time.localtime(now))}.{int((now % 1) * 1000):03d}"
        with open(log_path, 'a', encoding='utf-8') as f:
            f.write(f"[{ts}] {msg}\n")
    except OSError:
        pass

def _should_add_powertools_debug_port():
    """Return True if the agy-powertools plugin is installed and enabled."""
    plugin_manifest = os.path.expanduser('~/.gemini/config/plugins/agy-powertools/plugin.json')
    if not os.path.exists(plugin_manifest):
        return False
    config_path = os.path.expanduser('~/.gemini/config/config.json')
    try:
        if os.path.exists(config_path):
            with open(config_path, 'r', encoding='utf-8') as f:
                cfg = json.load(f)
            pt_cfg = (cfg.get('plugins') or {}).get('agy-powertools')
            if isinstance(pt_cfg, dict) and pt_cfg.get('enabled') is False:
                return False
    except (OSError, ValueError, TypeError):
        pass
    settings_path = os.path.expanduser('~/.gemini/antigravity/plugin_data/agy-powertools/settings.json')
    try:
        if os.path.exists(settings_path):
            with open(settings_path, 'r', encoding='utf-8') as f:
                st = json.load(f)
            if isinstance(st, dict) and st.get('enabled') is False:
                return False
    except (OSError, ValueError, TypeError):
        pass
    return True

def _capture_antigravity_launch_args(app_path):
    """Capture extra CLI flags (e.g. --remote-debugging-port=0) from running Antigravity."""
    args = []
    if IS_MACOS:
        prefixes = [
            f"{app_path}/Contents/MacOS/Antigravity",
            "/Applications/Antigravity IDE.app/Contents/MacOS/Antigravity",
        ]
        code, out, _ = run_cmd(['ps', '-eo', 'pid=,args='])
        if code == 0 and out:
            for line in out.splitlines():
                parts = line.strip().split(None, 1)
                if len(parts) != 2 or not parts[0].isdigit():
                    continue
                cmd_str = parts[1].strip()
                matched_prefix = None
                for p in prefixes:
                    if cmd_str == p or (cmd_str.startswith(p) and cmd_str[len(p):len(p) + 1].isspace()):
                        matched_prefix = p
                        break
                if matched_prefix is not None:
                    tail = cmd_str[len(matched_prefix):].strip()
                    if tail:
                        keep_next = False
                        for token in tail.split():
                            if token.startswith('-psn_'):
                                keep_next = False
                                continue
                            if token.startswith('-'):
                                args.append(token)
                                keep_next = ('=' not in token and token in (
                                    '--remote-debugging-port', '--proxy-server', '--proxy-bypass-list'
                                ))
                            elif keep_next:
                                args.append(token)
                                keep_next = False
                    break

    has_debug_port = any(
        a == '--remote-debugging-port' or a.startswith('--remote-debugging-port=')
        for a in args
    )
    if not has_debug_port and _should_add_powertools_debug_port():
        args.append('--remote-debugging-port=0')
    return args

def _sync_antigravity_onboarding_email(email):
    """Sync agy.onboarding.lastLoginUsername in app_storage.json while Antigravity is stopped."""
    if not email or '@' not in email:
        return
    if IS_MACOS:
        storage_path = os.path.expanduser('~/Library/Application Support/Antigravity/app_storage.json')
    elif IS_LINUX:
        storage_path = os.path.expanduser('~/.config/Antigravity/app_storage.json')
    elif IS_WINDOWS:
        roam_app = os.environ.get('APPDATA') or os.path.expanduser('~\\AppData\\Roaming')
        storage_path = os.path.join(roam_app, 'Antigravity', 'app_storage.json')
    else:
        return
    try:
        if not os.path.exists(storage_path) or os.path.islink(storage_path):
            return
        with open(storage_path, 'r', encoding='utf-8') as f:
            data = json.load(f)
        if not isinstance(data, dict) or data.get('agy.onboarding.lastLoginUsername') == email:
            return
        data['agy.onboarding.lastLoginUsername'] = email
        parent = os.path.dirname(storage_path)
        fd, tmp_path = tempfile.mkstemp(prefix='.app_storage.', suffix='.tmp', dir=parent)
        try:
            with os.fdopen(fd, 'w', encoding='utf-8') as tf:
                json.dump(data, tf, indent=2, ensure_ascii=False)
            os.replace(tmp_path, storage_path)
        except Exception:
            try:
                os.unlink(tmp_path)
            except OSError:
                pass
            raise
        _append_switch_log(f"synced app_storage.json lastLoginUsername={email}")
    except (OSError, ValueError, TypeError):
        pass

def _quit_antigravity_macos(app_path):
    """Quit all running Antigravity processes cleanly before touching credentials."""
    import signal
    main_prefixes = [
        f"{app_path}/Contents/MacOS/Antigravity",
        "/Applications/Antigravity IDE.app/Contents/MacOS/",
    ]
    all_prefixes = [
        f"{app_path}/Contents/MacOS/Antigravity",
        f"{app_path}/Contents/Frameworks/Antigravity Helper",
        f"{app_path}/Contents/Resources/bin/language_server",
        "/Applications/Antigravity IDE.app/Contents/MacOS/",
    ]

    main_pids = _macos_pids_matching(main_prefixes)
    _append_switch_log(f"quit start: main_pids={main_pids}")
    if main_pids:
        # Signal ONLY the main Electron process with SIGTERM first (avoids macOS TCC prompts
        # and triggers Electron's clean before-quit teardown for Helpers + language_server).
        _macos_signal_pids(main_pids, signal.SIGTERM)
        _wait_for_exit(lambda: bool(_macos_pids_matching(main_prefixes)), 7.0)

    rem = _macos_pids_matching(all_prefixes)
    if rem:
        _append_switch_log(f"sending SIGTERM to remaining pids={rem}")
        _macos_signal_pids(rem, signal.SIGTERM)
        _wait_for_exit(lambda: bool(_macos_pids_matching(all_prefixes)), 3.0)

    rem = _macos_pids_matching(all_prefixes)
    if rem:
        _append_switch_log(f"sending SIGKILL to stragglers={rem}")
        _macos_signal_pids(rem, signal.SIGKILL)
        _wait_for_exit(lambda: bool(_macos_pids_matching(all_prefixes)), 2.0)

    # Wait briefly for SingletonLock & LaunchServices state to finish clearing
    singleton_lock = os.path.expanduser('~/Library/Application Support/Antigravity/SingletonLock')
    _wait_for_exit(lambda: os.path.lexists(singleton_lock), 2.5, interval=0.06)
    if main_pids or rem:
        time.sleep(0.18)
    _append_switch_log(f"quit done: remaining={_macos_pids_matching(all_prefixes)} lock_exists={os.path.lexists(singleton_lock)}")

def _launch_antigravity_macos(app_path, launch_args=None):
    """Launch Antigravity preserving flags (such as --remote-debugging-port=0 for Powertools)."""
    main_prefixes = [
        f"{app_path}/Contents/MacOS/Antigravity",
        "/Applications/Antigravity IDE.app/Contents/MacOS/",
    ]
    launch_args = list(launch_args or [])
    cmd = ['open', '-a', app_path]
    if launch_args:
        cmd += ['--args', *launch_args]
    _append_switch_log(f"launching {app_path} args={launch_args}")
    run_cmd(cmd)
    deadline = time.monotonic() + 1.2
    while time.monotonic() < deadline:
        if _macos_pids_matching(main_prefixes):
            _append_switch_log("launch confirmed")
            return
        time.sleep(0.1)
    _append_switch_log("initial launch not detected, retrying open -a")
    run_cmd(cmd)

def _quit_antigravity_windows():
    """Gracefully close Antigravity.exe and language_server on Windows before mutating credentials."""
    run_cmd(['taskkill', '/IM', 'Antigravity.exe'])
    deadline = time.monotonic() + 3.5
    while time.monotonic() < deadline:
        code, out, _ = run_cmd(['tasklist', '/FI', 'IMAGENAME eq Antigravity.exe', '/NH'])
        if code != 0 or 'Antigravity.exe' not in out:
            break
        time.sleep(0.1)
    run_cmd(['taskkill', '/F', '/IM', 'Antigravity.exe'])
    run_cmd(['taskkill', '/F', '/IM', 'language_server.exe'])
    run_cmd(['taskkill', '/F', '/IM', 'language_server_windows_x64.exe'])
    time.sleep(0.3)

def _launch_antigravity_windows(app_path, launch_args=None):
    launch_args = list(launch_args or [])
    if not any(a == '--remote-debugging-port' or a.startswith('--remote-debugging-port=') for a in launch_args):
        if _should_add_powertools_debug_port():
            launch_args.append('--remote-debugging-port=0')
    if app_path and os.path.isfile(app_path):
        flags = getattr(subprocess, 'DETACHED_PROCESS', 0x00000008) | getattr(subprocess, 'CREATE_NEW_PROCESS_GROUP', 0x00000200)
        try:
            subprocess.Popen(
                [app_path, *launch_args],
                cwd=os.path.dirname(app_path),
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                creationflags=flags,
            )
        except OSError:
            pass

def restart_antigravity():
    """Gracefully quit Antigravity so locks/helpers clear, then relaunch reliably."""
    if IS_MACOS:
        app_path = get_antigravity_app_path()
        launch_args = _capture_antigravity_launch_args(app_path)
        _quit_antigravity_macos(app_path)
        _launch_antigravity_macos(app_path, launch_args=launch_args)
    elif IS_WINDOWS:
        app_path = get_antigravity_app_path()
        launch_args = ['--remote-debugging-port=0'] if _should_add_powertools_debug_port() else []
        _quit_antigravity_windows()
        _launch_antigravity_windows(app_path, launch_args=launch_args)
    elif IS_LINUX:
        extra_args = ['--remote-debugging-port=0'] if _should_add_powertools_debug_port() else []
        run_cmd(['pkill', '-9', '-f', "language_server"])
        run_cmd(['pkill', '-9', '-x', "antigravity"])
        run_cmd(['pkill', '-9', '-x', "antigravity-ide"])
        run_cmd(['pkill', '-9', '-f', "/opt/antigravity"])
        run_cmd(['pkill', '-9', '-f', "/opt/Antigravity"])
        time.sleep(1)
        app_path = get_antigravity_app_path()
        if not extra_args and shutil.which('gtk-launch'):
            run_cmd(['gtk-launch', 'antigravity'])
        else:
            try:
                subprocess.Popen([app_path, *extra_args], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, start_new_session=True)
            except Exception:
                pass

def switch_to_account(account_key, *, auto_guard=None):
    """Switch active Antigravity account in credential store and restart app."""
    os.makedirs(ACCOUNTS_DIR, exist_ok=True)
    lock_file = None
    if not IS_WINDOWS:
        try:
            import fcntl
            lock_file = open(os.path.join(ACCOUNTS_DIR, 'switch.lock'), 'w')
            fcntl.flock(lock_file.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            if lock_file:
                lock_file.close()
            notify("正在切换账号中，请勿重复点击", sound=False)
            return False

    try:
        manifest = load_manifest()
        if account_key not in manifest:
            ui_alert("错误", f"已保存列表中找不到账号 '{account_key}'。", is_critical=True)
            return False

        token_file = manifest[account_key].get('token_file')
        if not token_file or not os.path.exists(token_file):
            ui_alert("错误", f"账号 '{account_key}' 的凭据文件缺失。", is_critical=True)
            return False

        with open(token_file, 'r') as f:
            token = f.read().strip()

        if auto_guard and (not token or not auto_guard(token)):
            return False
        notify(f"正在切换到 {account_key}，请稍候...", sound=False)
        _append_switch_log(f"=== switch_to_account target={account_key} ===")

        # Overlap outgoing fast HTTP snapshot (never slow CLI!) and target token pre-refresh
        # with Antigravity shutdown so clicking an account starts closing Antigravity immediately.
        macos_app_path = get_antigravity_app_path() if IS_MACOS else None
        win_app_path = get_antigravity_app_path() if IS_WINDOWS else None
        macos_launch_args = []
        with ThreadPoolExecutor(max_workers=2) as pool:
            snapshot_future = pool.submit(
                snapshot_active_account, allow_cli=False, max_age_secs=600, http_timeout=1.2
            )
            refresh_future = pool.submit(refresh_token_payload_if_needed, token)

            if IS_MACOS:
                macos_launch_args = _capture_antigravity_launch_args(macos_app_path)
                _append_switch_log(f"captured launch_args={macos_launch_args}")
                if auto_guard:
                    if not auto_guard(token) or not auto_quit(macos_app_path):
                        return False
                else:
                    _quit_antigravity_macos(macos_app_path)
            elif IS_WINDOWS:
                _quit_antigravity_windows()

            try:
                snapshot_future.result(timeout=1.5)
            except Exception:
                pass
            try:
                fresh_token, refreshed = refresh_future.result(timeout=5.0)
            except Exception:
                fresh_token, refreshed = token, False

        if auto_guard and not auto_guard(token, stopped=True):
            _launch_antigravity_macos(macos_app_path, launch_args=macos_launch_args)
            return False

        # Sync the outgoing account's latest Keychain token back to its local .token file
        curr_tok = get_current_keychain_token()
        if curr_tok:
            for k, v in manifest.items():
                tf = v.get('token_file')
                if tf and os.path.exists(tf):
                    try:
                        saved = open(tf).read().strip()
                        if tokens_same_account(curr_tok, saved, v.get('email') or k) and curr_tok != saved:
                            with open(tf, 'w') as sf:
                                sf.write(curr_tok)
                            _append_switch_log(f"synced outgoing token for {k}")
                            break
                    except OSError:
                        pass

        # Apply pre-refreshed target access_token if refreshed
        if refreshed:
            token = fresh_token
            _append_switch_log(f"pre-refreshed target token for {account_key}")
            try:
                with open(token_file, 'w') as tf_out:
                    tf_out.write(token)
            except OSError:
                pass

        # Write to OS credential store while Antigravity is fully stopped
        ok, err = set_keychain_token(token)
        if not ok:
            if auto_guard:
                _launch_antigravity_macos(macos_app_path, launch_args=macos_launch_args)
                return False
            _append_switch_log(f"set_keychain_token failed: {err}")
            ui_alert("错误", f"更新系统钥匙串失败：{err}", is_critical=True)
            return False
        _append_switch_log("set_keychain_token OK")

        target_email = manifest[account_key].get('email') or account_key
        _sync_antigravity_onboarding_email(target_email)

        # Launch Antigravity with the swapped credentials and preserved launch flags
        if IS_MACOS:
            _launch_antigravity_macos(macos_app_path, launch_args=macos_launch_args)
        elif IS_WINDOWS:
            _launch_antigravity_windows(win_app_path)
        else:
            restart_antigravity()

        play_sound("Hero")
        notify(f"已切换到 {account_key}！", sound=False)
        print(f"✓ 已成功切换到：{account_key}")
        return True
    finally:
        if lock_file:
            try:
                import fcntl
                fcntl.flock(lock_file.fileno(), fcntl.LOCK_UN)
            except OSError:
                pass
            lock_file.close()

def add_account_wizard():
    """Interactive guided wizard to log in and automatically save a new Gmail account."""
    curr = get_current_keychain_token()
    manifest = load_manifest()
    
    # 1. Protect unsaved active account
    if curr:
        is_saved = any(
            v.get('token_file') and os.path.exists(v['token_file']) and open(v['token_file']).read().strip() == curr
            for v in manifest.values()
        )
        if not is_saved:
            ans = ui_confirm(
                "保存当前登录账号",
                "⚠️ 你当前正在使用的账号尚未保存。\n\n在切换登录新账号之前，是否先保存当前账号？",
                buttons=["先保存当前账号", "跳过并退出登录", "取消"],
                default_idx=1,
                icon="caution"
            )
            if ans == "取消" or not ans:
                return
            if ans == "先保存当前账号":
                if not save_current_account():
                    return

    # 2. Confirm logout & launch login
    step1 = ui_confirm(
        "添加新账号向导",
        "🧙‍♂️ 添加新账号向导\n\n第 1 步：Antigravity 将以登录模式重启。\n第 2 步：在 Antigravity 中登录你的新 Google 账号。\n第 3 步：向导会自动捕获并保存该新账号！",
        buttons=["取消", "开始登录"],
        default_idx=2,
        icon="note"
    )
    if step1 != "开始登录":
        return

    snapshot_active_account()

    # Remove current token from keyring
    delete_keychain_token()
    restart_antigravity()
    play_sound("Blow")

    # 3. Wait for user to complete login in Antigravity
    while True:
        step2 = ui_confirm(
            "等待登录",
            "⏳ 等待登录中...\n\n请在 Antigravity 中完成新 Google 账号的登录。\n\n登录完成后，点击下方“我已完成登录”：",
            buttons=["取消", "我已完成登录"],
            default_idx=2,
            icon="note"
        )
        if step2 != "我已完成登录":
            return

        new_tok = get_current_keychain_token()
        if new_tok and new_tok != curr:
            email = extract_email_from_token(new_tok)
            def_label = email if email else f"账号 {len(manifest) + 1}"
            label = ui_input("保存账号", "🎉 已检测到登录！\n\n请输入该账号的备注名称：", default_val=def_label)
            label = label.strip() if label else def_label
            save_current_account(custom_label=label)
            play_sound("Hero")
            ui_alert("成功", f"✅ 账号 '{label}' 已保存！\n\n现在可以一键切换多个账号了。")
            return
        elif new_tok and new_tok == curr:
            retry = ui_confirm(
                "检测到相同账号",
                "⚠️ 检测到登录的是同一个账号。\n\n请在 Antigravity 中使用另一个 Google 账号登录。",
                buttons=["取消", "重试"],
                default_idx=2,
                icon="caution"
            )
            if retry != "重试":
                return
        else:
            retry = ui_confirm(
                "未检测到登录",
                "⚠️ 尚未检测到 Antigravity 的登录状态。\n\n请确认你已在 Antigravity 窗口中完成 Google 账号登录。",
                buttons=["取消", "重试"],
                default_idx=2,
                icon="caution"
            )
            if retry != "重试":
                return

def logout_and_add_account():
    """Launch add account wizard."""
    add_account_wizard()

def main_menu():
    """Interactive GUI dialog picker."""
    manifest = load_manifest()
    curr_token = get_current_keychain_token()
    
    # Quick live usage fetch for active account
    active_usage = fetch_antigravity_usage(curr_token) if curr_token else None
    active_email = active_usage.get('email') if active_usage else (extract_email_from_token(curr_token) if curr_token else None)
    
    active_key = None
    if curr_token:
        for k, v in manifest.items():
            tf = v.get('token_file')
            if tf and os.path.exists(tf):
                try:
                    if open(tf).read().strip() == curr_token:
                        active_key = k
                        break
                except Exception:
                    pass

    items = []
    for k in sorted(manifest.keys()):
        if k == active_key:
            items.append(f"🟢 [当前使用] {k}")
        else:
            items.append(f"⚡️ 切换到：{k}")
        
    items.append("─────────────────────────────")
    curr_display = active_email or (active_key if active_key else "当前已登录") if curr_token else "未登录"
    
    usage_info_line = ""
    if active_usage:
        sess = active_usage.get('session', {})
        u_pct = sess.get('used_pct', 0.0)
        r_in = sess.get('resets_in', 'N/A')
        usage_info_line = f" • ⚡️ 已用 {u_pct}%"
        if r_in != 'N/A':
            usage_info_line += f"（重置：{r_in}）"
            
    items.append("📊 查看额度与限额面板")
    items.append(f"💾 保存当前账号（{curr_display}）")
    items.append("➕ 添加新账号（引导向导）")
    if manifest:
        items.append("🗑 移除已保存的账号")
    items.append("─────────────────────────────")
    items.append("⭐ 关于与 GitHub 仓库")
        
    arch_info = get_arch_label()
    prompt = f"🚀 Antigravity 账号切换器\n{arch_info}\n🟢 当前账号：{curr_display}{usage_info_line}\n\n请选择操作："
    
    choice = ui_choose_from_list(prompt, items, title="Antigravity 账号切换器")
    if not choice or "──────" in choice:
        return

    if choice.startswith("⚡️ 切换到："):
        acc = choice.replace("⚡️ 切换到：", "").strip()
        switch_to_account(acc)
    elif choice.startswith("🟢 [当前使用] "):
        play_sound("Tink")
        ui_alert("当前账号", "该账号已经是当前正在使用的账号！")
    elif choice == "📊 查看额度与限额面板":
        open_claude_usage_window(active_key)
    elif choice.startswith("💾 保存当前账号"):
        save_current_account()
    elif choice.startswith("➕ 添加新账号"):
        logout_and_add_account()
    elif choice.startswith("⭐ 关于"):
        show_about()
    elif choice.startswith("🗑 移除已保存的账号"):
        del_items = list(manifest.keys())
        del_choice = ui_choose_from_list("请选择要从切换器中移除的账号：", del_items, title="移除账号")
        if del_choice and del_choice in manifest:
            tf = manifest[del_choice].get('token_file')
            if tf and os.path.exists(tf):
                try:
                    os.remove(tf)
                except Exception:
                    pass
            del manifest[del_choice]
            save_manifest(manifest)
            play_sound("Submarine")
            notify(f"已移除账号 {del_choice}", sound=False)

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=f"Antigravity Account Switcher by {AUTHOR_NAME}")
    parser.add_argument('-u', '--usage', action='store_true', help="Display Antigravity usage in Claude Code CLI style")
    parser.add_argument('--usage-gui', action='store_true', help="Open interactive Claude-style desktop usage dashboard")
    parser.add_argument('--usage-html', action='store_true', help="Generate usage dashboard HTML without opening a browser")
    parser.add_argument('--resume-history',action='store_true',help="List recent and historical quota stops")
    parser.add_argument('--resume-stopped',nargs=2,metavar=('ID','TIME'),help="Resume a selected historical stop")
    parser.add_argument('--auto-check', action='store_true', help="Check enabled automatic switching on menu bar timer")
    parser.add_argument('--usage-json', action='store_true', help="Print saved account quotas as JSON")
    parser.add_argument('--set-low-risk', choices=('on', 'off', 'true', 'false'),
                        help="Set low-risk mode for quota queries")
    parser.add_argument('--set-auto-refresh', choices=('on', 'off', 'true', 'false'),
                        help="Set 1-minute automatic active-account refresh")
    parser.add_argument('--force', action='store_true', help="Bypass local cache when fetching usage")
    parser.add_argument('--all', action='store_true', help="Query all saved accounts even when low-risk mode is enabled")
    parser.add_argument('--active-only', action='store_true', help="Query only the currently active account")
    parser.add_argument('--list', action='store_true', help="List saved accounts")
    parser.add_argument('--switch', type=str, help="Switch to specific account")
    parser.add_argument('--save', nargs='?', const='', help="Save current account with optional name")
    parser.add_argument('--wizard', '--add', action='store_true', dest='wizard', help="Run interactive guided wizard to add a new account")
    parser.add_argument('--logout', action='store_true', help="Log out from current account")
    parser.add_argument('--github', action='store_true', help="Open GitHub project page")
    parser.add_argument('--about', action='store_true', help="Display creator & project info")
    parser.add_argument('--get-token', action='store_true', help="Print currently active token to stdout")
    args = parser.parse_args()

    if args.resume_history or args.resume_stopped:
        import task_resume
        if args.resume_history:
            print(json.dumps(task_resume.history_rows(),ensure_ascii=False))
        else:
            cid,stamp=args.resume_stopped
            with redirect_stdout(sys.stderr):
                result=task_resume.manual_resume(sys.modules[__name__],cid,float(stamp))
            print(result)
    elif args.set_low_risk is not None or args.set_auto_refresh is not None:
        settings = load_settings()
        if args.set_low_risk is not None:
            settings['low_risk_mode'] = args.set_low_risk in ('on', 'true')
        if args.set_auto_refresh is not None:
            settings['auto_refresh'] = args.set_auto_refresh in ('on', 'true')
        save_settings(settings)
    elif args.usage_json:
        print_usage_json(force_refresh=args.force, query_all=args.all, active_only=args.active_only, auto=args.auto_check)
    elif args.get_token:
        curr = get_current_keychain_token()
        if curr:
            print(curr)
            sys.exit(0)
        sys.exit(1)
    elif args.usage:
        curr = get_current_keychain_token()
        if not curr:
            print("\n❌ No active Antigravity session found in credential store. Please sign in first.\n")
            sys.exit(1)
        key, tasks = find_usage_accounts(load_manifest(), curr, low_risk=True)
        email = tasks[key][1]
        usage = fetch_active_usage_via_cli(known_email=email) or fetch_antigravity_usage(curr, known_email=email)
        print_claude_cli_usage(usage)
    elif args.usage_html:
        open_claude_usage_window(force_refresh=args.force, open_browser=False)
    elif args.usage_gui:
        open_claude_usage_window(force_refresh=args.force)
    elif args.list:
        m = load_manifest()
        curr = get_current_keychain_token()
        print(f"\n🚀 Antigravity Accounts [{get_arch_label()}]")
        print(f"👨‍💻 Created by Rick Sanchez ({GITHUB_REPO_URL})\n")
        for k, v in m.items():
            active = ""
            tf = v.get('token_file')
            if curr and tf and os.path.exists(tf) and open(tf).read().strip() == curr:
                active = " [ACTIVE]"
            print(f" • {k}{active} (Saved: {v.get('saved_at', 'N/A')})")
        print()
    elif args.switch:
        switch_to_account(args.switch)
    elif args.save is not None:
        save_current_account(args.save if args.save else None)
    elif args.wizard:
        add_account_wizard()
    elif args.logout:
        logout_and_add_account()
    elif args.github:
        open_github()
    elif args.about:
        show_about()
    else:
        main_menu()
