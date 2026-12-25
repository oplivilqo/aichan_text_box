---
name: aichan-qq-textbox
description: 当在 DeepSeek Harness (DSH) 中通过任意 QQ 聊天插件回复消息且用户希望以 Galgame AI 娘文本框图片回复时使用。
---

# AI-Chan TextBox · DSH QQ 聊天通用出图技能

> **重要前提**：本插件为附加功能插件，本身不负责连接 QQ，必须搭配任意已安装的 DSH QQ 聊天插件（如 `dsh-qq`、`dsh-napcat-bridge`、`dsh-channel-qq` 等，具备发图工具即可）一起使用。

## 回复流程
1. 调用本插件自带的零依赖出图脚本（自动读取你在 DSH 插件设置面板中保存的角色、背景轮换、多段拼图、画质与分辨率，并静默拉起本地 `AiChan.Server.exe`）：
   ```bash
   node "<本插件目录>/bin/render-cli.mjs" --text "你的台词内容" --emotion "开心"
   ```
   - 支持空行 `\n\n` 分段（1~3 段，每段约 35 字，自动按 42 字/3 行智能拆泡或按设置竖拼）；
   - `emotion` 从 10 情绪中选一个：`平静` / `开心` / `喜爱` / `调皮` / `害羞` / `无语` / `生气` / `困惑` / `惊讶` / `悲伤`；
   - 如返回 `disabled: true`、`skipped_code_block: true` 或 `skipped_too_long: true`，直接以纯文本回复即可。
2. 读取命令输出的 JSON 中 `files[*].file_path`（本地 JPG 绝对路径）。
3. 直接调用当前已安装的 QQ 聊天插件自带的发图工具（如 `qq_send_image`）依次把这些图片发送给用户，不再重复发送相同纯文本。
