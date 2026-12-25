# AI-Chan TextBox · Antigravity 插件

将本地 AI-Chan TextBox（`AiChan.Server`）封装为标准 Antigravity 插件（含 MCP Server 与按需技能），日常对话零干扰，需要时可直接让 Agent 生成 Galgame 风格 AI 娘文本框图片或切换角色/背景/画质。

## 使用前提
启动本地渲染服务端（默认 `http://127.0.0.1:5230`）：
```powershell
dotnet run --project src-dotnet/src/Manosaba.Server/Manosaba.Server.csproj
```

## 提供能力
- **MCP 工具**：`aichan_render_textbox`、`aichan_render_batch`、`aichan_control`、`aichan_get_status`
- **Skill**：`aichan-textbox`（仅按需触发，不干扰普通对话）
