<div align="center">

# AI-Chan TextBox

**把 AI 聊天机器人（AstrBot / DSH / Antigravity 等）与人类日常聊天，零延迟渲染成高颜值 Galgame 立绘文本框**

[![.NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![SkiaSharp](https://img.shields.io/badge/Renderer-SkiaSharp-00ADD8)](https://github.com/mono/SkiaSharp)
[![Platform](https://img.shields.io/badge/Platform-Windows%20x64-0078D6?logo=windows)](https://github.com/oplivilqo/aichan_text_box/releases)
[![License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

<img src="docs/previews/showcase_main.jpg" alt="AI-Chan TextBox 效果展示（Gemini / Claude / DeepSeek / Kimi）" width="100%" />

</div>

---

## 这是什么？

**AI-Chan TextBox** 是一套基于 **.NET 9 + Avalonia 11 + SkiaSharp** 打造的跨生态 Galgame 对话文本框渲染引擎，采用 **「Bot / 插件优先，人类桌面 GUI 附带」** 的架构设计（[前作：魔法少女的魔女裁判 文本框生成器](https://github.com/oplivilqo/manosaba_text_box)）：

- **免安装绿色版开箱即用**：普通用户直接前往 **[GitHub Releases](https://github.com/oplivilqo/aichan_text_box/releases)** 下载绿色压缩包，**无需安装 .NET SDK 或 Python**，解压双击即可使用。
- **拒绝简陋通用塑料框**：为 8 位主流 AI 娘逐一定制了专属名字框徽章、9-Slice 零畸变底部文本框与主题强调色，并附带全新原创的通用默认框（供豆包及用户自定义新角色使用）。
- **零额外 API 费用与零延迟**：告别高延迟外部情绪分析接口，改用正向提示词让对话模型在回复末尾自然附带 `<emo:情绪>`，本地服务端用 **洗牌袋算法（Shuffle-Bag）** 从同类差分中不连撞随机轮换，真正做到 0 额外 Token 账单。
- **专治 QQ / 微信糊图**：默认输出 `959 × 320`（3:1 等比）JPEG `q=85`，单张仅 **~80–95 KB**；桌面端通过 Win32 `CF_HDROP` 粘贴真 JPG 文件，彻底绕过 QQ/微信对大 PNG 的二次模糊压缩，并支持零延迟 `Win+V` 剪贴板历史清理。

---

## 核心亮点

- **8 位 AI 娘全员定制 + 10 情绪 × 56 差分**：
  - 覆盖 10 种细腻情绪阶梯：高频 8 张（`开心` / `喜爱`）、中频 6 张（`平静` / `调皮` / `害羞` / `无语`）、低频 4 张（`生气` / `困惑` / `惊讶` / `悲伤`）。
  - 所有立绘预烘焙为画布原生 `780 × 854` 透明 WebP，零重采样画质损耗；7 位主流 AI 娘（除豆包外）均已全员实装完整 56 差分。
- **0ms 本地智能分句 + 多段竖向拼图**：
  - 内置 `DialogueTextSplitter`：按「空行 → 换行符 → 强句尾标点 → 弱标点」优先级智能拆泡（42 字/3 行满字号 152px），绝不劈开 `[强调]` 括号或 Emoji；超长论文自动降级纯文本防刷屏。
  - 支持 **分条间隔连发** 或 **无损竖向拼成单张长图发送**（QQ 官方群聊减少重复 `@` 神器）。
- **全套特殊符号与颜文字支持**：
  - 内置逐字素簇多级 Windows 字体回退引擎，完美渲染 `(ง •̀_•́)ง`、`ฅ(°ω°ฅ)`、`✧(◍•ᴗ•◍)✧` 等颜文字与生僻 Unicode 符号，零豆腐块。
- **35 张阳光昼景 Galgame 背景**：
  - 全员统一 `2560 × 854`（3:1）高清 WebP，按 `zh-CN` 拼音自然排序，支持单选与自动轮换。
- **60 FPS 可视化角色自定义编辑器**：
  - 内置独立编辑器窗口，支持导入任意立绘/多差分、同屏三栏免切换、滑块 + 精准数字输入自由调大小/位移/裁剪、底层直写 `WriteableBitmap` 零卡顿预览，一键保存立即生效。

---

## 8 位 AI 娘一览

<div align="center">
<img src="docs/previews/showcase_more.jpg" alt="Chat GPT / 千问 / GLM / 豆包（原创默认框）" width="100%" />
</div>

| 角色 ID | 显示名 | 专属名字框 / 文本框 | 强调色特效 | 当前差分规模 |
|---|---|---|---|---:|
| `gemini` | Gemini | 四角星芒徽章 + 星座细线框 | 红→黄→紫→蓝 四色按 `[]`/`【】` 轮换 | **56 张（10 情绪）** |
| `claude` | 克劳德 | 精雕菱形 + 暖橘雏菊框 | 暖橘 `#D97757` | **56 张（10 情绪）** |
| `deepseek` | DeepSeek | 蓝鲸廓形 + 水滴细线框 | 深海蓝 `#4D6BFE` | **56 张（10 情绪）** |
| `gpt` | Chat GPT | 六边形徽章 + 几何科技框 | 翠绿 `#10A37F` | **56 张（10 情绪）** |
| `kimi` | Kimi | 三角棱镜 + 月相星空框 | 天青 `#38BDF8`（名字 `imi` 四色渐变） | **56 张（10 情绪）** |
| `qwen` | 千问 | 国风八角窗格 + 云纹框 | 典雅紫 `#7C5CFF` | **56 张（10 情绪）** |
| `glm` | GLM | 黑笔记本徽章 + 极简暗框 | 纯黑 `#111111` + 居中银白描边 | **56 张（10 情绪）** |
| `doubao` | 豆包 | 全新原创通用默认菱形/星芒框 | 绯红 `#DC2626` | 1 张（新角色默认模板） |

> 💡 原图高清三视图与无损立绘素材包存放在本仓库的 **`素材`** 分支（Git LFS）。

---

## 快速上手（免装 .NET，解压即用）

> **第一步（所有用户通用）**：前往 **[GitHub Releases](https://github.com/oplivilqo/aichan_text_box/releases)** 下载最新版 `AI-Chan-TextBox-*-win-x64.zip` 绿色压缩包并解压到任意目录（内置自包含单文件 `AI-Chan TextBox.exe`、`AiChan.Server.exe` 以及全部 `assets/` 与 `plugins/`，**无需安装 .NET 9 SDK**）。

### 方式一：AstrBot（QQ 机器人）插件

插件位于解压目录的 `plugins/astrbot_plugin_aichan_textbox/`：

1. 将 `astrbot_plugin_aichan_textbox` 整个文件夹复制到 AstrBot 插件目录（通常为 `%USERPROFILE%\.astrbot\data\plugins\`），或在 AstrBot WebUI 上传压缩包安装。
2. 完整重启 AstrBot：首次对话会自动静默拉起 `AiChan.Server.exe`（零黑框），并按当前模型自动认领 AI 娘。
3. 每个群聊/私聊窗口独立隔离配置，关闭时 100% 零干扰。

<details>
<summary>点击展开 AstrBot 全部 14 条 <code>/aichan</code> 指令列表</summary>

| 指令 | 说明 |
|---|---|
| `/aichan 开` / `/aichan 关` | 开启或关闭当前窗口的文本框自动出图 |
| `/aichan 状态` | 查看当前窗口角色、背景、轮换、拼图与画质状态 |
| `/aichan 角色 <id>` | 切换当前窗口角色（`gemini`/`claude`/`deepseek`/`gpt`/`kimi`/`qwen`/`glm`/`doubao`） |
| `/aichan 背景 <序号>` | 切换到第 N 张背景（1~35） |
| `/aichan 背景列表` | 查看全部带编号背景名称 |
| `/aichan 背景轮换 开\|关` | 开关当前窗口背景自动轮换 |
| `/aichan 表情轮换 开\|关` | 开关当前窗口表情轮换 |
| `/aichan 拼图 开\|关` | 开启后将单次多段文本框竖向无损拼成 1 张长图发送 |
| `/aichan 说 <台词>` | 立刻渲染指定台词测试出图 |
| `/aichan 画质 <40-100>` | 调整输出压缩画质 `q`（默认 85） |
| `/aichan 分辨率 <640-2560>` | 调整等比输出宽度（默认 959，对应 959×320） |
| `/aichan 情绪 开\|关` | 开关备用外部模型情绪分析 |
| `/aichan 模型列表` | 拉取备用外部情绪分析接口的可用模型列表 |

</details>

---

### 方式二：DeepSeek Harness (DSH) QQ 聊天插件

> ⚠️ **前置说明（必读）**：`plugins/dsh-aichan-textbox` 仅为**附加功能插件**，只负责生成 Galgame 文本框图片与提供设置面板，**本身不包含 QQ 登录与收发能力**。使用前必须先在 DSH 中安装任意一款支持发图的 QQ 聊天插件（如 `dsh-qq`、`dsh-napcat-bridge`、`dsh-channel-qq` 等，通吃全部 QQ 插件，无需单独适配）。

- **手动挂载**：
  ```bash
  dsh plugin --profile desktop add link:"<解压目录>/plugins/dsh-aichan-textbox"
  ```
  重启 DSH 后，点击右上角可拖拽的猫猫头悬浮按钮即可打开设置面板（与 AstrBot 配置项一致）。
- **萌新一键安装**：直接复制 [plugins/dsh-aichan-textbox/README.md](plugins/dsh-aichan-textbox/README.md) 里的一键提示词发给 DSH 里的 DeepSeek，它会自动帮你下载绿色版并挂载配置好。

---

### 方式三：Antigravity 插件（MCP App 内联直接出图）

1. 将 `plugins/aichan-textbox` 作为实目录复制到 `%USERPROFILE%\.gemini\config\plugins\aichan-textbox\`（不要用符号链接）。
2. 在 Antigravity 插件管理器中启用 `AI-Chan TextBox`，即可通过官方 `@modelcontextprotocol/ext-apps` 在对话流中直接内联渲染无边框高清文本框。

---

### 方式四：人类桌面端 GUI（QQ / 微信快捷键发图）

1. 直接双击解压目录里的 **`AI-Chan TextBox.exe`** 打开桌面端（或双击 **`AiChan.Server.exe`** 静默启动服务并自动打开网页控制台 `http://127.0.0.1:5230/`）。
2. 在 QQ / 微信输入框打字后按 **`Ctrl + E`**，自动剪切文字 → 渲染真 JPG → 粘贴发送并清理 `Win+V` 剪贴板记录。
3. 点击桌面端「角色 / 表情 / 背景」下拉框后，支持 **`←` / `→` 方向键** 或 **在预览图上滚动鼠标滚轮** 极速切换。

---

### 方式五：第三方工具通用 REST API（NoneBot / Koishi 等）

启动 `AiChan.Server.exe`（默认监听 `http://127.0.0.1:5230`）后可直接调用 `/api/health`、`/api/status`、`/api/render`、`/api/render_batch`（支持 `merge_vertical` 竖拼）、`/api/command`，详见 [plugins/README.md](plugins/README.md)。

---

<details>
<summary>开发者指南：从源码编译与一键打包绿色发行版（仅开发者需要 .NET 9 SDK）</summary>

```powershell
# 1. 编译全解决方案（需安装 .NET 9 SDK）
dotnet build src-dotnet\ManosabaTextBox.sln -c Release

# 2. 运行全部 16 项单元测试
dotnet test src-dotnet\ManosabaTextBox.sln --no-build

# 3. 生成带猫猫头图标的无黑框快捷方式
powershell -ExecutionPolicy Bypass -File tools\创建快捷方式.ps1

# 4. 一键打包免装 .NET 的单文件绿色发行版（输出至 release/）
.\build_release.ps1
```

</details>

---

## 项目结构

```text
aichan_text_box/
├── assets/                          # 统一素材库（8 位 AI 娘立绘、专属框、默认框、35 背景、字体、icon.ico）
├── config/                          # 画布排版样式 (styles.yml) 与白名单配置
├── docs/                            # 像素级视觉规范 (LAYOUT_SPEC.md) 与宣传预览图
├── plugins/
│   ├── astrbot_plugin_aichan_textbox/  # AstrBot 插件（窗口隔离、自动选角、竖拼、14 条指令）
│   ├── dsh-aichan-textbox/             # DeepSeek Harness (DSH) QQ 聊天附加插件与设置面板
│   ├── aichan-textbox/                 # Antigravity MCP App 插件（内联无边框查看器）
│   └── README.md                       # 通用 REST API 接入文档
├── src-dotnet/
│   ├── src/Manosaba.Core/              # 零依赖核心引擎（洗牌袋轮换、智能分句、配置、指令路由）
│   ├── src/Manosaba.Rendering/         # SkiaSharp 渲染器（多色名字框、多级字体回退、竖向拼图）
│   ├── src/Manosaba.Platform.Windows/  # Win32 热键、CF_HDROP 真 JPG 粘贴、Win+V 零延迟清理
│   ├── src/Manosaba.App/               # Avalonia 桌面端 GUI 与 60fps 角色自定义编辑器
│   ├── src/Manosaba.Server/            # 原生无黑框本地 HTTP 服务端与内嵌网页控制台
│   └── tests/Manosaba.Core.Tests/      # 16 项自动化单元测试
├── tools/创建快捷方式.ps1              # 一键生成带猫猫头高清图标的无黑框快捷方式
└── build_release.ps1                   # 一键打包 win-x64 自包含绿色发行版
```

---

## 致谢与协议

- 开源协议：[MIT License](LICENSE)
- 桌面端 UI 框架：[Avalonia UI](https://avaloniaui.net/) ｜ 渲染引擎：[SkiaSharp](https://github.com/mono/SkiaSharp)
- 表情符号图形（PNG 格式）来源于 [Noto Emoji](https://github.com/googlefonts/noto-emoji) 项目，遵循 SIL Open Font License 1.1 许可。
- 像素排版与二次开发规范详见 [docs/LAYOUT_SPEC.md](docs/LAYOUT_SPEC.md)。

<div align="right">

### _以上. 柊回文_

</div>
