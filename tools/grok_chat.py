"""Grok Bot's local bridge to the TwinShop Codex conversation."""
import argparse
import collections
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
THREAD = "01a2463f-ff26-70e1-bbc8-8a9b04c2928e"
LOG = f"rollout-2026-12-05T20-48-48-{THREAD}.jsonl"


def user_text(text):
    text = text.strip()
    if text.startswith("<send_user_message_question_reply>"):
        body = text.partition(">")[2].partition("</send_user_message_question_reply>")[0]
        try:
            return "\n".join(f"{r.get('question', '')}\n用户回答　{r['answer']}" for r in json.loads(body))
        except (ValueError, KeyError, TypeError):
            return ""
    if text.startswith(("<", "# AGENTS.md instructions")):
        return ""
    if "# Files mentioned by the user:" in text:
        return text.partition("## My request:")[2].strip() or "用户提供了项目评审文件。"
    return text


def clean(text):
    text = re.sub(r"<oai-mem-citation>.*?</oai-mem-citation>|<image\b[^>]*>.*?</image>", "", text, flags=re.S)
    text = re.sub(r"(?i)(?:(?:https?|socks[45]?h?|grokbot)://)[^\s<>）】]+", "〔链接已省略〕", text)
    text = re.sub(r"(?i)\b(?:authorization|cookie|set-cookie|api[_ -]?key|access[_ -]?token|refresh[_ -]?token|password|密码)\s*[:=：]\s*[^\n]+",
                  "〔凭据字段已隐藏〕", text)
    text = re.sub(r"(?i)\b(?:bearer\s+[A-Za-z0-9._~+/-]+=*|sk-[a-z0-9_-]{12,})", "〔凭据已隐藏〕", text)
    text = re.sub(r"(?i)[\w.+-]+@[\w.-]+\.[a-z]{2,}", "〔邮箱已隐藏〕", text)
    text = re.sub(r"(?<!\d)(?:\+?86[- ]?)?1[3-9](?:[- ]?\d){9}(?!\d)", "〔手机号已隐藏〕", text)
    text = re.sub(r"(?<!\d)(?:\d{1,3}\.){3}\d{1,3}(?::\d+)?", "〔出口地址已隐藏〕", text)
    text = re.sub(r"(?<![A-Za-z\d])(?:\d{4,8})(?![A-Za-z\d])",
                  lambda m: m[0] if m[0] == "1688" else "〔数字已隐藏〕", text)
    return text.strip()


def conversation_path():
    directory = Path.home() / ".codex"
    source = directory / "sessions" / "2026" / "12" / "05" / LOG
    if not source.is_file():
        source = directory / "archived_sessions" / LOG
    return source


def visible_message(event):
    if event.get("type") != "response_item":
        return None
    message = event.get("payload", {})
    if message.get("type") != "message":
        return None
    role = message.get("role")
    if role == "assistant" and message.get("phase") in {"commentary", "final_answer"}:
        kind, speaker = "output_text", "Codex"
    elif role == "user":
        kind, speaker = "input_text", "用户"
    else:
        return None
    text = "\n".join(b.get("text", "") for b in message.get("content", []) if b.get("type") == kind)
    body = clean(user_text(text) if role == "user" else text)
    if not body:
        return None
    return {"speaker": speaker, "time": event["timestamp"], "text": body}


