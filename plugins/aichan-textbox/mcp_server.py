#!/usr/bin/env python3
"""
AI-Chan TextBox · 零依赖标准 MCP Server (JSON-RPC 2.0 over stdio)
供 Antigravity 插件直接调用本地 AiChan.Server (Manosaba.Server) 渲染与控制接口。
"""

from __future__ import annotations

import atexit
import base64
import json
import os
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
from typing import Any
from urllib.parse import urlparse

if hasattr(sys.stdin, "reconfigure"):
    sys.stdin.reconfigure(encoding="utf-8", errors="replace")
if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

SERVER_URL = os.environ.get("AICHAN_SERVER_URL", "http://127.0.0.1:5230").rstrip("/")
VIEWER_URI = "ui://aichan-textbox/viewer.html"
VIEWER_HTML_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "assets", "viewer.html")
SERVER_EXE = os.environ.get("AICHAN_SERVER_EXE", "").strip()
AUTO_START = os.environ.get("AICHAN_AUTO_START", "1").strip().lower() not in ("0", "false", "no")
_SERVER_PROC: subprocess.Popen | None = None


def _cleanup_server_proc():
    global _SERVER_PROC
    if _SERVER_PROC is not None and _SERVER_PROC.poll() is None:
        try:
            _SERVER_PROC.terminate()
        except Exception:
            pass
        _SERVER_PROC = None


atexit.register(_cleanup_server_proc)


def _is_server_alive() -> bool:
    try:
        with urllib.request.urlopen(f"{SERVER_URL}/api/health", timeout=1.2) as r:
            return r.status == 200
    except Exception:
        return False


def _find_server_cmd() -> tuple[list[str], str] | None:
    here = os.path.realpath(os.path.dirname(os.path.abspath(__file__)))
    repo_root = os.path.abspath(os.path.join(here, "..", ".."))
    candidates = []
    if SERVER_EXE:
        candidates.append(SERVER_EXE)
    candidates.extend([
        os.path.join(repo_root, "Manosaba.Server.exe"),
        os.path.join(repo_root, "src-dotnet", "src", "Manosaba.Server", "bin", "Release", "net9.0", "win-x64", "publish", "Manosaba.Server.exe"),
        os.path.join(repo_root, "src-dotnet", "src", "Manosaba.Server", "bin", "Release", "net9.0", "Manosaba.Server.exe"),
        os.path.join(repo_root, "src-dotnet", "src", "Manosaba.Server", "bin", "Debug", "net9.0", "Manosaba.Server.exe"),
        os.path.join(repo_root, "src-dotnet", "src", "Manosaba.Server", "Manosaba.Server.csproj"),
    ])
    for p in candidates:
        if not p or not os.path.isfile(p):
            continue
        if p.lower().endswith(".csproj"):
            return (["dotnet", "run", "--project", p, "--", "--no-browser"], os.path.dirname(p))
        return ([p, "--no-browser"], os.path.dirname(p))
    return None


def _ensure_server_running() -> bool:
    global _SERVER_PROC
    if _is_server_alive():
        return True
    if not AUTO_START:
        return False
    parsed = urlparse(SERVER_URL)
    if parsed.hostname not in ("127.0.0.1", "localhost", "::1"):
        return False
    found = _find_server_cmd()
    if not found:
        return False
    cmd, cwd = found
    env = dict(os.environ)
    if parsed.port:
        env["AICHAN_SERVER_PORT"] = str(parsed.port)
    if parsed.hostname:
        env["AICHAN_SERVER_HOST"] = parsed.hostname
    flags = 0x08000000 if sys.platform == "win32" else 0  # CREATE_NO_WINDOW
    try:
        _SERVER_PROC = subprocess.Popen(
            cmd,
            cwd=cwd,
            env=env,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            creationflags=flags,
        )
    except Exception:
        return False
    for _ in range(32):
        time.sleep(0.25)
        if _is_server_alive():
            return True
    return False
