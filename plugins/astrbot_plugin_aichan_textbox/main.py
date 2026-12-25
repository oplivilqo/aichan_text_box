from __future__ import annotations

import asyncio
import json
import os
import random
import re
import subprocess
import sys
from typing import Any
from urllib.parse import urlparse

import aiohttp
import astrbot.api.message_components as Comp
from astrbot.api import AstrBotConfig, logger
from astrbot.api.event import AstrMessageEvent, MessageChain, filter
from astrbot.api.star import Context, Star, register

CHARACTER_ALIASES: dict[str, str] = {
    "gemini": "gemini",
    "猫猫": "gemini",
    "双子": "gemini",
    "谷歌": "gemini",
    "claude": "claude",
    "克劳德": "claude",
    "deepseek": "deepseek",
    "ds": "deepseek",
    "深度求索": "deepseek",
    "gpt": "gpt",
    "chatgpt": "gpt",
    "openai": "gpt",
    "kimi": "kimi",
    "月之暗面": "kimi",
    "qwen": "qwen",
    "千问": "qwen",
    "通义": "qwen",
    "glm": "glm",
    "智谱": "glm",
    "doubao": "doubao",
    "豆包": "doubao",
}

EMO_TAG_RE = re.compile(r"\s*[<\[【]emo[:：]\s*([^>\]】\s]+)\s*[>\]】]\s*", re.IGNORECASE)


def _detect_character_from_model(model_name: str) -> str | None:
    m = (model_name or "").lower()
    if "gemini" in m:
        return "gemini"
    if "claude" in m:
        return "claude"
    if "deepseek" in m:
        return "deepseek"
    if any(k in m for k in ("gpt", "o1-", "o3-", "o4-", "openai")):
        return "gpt"
    if "kimi" in m or "moonshot" in m:
        return "kimi"
    if "qwen" in m:
        return "qwen"
    if "glm" in m or "chatglm" in m:
        return "glm"
    if "doubao" in m or "ark" in m:
        return "doubao"
    return None


def _extract_emotion_tag(text: str) -> tuple[str, str | None]:
    matches = EMO_TAG_RE.findall(text)
    emotion = matches[-1].strip() if matches else None
    cleaned = EMO_TAG_RE.sub("", text).strip()
    return cleaned, emotion


def _parse_bool_arg(raw: str) -> bool | None:
    v = raw.strip().lower()
    if v in ("开", "开启", "打开", "on", "true", "1", "yes", "y"):
        return True
    if v in ("关", "关闭", "暂停", "off", "false", "0", "no", "n"):
        return False
    return None