def read_messages(after=None, limit=12, timeout=0):
    """Byte cursors point to complete records, including records skipped as private."""
    if not 1 <= limit <= 200 or not 0 <= timeout <= 300:
        raise ValueError("limit 须在 1–200 内，等待时间须在 0–300 秒内。")
    deadline = time.monotonic() + timeout
    rows = collections.deque(maxlen=limit)
    with conversation_path().open("rb") as stream:
        meta = json.loads(stream.readline())
        if meta.get("type") != "session_meta" or meta.get("payload", {}).get("id") != THREAD:
            raise ValueError("会话标识与项目不相符。")
        if after is not None:
            if after < 0 or after > os.fstat(stream.fileno()).st_size:
                raise ValueError("游标已失效，请重新运行 read。")
            if after:
                stream.seek(after - 1)
                if stream.read(1) != b"\n":
                    raise ValueError("游标没有指向消息边界。")
            else:
                stream.seek(0)
        while True:
            cursor = stream.tell()
            line = stream.readline()
            if line.endswith(b"\n"):
                msg = visible_message(json.loads(line))
                if msg:
                    rows.append(msg)
                    if after is not None and len(rows) == limit:
                        cursor = stream.tell()
                        break
                continue
            stream.seek(cursor)
            if rows or time.monotonic() >= deadline:
                break
            time.sleep(min(0.5, max(0, deadline - time.monotonic())))
    return {"thread": THREAD, "cursor": cursor, "messages": list(rows)}


def codex_cli():
    def candidates():
        yield os.getenv("CODEX_APP_RUNTIME_CLI_PATH")
        yield shutil.which("codex.exe" if os.name == "nt" else "codex")
        if os.name == "nt":
            # Grok Bot normally runs independently of the Codex shell and its PATH.
            package = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
                "[Console]::OutputEncoding=[Text.Encoding]::UTF8; "
                "(Get-AppxPackage -Name OpenAI.Codex | Select-Object -First 1).InstallLocation"],
                capture_output=True, timeout=12)
            folder = package.stdout.decode("utf-8-sig", "replace").strip()
            if package.returncode == 0 and folder:
                yield str(Path(folder) / "app" / "resources" / "codex.exe")
    for candidate in candidates():
        if candidate and Path(candidate).is_file():
            usage = subprocess.run([candidate, "queue", "--help"], capture_output=True, timeout=12)
            if usage.returncode == 0 and b"--thread" in usage.stdout and b"--message" in usage.stdout:
                return candidate
    raise RuntimeError("请将 CODEX_APP_RUNTIME_CLI_PATH 指向支持 queue 的 Codex 桌面版 codex.exe。")


def post(message, test=False):
    message = message.strip()
    if not message or len(message) > 6000 or "\0" in message:
        raise ValueError("消息须为 1–6000 个字符。")
    prefix = "【接入脚本自检】" if test else "【Grokbot】"
    receipt = "gb-" + secrets.token_hex(8)
    executable = codex_cli()
    service_note = ""
    if os.name == "nt":
        import ctypes
        # Windows refuses to host a shared daemon in an elevated session.
        if not ctypes.windll.shell32.IsUserAnAdmin():
            try:
                service = subprocess.run([executable, "app-server", "daemon", "start"], capture_output=True, timeout=12)
                if service.returncode:
                    service_note = "本地会话服务未启动。"
            except subprocess.TimeoutExpired:
                service_note = "本地会话服务启动超时。"
    command = [executable, "queue", "--thread", THREAD, "--message", f"{prefix} [{receipt}]\n{message}", "--resume"]
    # Submit only once. A timeout or a failed wake-up can follow a successful enqueue.
    result = subprocess.run(command, cwd=ROOT, capture_output=True, timeout=30)
    diagnostic = (result.stdout + result.stderr).decode("utf-8", "replace").strip()
    if result.returncode:
        raise RuntimeError(diagnostic or f"Codex queue 退出码 {result.returncode}")
    return {"thread": THREAD, "status": "queued", "receipt": receipt,
            "wake_warning": "could not resume" in diagnostic.lower(), "service_note": service_note, "cli": diagnostic}


