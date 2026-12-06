"""GitHub and Anthropic API helpers shared by the Steel AI mentor workflows."""
import json
import os
import re
import time
from urllib.error import HTTPError, URLError
from urllib.parse import quote
from urllib.request import Request, urlopen

MODEL = "claude-sonnet-5-5"
# Room for one complete reply. The word limit in CLAUDE.md keeps answers well under this,
# so the cap only matters if something goes wrong, and then the answer is trimmed cleanly.
MAX_TOKENS = 1500
RETRY_STATUS = {429, 500, 502, 503, 504, 529}
CUT_NOTE = "\n\n_I stopped here to keep this comment short. Reply `@claude continue` for the rest._"


class AnswerError(Exception):
    """Claude could not produce an answer. The message is safe to show in a public comment."""


def request(url, headers, payload=None, timeout=60):
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    with urlopen(Request(url, headers=headers, data=data), timeout=timeout) as response:
        return json.load(response)


def has_write_access(base, actor, github):
    permission = request(base + "/collaborators/" + quote(actor, safe="") + "/permission", github)
    return permission.get("permission") in {"write", "maintain", "admin"}


def trim_to_complete(text):
    """Cut a reply that hit the token cap back to its last complete paragraph or sentence."""
    text = text.rstrip()
    # Drop an unclosed code block rather than leave broken formatting.
    if text.count("```") % 2:
        text = text[:text.rfind("```")].rstrip()
    paragraph = text.rfind("\n\n")
    if paragraph > len(text) * 0.6:
        return text[:paragraph].rstrip()
    ends = [m.end() for m in re.finditer(r"[.!?)](?=\s|$)", text)]
    if ends and ends[-1] > len(text) * 0.5:
        return text[:ends[-1]].rstrip()
    if paragraph > 0:
        return text[:paragraph].rstrip()
    if ends:
        return text[:ends[-1]].rstrip()
    return text


def _call(payload):
    headers = {"x-api-key": os.environ["ANTHROPIC_API_KEY"], "anthropic-version": "2023-06-01",
               "Content-Type": "application/json"}
    delays = [5, 15]
    while True:
        try:
            return request("https://api.anthropic.com/v1/messages", headers, payload)
        except HTTPError as exc:
            try:
                detail = json.loads(exc.read()).get("error", {}).get("message", "")
            except (TypeError, ValueError, AttributeError):
                detail = ""
            if exc.code in RETRY_STATUS and delays:
                wait = delays.pop(0)
                retry_after = exc.headers.get("retry-after") if exc.headers else None
                if retry_after and retry_after.isdigit():
                    wait = min(int(retry_after), 20)
                print(f"Anthropic returned HTTP {exc.code}; retrying in {wait}s.")
                time.sleep(wait)
                continue
            print(f"Anthropic returned HTTP {exc.code}: {detail[:300]}")
            raise AnswerError(f"HTTP {exc.code}", exc.code, detail) from exc
        except (URLError, TimeoutError) as exc:
            if delays:
                wait = delays.pop(0)
                print(f"Network problem reaching Anthropic ({exc}); retrying in {wait}s.")
                time.sleep(wait)
                continue
            raise AnswerError("network") from exc


def ask_claude(instructions, context, max_tokens=MAX_TOKENS):
    payload = {"model": MODEL, "max_tokens": max_tokens, "system": instructions,
               # Without this, the model thinks before answering and the thinking uses up
               # max_tokens: that cut replies off mid-sentence and sometimes left no text at all.
               "thinking": {"type": "between_tools"},
               "output_config": {"effort": "low"},
               "messages": [{"role": "user", "content": json.dumps(context, ensure_ascii=False)}]}
    try:
        response = _call(payload)
    except AnswerError as exc:
        # If the API ever rejects the thinking or effort settings, answer without them.
        if len(exc.args) > 1 and exc.args[1] == 400 and re.search(r"thinking|effort|output_config", exc.args[2] or "", re.I):
            for key in ("thinking", "output_config"):
                payload.pop(key)
            response = _call(payload)
        else:
            raise
    stop = response.get("stop_reason")
    usage = response.get("usage", {})
    print(f"stop_reason={stop} input_tokens={usage.get('input_tokens')} output_tokens={usage.get('output_tokens')}")
    if stop == "refusal":
        return "I can't help with that one here. Try asking it a different way, or ask your mentor."
    answer = "\n\n".join(p["text"] for p in response.get("content", [])
                         if p.get("type") == "text" and p.get("text", "").strip())
    if not answer.strip():
        raise AnswerError("empty")
    if stop == "max_tokens":
        answer = trim_to_complete(answer) + CUT_NOTE
    return answer