@register(
    "astrbot_plugin_aichan_textbox",
    "oplivilqo",
    "AI-Chan TextBox 对话框出图插件：AI 回复自动转 Galgame 文本框图片与指令控制（按窗口独立隔离）",
    "1.1.0",
    "https://github.com/oplivilqo/aichan_text_box",
)
class AiChanTextBoxPlugin(Star):
    def __init__(self, context: Context, config: AstrBotConfig):
        super().__init__(context)
        self.config = config
        self.server_url = str(config.get("server_url", "http://127.0.0.1:5230")).rstrip("/")
        self.auto_start_server = bool(config.get("auto_start_server", True))
        self.server_exe_path = str(config.get("server_exe_path", "")).strip()
        self.default_enabled = bool(config.get("enabled", True))
        self.default_character = str(config.get("default_character", "auto")).strip().lower()
        self.default_bg_rotation = bool(config.get("background_rotation", True))
        self.default_expr_rotation = bool(config.get("expression_rotation", True))
        self.default_sentiment = bool(config.get("sentiment_enabled", False))
        self.default_format = str(config.get("output_format", "jpeg")).strip().lower()
        self.default_quality = int(config.get("output_quality", 85))
        self.default_width = int(config.get("output_width", 959))
        self.max_units_per_bubble = max(14, int(config.get("max_units_per_bubble", 42)))
        self.max_bubbles = max(1, int(config.get("max_bubbles", 4)))
        self.default_merge_batch = bool(config.get("merge_batch_images", False))
        self.inject_galgame_prompt = bool(config.get("inject_galgame_prompt", True))
        self.galgame_prompt_text = str(
            config.get(
                "galgame_prompt_text",
                "请用 Galgame 对话框的节奏回复：可以把想说的话分成 1 到 3 段，段与段之间用空行隔开，每段精炼自然、保持在 35 字左右。平时直接用自然白话输出，只有在情绪特别强烈、提到最核心的关键词时，才偶尔用 [词语] 高亮一处；请在回复末尾附上当前情绪标签 <emo:情绪>（从 平静/开心/喜爱/调皮/害羞/无语/生气/困惑/惊讶/悲伤 中选一个）。",
            )
        ).strip()
        # 兼容平滑升级：若用户沿用旧版 7 情绪默认列表，自动扩展至 10 情绪
        if "平静/开心/喜爱/无语/困惑/惊讶/悲伤" in self.galgame_prompt_text:
            self.galgame_prompt_text = self.galgame_prompt_text.replace(
                "平静/开心/喜爱/无语/困惑/惊讶/悲伤",
                "平静/开心/喜爱/调皮/害羞/无语/生气/困惑/惊讶/悲伤",
            )
        self.skip_code_block = bool(config.get("skip_code_block", True))
        self.timeout_sec = max(3, int(config.get("request_timeout_seconds", 15)))
        raw_wl = config.get("group_whitelist", []) or []
        self.group_whitelist = {str(x).strip() for x in raw_wl if str(x).strip()}

        self._session: aiohttp.ClientSession | None = None
        self._server_proc: subprocess.Popen | None = None
        self._server_start_lock = asyncio.Lock()
        self._bg_count_cache: int = 36
        # 按会话窗口 (unified_msg_origin) 独立保存每个群/私聊的配置状态，互不干扰
        self._state_file = os.path.join(os.path.dirname(os.path.abspath(__file__)), "_window_states.json")
        self._window_states: dict[str, dict[str, Any]] = self._load_window_states()

        try:
            loop = asyncio.get_running_loop()
            loop.create_task(self._sync_server_defaults())
        except RuntimeError:
            pass

    def _load_window_states(self) -> dict[str, dict[str, Any]]:
        try:
            if os.path.isfile(self._state_file):
                with open(self._state_file, "r", encoding="utf-8") as f:
                    data = json.load(f)
                    if isinstance(data, dict):
                        return data
        except Exception as e:
            logger.debug(f"[aichan_textbox] 读取窗口状态失败（将使用默认状态）: {e}")
        return {}

    def _save_window_states(self):
        try:
            with open(self._state_file, "w", encoding="utf-8") as f:
                json.dump(self._window_states, f, ensure_ascii=False, indent=2)
        except Exception as e:
            logger.debug(f"[aichan_textbox] 保存窗口状态失败: {e}")

    def _win_key(self, event: AstrMessageEvent) -> str:
        umo = getattr(event, "unified_msg_origin", None)
        if umo:
            return str(umo)
        gid = str(event.get_group_id() or "").strip()
        if gid:
            return f"group:{gid}"
        return f"user:{event.get_sender_id()}"

    def _get_win_state(self, event: AstrMessageEvent) -> dict[str, Any]:
        key = self._win_key(event)
        st = self._window_states.get(key)
        if st is None:
            st = {
                "enabled": self.default_enabled,
                "character": self.default_character,
                "auto_char_resolved": self.default_character != "auto",
                "background_number": 1,
                "bg_rotation": self.default_bg_rotation,
                "expr_rotation": self.default_expr_rotation,
                "sentiment": self.default_sentiment,
                "image_format": self.default_format,
                "quality": self.default_quality,
                "width": self.default_width,
                "merge_batch": self.default_merge_batch,
            }
            self._window_states[key] = st
        return st

    async def _get_session(self) -> aiohttp.ClientSession:
        if self._session is None or self._session.closed:
            timeout = aiohttp.ClientTimeout(total=self.timeout_sec)
            self._session = aiohttp.ClientSession(timeout=timeout)
        return self._session

    async def terminate(self):
        if self._session is not None and not self._session.closed:
            await self._session.close()
        if self._server_proc is not None and self._server_proc.poll() is None:
            try:
                self._server_proc.terminate()
            except Exception:
                pass
            self._server_proc = None

    def _find_server_command(self) -> tuple[list[str], str] | None:
        plugin_dir = os.path.realpath(os.path.dirname(os.path.abspath(__file__)))
        repo_root = os.path.abspath(os.path.join(plugin_dir, "..", ".."))
        candidates = []
        if self.server_exe_path:
            candidates.append(self.server_exe_path)
        candidates.extend([
            os.path.join(repo_root, "Manosaba.Server.exe"),
            os.path.join(repo_root, "AiChan.Server.exe"),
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

    async def _is_server_alive(self) -> bool:
        try:
            session = await self._get_session()
            async with session.get(f"{self.server_url}/api/health", timeout=aiohttp.ClientTimeout(total=1.5)) as r:
                return r.status == 200
        except Exception:
            return False

    async def _ensure_server_running(self) -> bool:
        if await self._is_server_alive():
            return True
        if not self.auto_start_server:
            return False
        parsed = urlparse(self.server_url)
        if parsed.hostname not in ("127.0.0.1", "localhost", "::1"):
            return False

        async with self._server_start_lock:
            if await self._is_server_alive():
                return True
            found = self._find_server_command()
            if not found:
                logger.warning("[aichan_textbox] 未找到 Manosaba.Server.exe 或 .csproj，无法自动启动渲染进程")
                return False
            cmd, cwd = found
            env = dict(os.environ)
            if parsed.port:
                env["AICHAN_SERVER_PORT"] = str(parsed.port)
            if parsed.hostname:
                env["AICHAN_SERVER_HOST"] = parsed.hostname
            flags = 0x08000000 if sys.platform == "win32" else 0  # CREATE_NO_WINDOW
            try:
                self._server_proc = subprocess.Popen(
                    cmd,
                    cwd=cwd,
                    env=env,
                    stdout=subprocess.DEVNULL,
                    stderr=subprocess.DEVNULL,
                    creationflags=flags,
                )
                logger.info(f"[aichan_textbox] 正在自动拉起本地渲染进程: {cmd[0]}")
            except Exception as e:
                logger.warning(f"[aichan_textbox] 自动拉起渲染进程失败: {e}")
                return False

            for _ in range(32):
                await asyncio.sleep(0.25)
                if await self._is_server_alive():
                    logger.info(f"[aichan_textbox] 本地渲染进程已就绪 ({self.server_url})")
                    return True
            return False

    async def _post_command(self, action: str, params: dict[str, Any] | None = None) -> dict[str, Any]:
        session = await self._get_session()
        payload = {"action": action, "params": params or {}}
        async with session.post(f"{self.server_url}/api/command", json=payload) as resp:
            return await resp.json()

    async def _get_status(self) -> dict[str, Any]:
        session = await self._get_session()
        async with session.get(f"{self.server_url}/api/status") as resp:
            data = await resp.json()
            if isinstance(data.get("background_count"), int) and data["background_count"] > 0:
                self._bg_count_cache = data["background_count"]
            return data

    def _resolve_win_bg_number(self, st: dict[str, Any]) -> int:
        total = max(1, self._bg_count_cache)
        if st.get("bg_rotation", True):
            cur = int(st.get("background_number", 1))
            nxt = random.randint(1, total)
            if total > 1 and nxt == cur:
                nxt = (nxt % total) + 1
            st["background_number"] = nxt
            return nxt
        return max(1, min(total, int(st.get("background_number", 1))))

    async def _render_batch_for_window(
        self,
        st: dict[str, Any],
        text: str,
        emotion: str | None = None,
    ) -> dict[str, Any]:
        await self._ensure_server_running()
        session = await self._get_session()
        char_id = st.get("character", "gemini")
        if not char_id or char_id == "auto":
            char_id = "gemini"
        bg_num = self._resolve_win_bg_number(st)
        payload: dict[str, Any] = {
            "text": text,
            "character": char_id,
            "background_number": bg_num,
            "use_sentiment": bool(st.get("sentiment", False)),
            "image_format": st.get("image_format", self.default_format),
            "quality": int(st.get("quality", self.default_quality)),
            "max_width": int(st.get("width", self.default_width)),
            "max_units": self.max_units_per_bubble,
            "max_bubbles": self.max_bubbles,
            "merge_vertical": bool(st.get("merge_batch", self.default_merge_batch)),
            "temporary_override": True,
        }
        if emotion:
            payload["emotion"] = emotion
        async with session.post(f"{self.server_url}/api/render_batch", json=payload) as resp:
            return await resp.json()

    async def _sync_server_defaults(self):
        try:
            any_enabled = self.default_enabled or any(s.get("enabled") for s in self._window_states.values())
            if any_enabled:
                await self._ensure_server_running()
            st = await self._get_status()
            if isinstance(st.get("background_count"), int) and st["background_count"] > 0:
                self._bg_count_cache = st["background_count"]

            ai_params: dict[str, Any] = {}
            if base_url := str(self.config.get("ai_base_url", "")).strip():
                ai_params["base_url"] = base_url
            if api_key := str(self.config.get("ai_api_key", "")).strip():
                ai_params["api_key"] = api_key
            if model := str(self.config.get("ai_model", "")).strip():
                ai_params["model"] = model
            if ai_params:
                await self._post_command("configure_ai", ai_params)

            await self._post_command("configure_compression", {
                "format": self.default_format,
                "quality": self.default_quality,
                "width": self.default_width,
            })
            logger.info("[aichan_textbox] 已连接 AiChan.Server（窗口级独立隔离已启用）")
        except Exception as e:
            logger.warning(f"[aichan_textbox] 连接 AiChan.Server 失败（请确认服务端在线）: {e}")

    def _is_group_allowed(self, event: AstrMessageEvent) -> bool:
        if not self.group_whitelist:
            return True
        gid = str(event.get_group_id() or "").strip()
        return not gid or gid in self.group_whitelist

    # ==================== 正向引导 LLM 按 Galgame 短段节奏回复（按窗口隔离） ====================

    @filter.on_llm_request()
    async def on_llm_request(self, event: AstrMessageEvent, req: Any):
        if not self._is_group_allowed(event):
            return
        st = self._get_win_state(event)
        # 当前窗口关闭时 100% 透明放行，与未安装插件无任何区别
        if not st.get("enabled", False):
            return

        # 当前窗口首次运行时若未手动指定角色（auto），按当前对话模型自动认领 AI 娘
        if not st.get("auto_char_resolved", False):
            st["auto_char_resolved"] = True
            model_hint = str(getattr(req, "model", "") or "")
            if not model_hint:
                try:
                    prov = self.context.get_using_provider()
                    if prov is not None:
                        model_hint = str(getattr(prov, "model_name", "") or prov.meta().model or "")
                except Exception:
                    pass
            detected = _detect_character_from_model(model_hint) or "gemini"
            st["character"] = detected
            self._save_window_states()
            logger.info(f"[aichan_textbox] 窗口 {self._win_key(event)} 自动选定角色: {detected} (model={model_hint})")

        if not self.inject_galgame_prompt or not self.galgame_prompt_text:
            return
        try:
            cur_sys = getattr(req, "system_prompt", "") or ""
            if self.galgame_prompt_text not in cur_sys:
                req.system_prompt = (cur_sys + "\n\n" + self.galgame_prompt_text).strip()
        except Exception as e:
            logger.debug(f"[aichan_textbox] 注入提示词失败（已忽略）: {e}")

    # ==================== 自动拦截 AI 回复转文本框图片（按窗口隔离 + 分条发送） ====================

    @filter.on_decorating_result()
    async def on_decorating_result(self, event: AstrMessageEvent):
        if not self._is_group_allowed(event):
            return
        result = event.get_result()
        if result is None or not result.chain:
            return

        # 本插件自身指令状态提示始终剥离内部前缀后以纯文本输出
        if all(isinstance(c, Comp.Plain) for c in result.chain):
            raw_check = "".join(c.text for c in result.chain if isinstance(c, Comp.Plain)).strip()
            if raw_check.startswith("[aichan]"):
                result.chain = [Comp.Plain(raw_check[len("[aichan]"):].strip())]
                return

        st = self._get_win_state(event)
        # 当前窗口关闭时 100% 透明放行
        if not st.get("enabled", False):
            return

        if not all(isinstance(c, Comp.Plain) for c in result.chain):
            return

        raw_text = "".join(c.text for c in result.chain if isinstance(c, Comp.Plain)).strip()
        if not raw_text:
            return

        text, self_emotion = _extract_emotion_tag(raw_text)
        if not text:
            return
        if self.skip_code_block and "```" in text:
            result.chain = [Comp.Plain(text)]
            return

        try:
            data = await self._render_batch_for_window(st, text, emotion=self_emotion)
            if data.get("skipped_too_long"):
                result.chain = [Comp.Plain(text)]
                return
            items = data.get("items") or []
            images = [Comp.Image.fromBase64(it["image_base64"]) for it in items if it.get("image_base64")]
            if images:
                result.chain = [images[0]]
                if len(images) > 1:
                    asyncio.create_task(self._send_remaining_images(event, images[1:]))
        except Exception as e:
            logger.warning(f"[aichan_textbox] 渲染失败，自动降级为原文本发出: {e}")
            result.chain = [Comp.Plain(text)]

    async def _send_remaining_images(self, event: AstrMessageEvent, images: list[Any]):
        try:
            for img in images:
                await asyncio.sleep(0.45)
                await event.send(MessageChain([img]))
        except Exception as e:
            logger.warning(f"[aichan_textbox] 分条补发后续图片失败: {e}")

    # ==================== 群聊/私聊独立窗口指令组 ====================

    @filter.command_group("aichan")
    def aichan(self):
        """AI-Chan TextBox 控制指令组（所有指令仅对当前会话窗口生效）"""
        pass

    @aichan.command("开")
    async def cmd_enable(self, event: AstrMessageEvent):
        """开启当前窗口文本框自动出图"""
        st = self._get_win_state(event)
        st["enabled"] = True
        self._save_window_states()
        ok = await self._ensure_server_running()
        suffix = "（渲染服务已就绪）" if ok else "（提示：本地渲染服务暂未在线）"
        yield event.plain_result(f"[aichan] 当前窗口已开启文本框自动出图{suffix}")

    @aichan.command("关")
    async def cmd_disable(self, event: AstrMessageEvent):
        """关闭当前窗口文本框自动出图"""
        st = self._get_win_state(event)
        st["enabled"] = False
        self._save_window_states()
        yield event.plain_result("[aichan] 当前窗口已关闭文本框自动出图")

    @aichan.command("情绪")
    async def cmd_sentiment(self, event: AstrMessageEvent, state: str):
        """开启/关闭当前窗口的外部模型情绪分析：/aichan 情绪 开|关"""
        val = _parse_bool_arg(state)
        if val is None:
            yield event.plain_result("[aichan] 用法：/aichan 情绪 开 或 /aichan 情绪 关")
            return
        st = self._get_win_state(event)
        st["sentiment"] = val
        self._save_window_states()
        yield event.plain_result(f"[aichan] 当前窗口外部模型情绪分析已{'开启' if val else '关闭'}")

    @aichan.command("表情轮换")
    async def cmd_expr_rotation(self, event: AstrMessageEvent, state: str):
        """开启/关闭当前窗口表情轮换：/aichan 表情轮换 开|关"""
        val = _parse_bool_arg(state)
        if val is None:
            yield event.plain_result("[aichan] 用法：/aichan 表情轮换 开 或 /aichan 表情轮换 关")
            return
        st = self._get_win_state(event)
        st["expr_rotation"] = val
        self._save_window_states()
        yield event.plain_result(f"[aichan] 当前窗口表情轮换已{'开启' if val else '关闭'}")

    @aichan.command("背景轮换")
    async def cmd_bg_rotation(self, event: AstrMessageEvent, state: str):
        """开启/关闭当前窗口背景轮换：/aichan 背景轮换 开|关"""
        val = _parse_bool_arg(state)
        if val is None:
            yield event.plain_result("[aichan] 用法：/aichan 背景轮换 开 或 /aichan 背景轮换 关")
            return
        st = self._get_win_state(event)
        st["bg_rotation"] = val
        self._save_window_states()
        yield event.plain_result(f"[aichan] 当前窗口背景轮换已{'开启' if val else '关闭'}")

    @aichan.command("背景")
    async def cmd_background(self, event: AstrMessageEvent, number: int):
        """切换当前窗口第 N 张背景（自动固定该背景）：/aichan 背景 5"""
        try:
            await self._get_status()
        except Exception:
            pass
        if number < 1 or number > self._bg_count_cache:
            yield event.plain_result(f"[aichan] 背景序号超出范围：{number}（共 {self._bg_count_cache} 张）")
            return
        st = self._get_win_state(event)
        st["background_number"] = number
        st["bg_rotation"] = False
        self._save_window_states()
        yield event.plain_result(f"[aichan] 当前窗口已固定切换到第 {number} 张背景（已暂停当前窗口背景轮换）")

    @aichan.command("背景列表")
    async def cmd_background_list(self, event: AstrMessageEvent):
        """查看所有可用背景编号"""
        try:
            st = await self._get_status()
            bgs = st.get("backgrounds", [])
            lines = [f"{b['number']:02d} - {b['name']}" for b in bgs]
            yield event.plain_result("[aichan] 可用背景列表（用 /aichan 背景 <序号> 切换当前窗口背景）：\n" + "\n".join(lines))
        except Exception as e:
            yield event.plain_result(f"[aichan] 获取背景列表失败: {e}")

    @aichan.command("角色")
    async def cmd_character(self, event: AstrMessageEvent, name: str):
        """切换当前窗口 AI 娘：/aichan 角色 gemini|猫猫|ds|克劳德..."""
        cid = CHARACTER_ALIASES.get(name.strip().lower(), name.strip().lower())
        st = self._get_win_state(event)
        st["character"] = cid
        st["auto_char_resolved"] = True
        self._save_window_states()
        yield event.plain_result(f"[aichan] 当前窗口已切换角色为 {cid}")

    @aichan.command("说")
    async def cmd_say(self, event: AstrMessageEvent, text: str):
        """使用当前窗口配置手动生成文本框图：/aichan 说 你好[测试]"""
        st = self._get_win_state(event)
        try:
            clean, emo = _extract_emotion_tag(text)
            data = await self._render_batch_for_window(st, clean or text, emotion=emo)
            items = data.get("items") or []
            images = [Comp.Image.fromBase64(it["image_base64"]) for it in items if it.get("image_base64")]
            if images:
                yield event.chain_result([images[0]])
                if len(images) > 1:
                    asyncio.create_task(self._send_remaining_images(event, images[1:]))
            else:
                yield event.plain_result(f"[aichan] 渲染失败: {data.get('message', '未知错误')}")
        except Exception as e:
            yield event.plain_result(f"[aichan] 渲染失败: {e}")

    @aichan.command("画质")
    async def cmd_quality(self, event: AstrMessageEvent, q: int):
        """调整当前窗口输出画质 q（40~100）：/aichan 画质 85"""
        q_clamped = max(40, min(100, q))
        st = self._get_win_state(event)
        st["quality"] = q_clamped
        self._save_window_states()
        yield event.plain_result(f"[aichan] 当前窗口输出画质已设为 q={q_clamped}")

    @aichan.command("分辨率")
    async def cmd_resolution(self, event: AstrMessageEvent, width: int):
        """调整当前窗口等比输出宽度（640~2560，固定 3:1）：/aichan 分辨率 959"""
        w_clamped = max(640, min(2560, width))
        h = max(1, round(w_clamped * 854 / 2560))
        st = self._get_win_state(event)
        st["width"] = w_clamped
        self._save_window_states()
        yield event.plain_result(f"[aichan] 当前窗口输出分辨率已设为 {w_clamped}×{h}")

    @aichan.command("模型列表")
    async def cmd_models(self, event: AstrMessageEvent):
        """从已配置的外部情绪分析 API Base URL 拉取可用模型列表"""
        try:
            session = await self._get_session()
            async with session.get(f"{self.server_url}/api/models") as resp:
                data = await resp.json()
            if data.get("ok"):
                models = data.get("models") or []
                preview = "\n".join(models[:30])
                more = f"\n...共 {len(models)} 个模型" if len(models) > 30 else ""
                yield event.plain_result(f"[aichan] 可用模型列表：\n{preview}{more}")
            else:
                yield event.plain_result(f"[aichan] 拉取失败：{data.get('message', '未知错误')}")
        except Exception as e:
            yield event.plain_result(f"[aichan] 拉取模型失败: {e}")

    @aichan.command("拼图")
    async def cmd_merge_batch(self, event: AstrMessageEvent, state: str):
        """开启/关闭当前窗口多段文本框竖拼单张发送：/aichan 拼图 开|关"""
        val = _parse_bool_arg(state)
        if val is None:
            yield event.plain_result("[aichan] 用法：/aichan 拼图 开 或 /aichan 拼图 关")
            return
        st = self._get_win_state(event)
        st["merge_batch"] = val
        self._save_window_states()
        yield event.plain_result(
            f"[aichan] 当前窗口多段拼图发送已{'开启（多段合并为 1 张竖图）' if val else '关闭（恢复分条发送）'}"
        )

    @aichan.command("状态")
    async def cmd_status(self, event: AstrMessageEvent):
        """查看当前窗口文本框状态"""
        st = self._get_win_state(event)
        w = int(st.get("width", self.default_width))
        h = max(1, round(w * 854 / 2560))
        merge_on = bool(st.get("merge_batch", self.default_merge_batch))
        msg = (
            f"当前窗口状态：\n"
            f"- 自动出图：{'开' if st.get('enabled') else '关'}\n"
            f"- 当前角色：{st.get('character')}\n"
            f"- 当前背景：第 {st.get('background_number')} / {self._bg_count_cache} 张（轮换：{'开' if st.get('bg_rotation') else '关'}）\n"
            f"- 表情轮换：{'开' if st.get('expr_rotation') else '关'}\n"
            f"- 多段拼图：{'开（单张竖拼）' if merge_on else '关（分条发送）'}\n"
            f"- 外部模型情绪分析：{'开' if st.get('sentiment') else '关'}\n"
            f"- 输出压缩：{str(st.get('image_format', 'jpeg')).upper()} q={st.get('quality')} ({w}×{h})"
        )
        yield event.plain_result(f"[aichan] {msg}")