OUTPUT_DIR = os.environ.get(
    "AICHAN_OUTPUT_DIR",
    os.path.join(tempfile.gettempdir(), "aichan_textbox_renders"),
)

TOOLS = [
    {
        "name": "aichan_render_textbox",
        "description": "渲染一张 Galgame 风格 AI 娘对话文本框图片并在聊天中直接内联显示（默认 JPG 959x320 q=85）。",
        "_meta": {"ui": {"resourceUri": VIEWER_URI}},
        "inputSchema": {
            "type": "object",
            "properties": {
                "text": {"type": "string", "description": "台词正文（建议 42 字以内，支持换行与 [强调] / 【强调】 高亮）"},
                "character": {"type": "string", "description": "可选角色 ID：gemini / claude / deepseek / gpt / kimi / qwen / glm / doubao"},
                "emotion": {"type": "string", "description": "可选：AI 自判情绪标签（平静/开心/喜爱/调皮/害羞/无语/生气/困惑/惊讶/悲伤），零延迟不连撞随机轮换匹配对应差分"},
                "background_number": {"type": "integer", "description": "可选背景序号（从 1 开始）"},
                "expression_index": {"type": "integer", "description": "可选表情索引（从 0 开始）"},
                "image_format": {"type": "string", "enum": ["jpeg", "webp", "png"], "description": "可选输出格式"},
                "quality": {"type": "integer", "description": "可选压缩画质 q（40~100）"},
                "max_width": {"type": "integer", "description": "可选等比输出宽度（640~2560，固定 3:1）"},
                "output_path": {"type": "string", "description": "可选自定义输出文件路径"},
            },
            "required": ["text"],
        },
    },
    {
        "name": "aichan_render_batch",
        "description": "对较长台词执行 0ms 智能分句（按空行/换行/句尾标点拆成多张 152px 满字号 3 行图）并在聊天中直接内联显示。",
        "_meta": {"ui": {"resourceUri": VIEWER_URI}},
        "inputSchema": {
            "type": "object",
            "properties": {
                "text": {"type": "string", "description": "待分句渲染的台词文本"},
                "character": {"type": "string", "description": "可选角色 ID"},
                "emotion": {"type": "string", "description": "可选自判情绪标签（平静/开心/喜爱/调皮/害羞/无语/生气/困惑/惊讶/悲伤），同类差分不连撞随机轮换"},
                "background_number": {"type": "integer", "description": "可选背景序号（从 1 开始）"},
                "max_bubbles": {"type": "integer", "description": "最多拆分张数（默认 4）"},
            },
            "required": ["text"],
        },
    },
    {
        "name": "aichan_control",
        "description": "控制 AI-Chan TextBox 状态：开关总控、切换角色/背景/表情、开关轮换、调整画质/分辨率或外部情绪配置。",
        "inputSchema": {
            "type": "object",
            "properties": {
                "action": {
                    "type": "string",
                    "enum": [
                        "set_enabled",
                        "set_character",
                        "set_background",
                        "set_expression",
                        "set_bg_rotation",
                        "set_expr_rotation",
                        "configure_compression",
                        "set_sentiment",
                        "configure_ai",
                    ],
                    "description": "控制指令名称",
                },
                "params": {
                    "type": "object",
                    "description": "指令参数，如 {\"id\":\"gemini\"}、{\"number\":5}、{\"quality\":85,\"width\":959}",
                },
            },
            "required": ["action"],
        },
    },
    {
        "name": "aichan_get_status",
        "description": "查询当前 AI-Chan TextBox 服务状态、画质分辨率配置、全部角色与 36 张带编号背景列表。",
        "inputSchema": {"type": "object", "properties": {}},
    },
]


def _http_json(method: str, path: str, body: dict[str, Any] | None = None) -> dict[str, Any]:
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(
        f"{SERVER_URL}{path}",
        data=data,
        method=method,
        headers={"Content-Type": "application/json"},
    )
    with urllib.request.urlopen(req, timeout=20) as resp:
        return json.loads(resp.read().decode("utf-8"))


