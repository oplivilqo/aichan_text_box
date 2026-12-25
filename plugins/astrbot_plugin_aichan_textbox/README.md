# astrbot_plugin_aichan_textbox

AI-Chan TextBox 的 AstrBot 插件：将群聊中 AI 娘的文本回复自动渲染为 Galgame 风格文本框图片，并支持群内指令实时切换角色、情绪判断、表情/背景轮换与背景序号。

## 快速上手（Windows）

1. **启动本地渲染服务**（在仓库 `src-dotnet` 目录执行）：
   ```powershell
   dotnet run --project src/Manosaba.Server/Manosaba.Server.csproj
   ```
   服务默认监听 `http://127.0.0.1:5230`，浏览器打开该地址即可直接预览并调试。

2. **安装本插件到 AstrBot**：
   将本目录 `astrbot_plugin_aichan_textbox` 复制到 AstrBot 的 `data/plugins/` 目录下并重载插件。

3. **在 AstrBot WebUI 中配置**：
   在插件设置页可直接开关总开关、选择默认 AI 娘、配置显眼的 **AI 情绪分析** 接口（Base URL / API Key / 模型）以及群聊白名单。

## 群聊指令一览

| 指令 | 说明 |
|---|---|
| `/aichan 开` / `/aichan 关` | 开启/关闭自动把 AI 回复转为文本框图片 |
| `/aichan 情绪 开` / `/aichan 情绪 关` | 开启/关闭 AI 情绪自动匹配差分 |
| `/aichan 表情轮换 开` / `关` | 开启/关闭表情轮换 |
| `/aichan 背景轮换 开` / `关` | 开启/关闭背景轮换 |
| `/aichan 背景 <序号>` | 切换到第 N 张背景（从 1 开始） |
| `/aichan 背景列表` | 列出全部 36 张背景及对应编号 |
| `/aichan 角色 <名称>` | 切换角色（支持 `gemini`/`猫猫`、`ds`/`deepseek`、`克劳德`、`千问`、`kimi`、`gpt`、`glm`、`豆包`） |
| `/aichan 说 <台词>` | 手动生成一张文本框图片（支持 `[强调]` / `【强调】`） |
| `/aichan 状态` | 查看当前全部开关与角色/背景状态 |
