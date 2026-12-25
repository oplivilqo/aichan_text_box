---
name: aichan-textbox
description: 当用户明确要求生成 AI 娘 Galgame 对话文本框图片、切换 AI-Chan TextBox 角色/背景/画质或查询文本框服务状态时使用。日常普通对话或编程任务不要主动触发本技能。
---

# AI-Chan TextBox（Antigravity 插件）

本技能仅在用户**明确要求**使用 AI-Chan TextBox 出图或管理设置时激活，日常使用保持完全无感。

## 前置服务
确保本地共享服务端 `AiChan.Server`（`Manosaba.Server`）已在 `http://127.0.0.1:5230` 运行。

## 可用 MCP 工具
- `aichan_render_textbox(text, character?, emotion?, background_number?, expression_index?, image_format?, quality?, max_width?, output_path?)`：渲染单张文本框图片并**直接在聊天中内联显示**。
- `aichan_render_batch(text, character?, emotion?, background_number?, max_bubbles?)`：自动按空行/换行/句尾标点拆分长文本并**直接在聊天中内联显示**多张满字号 3 行图。
- `aichan_control(action, params)`：切换角色（`set_character`）、切第 N 张背景（`set_background`）、开关轮换（`set_bg_rotation` / `set_expr_rotation`）、调画质与等比分辨率（`configure_compression`）。
- `aichan_get_status()`：查询服务状态、全部 8 位角色与 36 张带编号背景。

## 输出规范（重要）
- `aichan_render_textbox` 和 `aichan_render_batch` 已经通过 MCP App **直接在对话流里内联渲染出无边框图片**。
- 调完出图工具后，**不要**再复述台词文本、**不要**贴文件路径或字节大小信息，直接保持极简收尾（例如只回复一个简短语气词或空白/极短确认）让画面成为主角。

## 角色 ID 与自判情绪标签
- **角色 ID**：`gemini`（猫猫）、`claude`（克劳德）、`deepseek`（DS）、`gpt`（Chat GPT）、`kimi`、`qwen`（千问）、`glm`、`doubao`（豆包）。
- **自判情绪**：直接传 `emotion` 参数（`平静` / `开心` / `喜爱` / `调皮` / `害羞` / `无语` / `生气` / `困惑` / `惊讶` / `悲伤`），零延迟从同类差分中不连撞随机轮换匹配。
- **强调色**：平时自然白话即可；情绪强烈的核心词可偶尔用 `[词语]` 标出。