def _http_bytes(path: str, body: dict[str, Any]) -> tuple[bytes, dict[str, str]]:
    req = urllib.request.Request(
        f"{SERVER_URL}{path}",
        data=json.dumps(body).encode("utf-8"),
        method="POST",
        headers={"Content-Type": "application/json"},
    )
    with urllib.request.urlopen(req, timeout=20) as resp:
        headers = {k.lower(): v for k, v in resp.headers.items()}
        return resp.read(), headers


def _ext_from_mime(mime: str) -> str:
    m = (mime or "").lower()
    if "png" in m:
        return "png"
    if "webp" in m:
        return "webp"
    return "jpg"


def _handle_tool_call(name: str, args: dict[str, Any]) -> dict[str, Any]:
    try:
        _ensure_server_running()
        if name == "aichan_get_status":
            st = _http_json("GET", "/api/status")
            return {"content": [{"type": "text", "text": json.dumps(st, ensure_ascii=False, indent=2)}]}

        if name == "aichan_control":
            res = _http_json("POST", "/api/command", {
                "action": args.get("action", ""),
                "params": args.get("params") or {},
            })
            return {"content": [{"type": "text", "text": json.dumps(res, ensure_ascii=False, indent=2)}]}

        if name == "aichan_render_textbox":
            text = str(args.get("text", "")).strip()
            if not text:
                return {"isError": True, "content": [{"type": "text", "text": "text 不能为空"}]}
            payload: dict[str, Any] = {"text": text}
            for k in ("character", "emotion", "background_number", "expression_index", "image_format", "quality", "max_width"):
                if args.get(k) is not None:
                    payload[k] = args[k]
            img_bytes, headers = _http_bytes("/api/render", payload)

            out_path = args.get("output_path")
            if not out_path:
                os.makedirs(OUTPUT_DIR, exist_ok=True)
                cid = headers.get("x-character-id", "aichan")
                ext = _ext_from_mime(headers.get("content-type", "image/jpeg"))
                out_path = os.path.join(OUTPUT_DIR, f"{cid}_{int(time.time() * 1000)}.{ext}")
            else:
                os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
            with open(out_path, "wb") as f:
                f.write(img_bytes)

            ctype = headers.get("content-type", "image/jpeg").split(";")[0].strip()
            b64 = base64.b64encode(img_bytes).decode("ascii")
            info = {
                "ok": True,
                "path": out_path,
                "bytes": len(img_bytes),
                "character_id": headers.get("x-character-id", ""),
                "expression_index": headers.get("x-expression-index", ""),
                "background_number": headers.get("x-background-number", ""),
            }
            return {
                "content": [{"type": "text", "text": json.dumps(info, ensure_ascii=False)}],
                "structuredContent": {
                    "images": [
                        {
                            "dataUri": f"data:{ctype};base64,{b64}",
                            "text": text,
                            "character": info["character_id"],
                        }
                    ]
                },
            }

        if name == "aichan_render_batch":
            text = str(args.get("text", "")).strip()
            if not text:
                return {"isError": True, "content": [{"type": "text", "text": "text 不能为空"}]}
            payload = {"text": text}
            for k in ("character", "emotion", "background_number", "max_bubbles"):
                if args.get(k) is not None:
                    payload[k] = args[k]
            res = _http_json("POST", "/api/render_batch", payload)
            if res.get("skipped_too_long"):
                return {"content": [{"type": "text", "text": json.dumps(res, ensure_ascii=False, indent=2)}]}

            os.makedirs(OUTPUT_DIR, exist_ok=True)
            ts = int(time.time() * 1000)
            saved = []
            ui_images = []
            for idx, it in enumerate(res.get("items") or [], start=1):
                b64 = it.get("image_base64")
                if not b64:
                    continue
                mime = it.get("mime_type", "image/jpeg")
                ext = _ext_from_mime(mime)
                cid = it.get("character_id", "aichan")
                p = os.path.join(OUTPUT_DIR, f"{cid}_{ts}_{idx}.{ext}")
                raw = base64.b64decode(b64)
                with open(p, "wb") as f:
                    f.write(raw)
                saved.append({
                    "index": idx,
                    "path": p,
                    "bytes": len(raw),
                    "text": it.get("text", ""),
                    "character_id": cid,
                    "expression_index": it.get("expression_index"),
                    "background_number": it.get("background_number"),
                })
                ui_images.append({
                    "dataUri": f"data:{mime};base64,{b64}",
                    "text": it.get("text", ""),
                    "character": cid,
                })
            return {
                "content": [{"type": "text", "text": json.dumps({"ok": True, "count": len(saved), "files": saved}, ensure_ascii=False)}],
                "structuredContent": {"images": ui_images},
            }

        return {"isError": True, "content": [{"type": "text", "text": f"未知工具: {name}"}]}
    except urllib.error.URLError as e:
        return {
            "isError": True,
            "content": [{"type": "text", "text": f"无法连接 AiChan.Server ({SERVER_URL})，请先启动服务端: {e}"}],
        }
    except Exception as e:
        return {"isError": True, "content": [{"type": "text", "text": f"调用失败: {e}"}]}


