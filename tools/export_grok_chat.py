"""Refresh the project handoff from this comparison chat's visible messages."""
import json
from datetime import datetime

from grok_chat import ROOT, conversation_path, visible_message

OUT = ROOT / "协作" / "Grokbot" / "会话记录.md"


def main():
    rows = []
    with conversation_path().open(encoding="utf-8") as stream:
        for line in stream:
            try:
                event = json.loads(line)
            except json.JSONDecodeError:
                if not line.endswith("\n"):
                    break
                raise
            message = visible_message(event)
            if message:
                stamp = datetime.fromisoformat(message["time"].replace("Z", "+00:00")).astimezone()
                rows.append(f"## {stamp:%Y-%m-%d %H:%M} · {message['speaker']}\n\n{message['text']}\n")
    if not rows:
        raise RuntimeError("未找到这个会话的可见消息。")
    OUT.parent.mkdir(parents=True, exist_ok=True)
    fresh = OUT.with_suffix(".tmp")
    fresh.write_text("# 同屏比价开发会话\n\n" + "\n".join(rows), encoding="utf-8")
    fresh.replace(OUT)
    print(f"{len(rows)} messages")


if __name__ == "__main__":
    main()
