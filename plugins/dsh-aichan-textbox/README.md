# dsh-aichan-textbox · DeepSeek Harness (DSH) QQ 聊天文本框插件

> **⚠️ 重要说明（必读）**  
> 本插件仅为 **附加功能插件**，只负责把 AI 回复渲染为高颜值 Galgame 立绘文本框图片，**本身不包含 QQ 登录与消息收发能力**。  
> 使用前必须先在 DSH 中安装任意一款支持发图的 **DSH QQ 聊天插件**（例如 `dsh-qq`、`dsh-napcat-bridge`、`dsh-channel-qq`、`dsh-napcatqq-remote` 等，通吃全部 QQ 插件，无需针对某一家单独适配）。

## 核心特性
- **通吃所有 DSH QQ 聊天插件**：通过解耦的本地出图 CLI（`bin/render-cli.mjs`）+ 本地渲染服务，输出高清 JPG 本地路径，由你已安装的任意 QQ 插件直接发图。
- **DSH 原生插件设置页（与 AstrBot 插件一致）**：打开 DSH 左侧「插件」→ 点进 `dsh-aichan-textbox` 即可直接内嵌配置总开关、8 位 AI 娘、35 张背景与轮换、表情轮换、**多段拼图**、跳过代码块、输出格式/画质 `q`/等比分辨率、单段字数与气泡上限、多行提示词及折叠式备用外部情绪分析；右上角悬浮小图标**默认关闭**，可在插件设置中按需开启。
- **零延迟 10 情绪洗牌袋**：支持 `平静/开心/喜爱/调皮/害羞/无语/生气/困惑/惊讶/悲伤` 10 情绪不连撞随机轮换，自动静默拉起 `AiChan.Server.exe --no-browser`。

---

## 萌新一键安装提示词（直接复制发给 DSH 里的 DeepSeek）

如果你不熟悉命令行，把下面这段话直接复制发给 DSH 里的 DeepSeek，它会自动帮你检查并装好：

```markdown
请帮我安装并配置开源项目 **AI-Chan TextBox** 的 DSH 附加插件 `dsh-aichan-textbox`（项目仓库：`https://github.com/oplivilqo/aichan_text_box`），让我可以在 QQ 聊天里让你用 Galgame 文本框图片回复我。

请按以下顺序自动帮我完成：
1. **先检查前置条件**：检查我当前 DSH（`$DSH_HOME/profiles/desktop/package.json`）里是否已经安装了任意一款 QQ 聊天插件（如 `dsh-qq`、`dsh-napcat-bridge`、`dsh-channel-qq` 等）。如果还没装，先提醒我必须先装一个 QQ 聊天插件，再继续后面的安装。
2. **下载项目（免装 .NET 优先）**：优先从 `https://github.com/oplivilqo/aichan_text_box/releases` 下载最新的 `win-x64` 绿色发行版 `.zip` 并解压到本地目录（例如 `~/aichan_text_box`，内置单文件 `AiChan.Server.exe`，无需安装 .NET 9 SDK）；若 Releases 暂无压缩包，则克隆 `https://github.com/oplivilqo/aichan_text_box.git` 并用 `dotnet build src-dotnet/src/Manosaba.Server/Manosaba.Server.csproj -c Release` 编译服务端。
3. **挂载 DSH 插件**：将目录内的 `plugins/dsh-aichan-textbox` 挂载到我当前 DSH profile 的 `node_modules/dsh-aichan-textbox`（目录联接或 `dsh plugin add link:...`），并把 `"dsh-aichan-textbox"` 加入 `package.json` 的 `dsh.profile.bundles`。
4. **端到端自检**：运行 `node "<插件目录>/bin/render-cli.mjs" --text "你好，安装成功啦！" --emotion "开心"`，确认返回 `ok: true` 且生成了本地 JPG 图片文件。
5. 全部完成后告诉我重启 DSH，并告诉我怎么在 DSH「插件 → dsh-aichan-textbox」设置页里调整参数、以及怎么在 QQ 聊天里触发你用文本框图片回复我。
```

---

## 手动安装方式
```bash
dsh plugin --profile desktop add link:"<你的仓库路径>/plugins/dsh-aichan-textbox"
```
重启 DSH 后，打开左侧 **「插件」→ 点进 `dsh-aichan-textbox`** 即可直接看到原生内嵌设置页（右上角悬浮小图标默认关闭，也可在设置页中按需开启）；点击「复制 QQ 对话出图指令」发给 DeepSeek 或贴进人设即可开始使用。