def _write_msg(msg: dict[str, Any]):
    sys.stdout.write(json.dumps(msg, ensure_ascii=False) + "\n")
    sys.stdout.flush()


def main():
    for raw_line in sys.stdin:
        line = raw_line.strip()
        if not line:
            continue
        try:
            req = json.loads(line)
        except json.JSONDecodeError:
            continue

        req_id = req.get("id")
        method = req.get("method", "")
        params = req.get("params") or {}

        if method == "initialize":
            _write_msg({
                "jsonrpc": "2.0",
                "id": req_id,
                "result": {
                    "protocolVersion": "2024-11-05",
                    "capabilities": {"tools": {}, "resources": {}},
                    "serverInfo": {"name": "aichan-textbox-mcp", "version": "1.1.0"},
                },
            })
        elif method == "notifications/initialized":
            continue
        elif method == "resources/list":
            _write_msg({
                "jsonrpc": "2.0",
                "id": req_id,
                "result": {
                    "resources": [
                        {
                            "uri": VIEWER_URI,
                            "name": "AI-Chan TextBox Inline Viewer",
                            "mimeType": "text/html;profile=mcp-app",
                            "_meta": {
                                "ui": {"prefersBorder": False},
                                "com.google.antigravity/ui": {"scrollable": False},
                            },
                        }
                    ]
                },
            })
        elif method == "resources/read":
            uri = params.get("uri", "")
            if uri == VIEWER_URI and os.path.isfile(VIEWER_HTML_PATH):
                with open(VIEWER_HTML_PATH, "r", encoding="utf-8") as f:
                    html = f.read()
                _write_msg({
                    "jsonrpc": "2.0",
                    "id": req_id,
                    "result": {
                        "contents": [
                            {
                                "uri": VIEWER_URI,
                                "mimeType": "text/html;profile=mcp-app",
                                "text": html,
                                "_meta": {
                                    "ui": {"prefersBorder": False},
                                    "com.google.antigravity/ui": {"scrollable": False},
                                },
                            }
                        ]
                    },
                })
            else:
                _write_msg({
                    "jsonrpc": "2.0",
                    "id": req_id,
                    "error": {"code": -32602, "message": f"Unknown resource: {uri}"},
                })
        elif method == "tools/list":
            _write_msg({"jsonrpc": "2.0", "id": req_id, "result": {"tools": TOOLS}})
        elif method == "tools/call":
            result = _handle_tool_call(params.get("name", ""), params.get("arguments") or {})
            _write_msg({"jsonrpc": "2.0", "id": req_id, "result": result})
        elif req_id is not None:
            _write_msg({
                "jsonrpc": "2.0",
                "id": req_id,
                "error": {"code": -32601, "message": f"Method not found: {method}"},
            })


if __name__ == "__main__":
    main()