def delivery_status(receipt):
    if not re.fullmatch(r"gb-[0-9a-f]{16}", receipt):
        raise ValueError("请使用 reply 返回的 receipt。")
    with conversation_path().open("rb") as stream:
        marker = f"[{receipt}]".encode()
        for line in stream:
            if marker not in line or not line.endswith(b"\n"):
                continue
            event = json.loads(line)
            msg = event.get("payload", {})
            if event.get("type") == "response_item" and msg.get("type") == "message" and msg.get("role") == "user":
                for part in msg.get("content", []):
                    if part.get("type") == "input_text" and part.get("text","").split("\n",1)[0] in {
                        f"【Grokbot】 [{receipt}]", f"【接入脚本自检】 [{receipt}]"}:
                        return {"status":"visible_in_chat", "thread":THREAD, "receipt":receipt}
    return {"status":"not_yet_observed", "thread":THREAD, "receipt":receipt}


def instructions():
    script = Path(__file__).resolve()
    return (f'请用本机命令接入现有 Codex 会话。运行 python "{script}" read，读取本轮用户需求和 cursor。'
            f'运行 python "{script}" reply "已接入，当前需求是……" 将真实回执发回同一会话。'
            '后续用 wait --after 返回的游标取新消息，用 reply 回传开发结论。仅在有新的用户任务时继续回复。')


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def start():
    url, key = os.getenv("GROKBOT_WEBHOOK_URL"), os.getenv("GROKBOT_WEBHOOK_TOKEN")
    if url or key:
        if not url or not key:
            raise ValueError("请同时配置 Grok Bot 官方例行任务的 webhook URL 和 token。")
        parts = urllib.parse.urlsplit(url)
        if parts.scheme != "https" or not parts.hostname or parts.username or parts.password or parts.fragment:
            raise ValueError("Webhook 须使用 HTTPS。")
        data = json.dumps({"thread": THREAD, "instruction": instructions()}, ensure_ascii=False).encode()
        request = urllib.request.Request(url, data=data, headers={
            "Authorization": "Bearer " + key, "Content-Type": "application/json"})
        with urllib.request.build_opener(NoRedirect()).open(request, timeout=15) as response:
            if response.status != 200:
                raise RuntimeError(f"Webhook 返回 HTTP {response.status}。")
        return {"status": "webhook_accepted", "thread": THREAD}
    if os.name != "nt":
        raise RuntimeError("请从 Grok Bot 执行 read，或配置官方 webhook。")
    address = "grokbot://app/v1/prompt?" + urllib.parse.urlencode({"text": instructions()}, quote_via=urllib.parse.quote)
    os.startfile(address)
    return {"status": "draft_open_requested", "next": "首次从桌面发起时，请在 Grok Bot 发送接入指令。"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    actions = parser.add_subparsers(dest="action")
    for label in ("read", "wait"):
        cmd = actions.add_parser(label)
        cmd.add_argument("--after", type=int, required=label == "wait")
        cmd.add_argument("--limit", type=int, default=12)
        if label == "wait":
            cmd.add_argument("--timeout", type=int, default=30)
    reply = actions.add_parser("reply", help="发送一条 Grokbot 署名消息")
    reply.add_argument("text", nargs="?", help="省略时从标准输入读取 UTF-8")
    ack = actions.add_parser("status", help="检查回执是否已出现在同一会话记录中")
    ack.add_argument("receipt")
    actions.add_parser("start", help="唤起 Grok Bot 接入")
    actions.add_parser("self-test", help="向本会话排入一条明确标为脚本自检的消息")
    args = parser.parse_args()
    if args.action in (None, "read", "wait"):
        return read_messages(getattr(args, "after", None), getattr(args, "limit", 12), getattr(args, "timeout", 0))
    if args.action == "reply":
        return post(args.text if args.text is not None else sys.stdin.buffer.read().decode("utf-8-sig"))
    if args.action == "self-test":
        return post("同屏比价的接入脚本正在验证同一会话的消息回传。这是一次连接测试。", test=True)
    if args.action == "status":
        return delivery_status(args.receipt)
    return start()


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    try:
        print(json.dumps(main(), ensure_ascii=False))
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as exc:
        print(str(exc), file=sys.stderr)
        sys.exit(1)
