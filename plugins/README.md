# AI-Chan TextBox · 通用插件与第三方接入指南（AstrBot / Antigravity / 养鱼工具）

所有外部生态统一通过本地轻量服务 `Manosaba.Server`（默认 `http://127.0.0.1:5230`）共享同一套 `.NET 9 + SkiaSharp` 渲染内核与 `assets/` 素材，无需重复维护素材或重造渲染器。

## 1. 启动共享渲染服务（Windows）
```powershell
dotnet run --project src-dotnet/src/Manosaba.Server/Manosaba.Server.csproj
```
启动后在浏览器打开 `http://127.0.0.1:5230/` 即可使用内嵌网页控制台（显眼配置 AI 情绪分析 + 实时预览）。

## 2. REST API 速查（适用于 DeepSeek Harness (DSH) / NoneBot / Koishi / 任意 HTTP 客户端）

- **`GET /api/status`**：获取当前开关、角色列表、36 张带编号背景列表。
- **`POST /api/command`**：执行控制指令（自动持久化至 `config/v3_settings.json`）：
  ```json
  { "action": "set_background", "params": { "number": 5 } }
  { "action": "set_character", "params": { "id": "gemini" } }
  { "action": "set_sentiment", "params": { "enabled": true } }
  { "action": "configure_ai", "params": { "base_url": "https://api.deepseek.com/v1", "api_key": "sk-...", "model": "deepseek-chat", "enabled": true } }
  ```
- **`POST /api/render`**：输入台词直接返回 `image/png` 二进制流（传 `"format": "base64"` 则返回 JSON）：
  ```json
  {
    "text": "你好，我是[Gemini]！",
    "character": "gemini",
    "background_number": 7,
    "format": "base64"
  }
  ```

## 3. Antigravity MCP 接入示例
在 Antigravity 的 MCP 配置中添加：
```json
{
  "mcpServers": {
    "aichan-textbox": {
      "command": "python",
      "args": ["<仓库路径>/plugins/antigravity_aichan_textbox/mcp_server.py"],
      "env": {
        "AICHAN_SERVER_URL": "http://127.0.0.1:5230"
      }
    }
  }
}
```
