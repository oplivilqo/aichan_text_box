(function () {
  if (window.__DSH_AICHAN_LOADED__) return
  window.__DSH_AICHAN_LOADED__ = true

  const EMO_TAG_RE = /\s*[<\[【]emo[:：]\s*([^>\]】\s]+)\s*[>\]】]\s*/gi

  let cfg = {
    enabled: true,
    showFab: false,
    character: 'deepseek',
    backgroundNumber: 1,
    bgRotation: true,
    exprRotation: true,
    mergeBatch: false,
    skipCodeBlock: true,
    imageFormat: 'jpeg',
    quality: 85,
    maxWidth: 959,
    maxUnits: 42,
    maxBubbles: 4,
    promptText: '',
    sentimentEnabled: false,
    aiBaseUrl: '',
    aiApiKey: '',
    aiModel: '',
    btnPos: { right: 18, top: 76 },
  }
  let serverInfo = null
  let cliPath = ''
  let panelOpen = false

  const style = document.createElement('style')
  style.textContent = `
    #aichan-dsh-fab {
      position: fixed; z-index: 99990; width: 42px; height: 42px; border-radius: 50%;
      border: 2px solid rgba(234, 126, 168, 0.55); background: #181a26;
      box-shadow: 0 4px 16px rgba(0,0,0,0.45); cursor: pointer; padding: 0;
      display: none; align-items: center; justify-content: center; user-select: none;
      transition: transform .15s, border-color .15s, box-shadow .15s;
    }
    #aichan-dsh-fab.visible { display: flex; }
    #aichan-dsh-fab:hover { transform: scale(1.08); border-color: #ea7ea8; }
    #aichan-dsh-fab.active { border-color: #ea7ea8; box-shadow: 0 0 14px rgba(234, 126, 168, 0.65); }
    #aichan-dsh-fab img { width: 34px; height: 34px; border-radius: 50%; object-fit: cover; pointer-events: none; }
    #aichan-dsh-fab .dot {
      position: absolute; right: -1px; bottom: -1px; width: 11px; height: 11px; border-radius: 50%;
      border: 2px solid #181a26; background: #6b7280;
    }
    #aichan-dsh-fab.active .dot { background: #22c55e; }

    #aichan-dsh-panel {
      position: fixed; z-index: 99991; width: 390px; max-height: 84vh; overflow-y: auto;
      background: #161822; color: #f4f6ff; border: 1px solid #2e3248; border-radius: 14px;
      box-shadow: 0 12px 36px rgba(0,0,0,0.58); padding: 14px; font-family: "Segoe UI","Microsoft YaHei",sans-serif;
      font-size: 12px; display: none;
    }
    #aichan-dsh-panel.open { display: block; }
    #aichan-dsh-panel h3 { margin: 0 0 8px; font-size: 14px; display: flex; justify-content: space-between; align-items: center; }
    #aichan-dsh-panel .notice {
      background: #231c29; border: 1px solid #6e3b52; color: #f3c6d6; border-radius: 8px;
      padding: 7px 9px; font-size: 11px; line-height: 1.45; margin-bottom: 10px;
    }
    #aichan-dsh-panel .row { display: flex; align-items: center; gap: 8px; margin-bottom: 8px; }
    #aichan-dsh-panel .col { flex: 1; min-width: 0; }
    #aichan-dsh-panel label.lbl { display: block; color: #9aa5ce; margin-bottom: 3px; font-size: 11px; }
    #aichan-dsh-panel select, #aichan-dsh-panel input[type="text"], #aichan-dsh-panel input[type="password"],
    #aichan-dsh-panel input[type="number"], #aichan-dsh-panel textarea {
      width: 100%; background: #0f111a; color: #f4f6ff; border: 1px solid #2e3248;
      border-radius: 7px; padding: 6px 8px; font-size: 12px; box-sizing: border-box;
    }
    #aichan-dsh-panel input[type="range"] { width: 100%; accent-color: #ea7ea8; }
    #aichan-dsh-panel .chk { display: inline-flex; align-items: center; gap: 5px; cursor: pointer; }
    #aichan-dsh-panel button.btn {
      background: #d96b96; color: #fff; border: none; border-radius: 7px; padding: 6px 10px;
      font-size: 12px; font-weight: 600; cursor: pointer;
    }
    #aichan-dsh-panel button.btn.sub { background: #262a3d; color: #cdd6f4; }
    #aichan-dsh-panel button.btn:hover { filter: brightness(1.1); }
    #aichan-dsh-panel details { border: 1px solid #2e3248; border-radius: 8px; padding: 8px; margin-top: 8px; background: #12141e; }
    #aichan-dsh-panel summary { cursor: pointer; color: #9aa5ce; font-size: 11px; }
    #aichan-dsh-panel .status { font-size: 11px; color: #ea7ea8; margin-top: 8px; }
    #aichan-dsh-preview { width: 100%; border-radius: 8px; margin-top: 8px; display: none; }
  `
  document.head.appendChild(style)

  const fab = document.createElement('button')
  fab.id = 'aichan-dsh-fab'
  fab.title = 'AI-Chan TextBox · DSH 插件设置（可拖动）'
  fab.innerHTML = '<img src="/dsh-aichan/icon.png" alt="AI-Chan" /><span class="dot"></span>'
  document.body.appendChild(fab)

  const panel = document.createElement('div')
  panel.id = 'aichan-dsh-panel'
  panel.innerHTML = `
    <h3>
      <span>AI-Chan TextBox · DSH 设置</span>
      <span style="display:inline-flex;gap:10px;align-items:center;">
        <label class="chk"><input type="checkbox" id="ac-show-fab" /> 悬浮图标</label>
        <label class="chk"><input type="checkbox" id="ac-enabled" /> 启用出图</label>
      </span>
    </h3>
    <div class="notice">
      <b>前置说明：</b>本插件为<b>附加功能插件</b>，仅负责渲染 Galgame 文本框图片，必须搭配任意 DSH QQ 聊天插件（如 <code>dsh-qq</code> / <code>dsh-napcat-bridge</code> / <code>dsh-channel-qq</code> 等）发图使用。
    </div>

    <div class="row">
      <div class="col">
        <label class="lbl">默认 AI 娘角色</label>
        <select id="ac-char"></select>
      </div>
      <div class="col">
        <label class="lbl">背景场景</label>
        <select id="ac-bg"></select>
      </div>
    </div>

    <div class="row" style="flex-wrap:wrap;">
      <label class="chk"><input type="checkbox" id="ac-bg-rot" /> 背景轮换</label>
      <label class="chk"><input type="checkbox" id="ac-expr-rot" /> 表情轮换</label>
      <label class="chk"><input type="checkbox" id="ac-merge" /> 多段拼图</label>
      <label class="chk"><input type="checkbox" id="ac-skip-code" /> 跳过代码块</label>
    </div>

    <div class="row">
      <div class="col">
        <label class="lbl">输出格式</label>
        <select id="ac-fmt">
          <option value="jpeg">JPEG（推荐）</option>
          <option value="webp">WebP</option>
          <option value="png">PNG（无损）</option>
        </select>
      </div>
      <div class="col">
        <label class="lbl">单张字数上限</label>
        <input type="number" id="ac-max-units" min="14" max="120" value="42" />
      </div>
      <div class="col">
        <label class="lbl">最多连发张数</label>
        <input type="number" id="ac-max-bubbles" min="1" max="8" value="4" />
      </div>
    </div>

    <div class="row">
      <div class="col">
        <label class="lbl" id="ac-q-lbl">画质质量 (q)：85</label>
        <input type="range" id="ac-q" min="40" max="100" step="1" value="85" />
      </div>
      <div class="col">
        <label class="lbl" id="ac-w-lbl">分辨率：959×320</label>
        <input type="range" id="ac-w" min="640" max="2560" step="1" value="959" />
      </div>
    </div>

    <div style="margin-bottom:8px;">
      <label class="lbl">提示词（点击下方按钮可直接复制发给 DeepSeek）</label>
      <textarea id="ac-prompt" rows="3"></textarea>
    </div>

    <div class="row">
      <button class="btn" id="ac-copy-qq-guide">复制 QQ 对话出图指令</button>
      <button class="btn sub" id="ac-test-btn">渲染测试图</button>
    </div>

    <img id="aichan-dsh-preview" alt="预览" />

    <details>
      <summary>备用：启用外部模型情绪分析（通常无需开启，推荐 AI 自判 &lt;emo:情绪&gt;）</summary>
      <div style="margin-top:8px;">
        <div class="row"><label class="chk"><input type="checkbox" id="ac-sent" /> 启用外部模型情绪分析</label></div>
        <div style="margin-bottom:6px;"><label class="lbl">API Base URL</label><input type="text" id="ac-ai-url" placeholder="https://api.deepseek.com/v1" /></div>
        <div style="margin-bottom:6px;"><label class="lbl">API Key</label><input type="password" id="ac-ai-key" placeholder="留空表示不修改" /></div>
        <div style="margin-bottom:6px;"><label class="lbl">模型名称</label><input type="text" id="ac-ai-model" placeholder="deepseek-chat" /></div>
        <button class="btn sub" id="ac-save-ai">保存外部情绪配置</button>
      </div>
    </details>

    <div class="status" id="ac-status">正在检测本地渲染服务...</div>
  `
  document.body.appendChild(panel)

  function applyFabPos() {
    const pos = cfg.btnPos || { right: 18, top: 76 }
    fab.style.right = (pos.right ?? 18) + 'px'
    fab.style.top = (pos.top ?? 76) + 'px'
    panel.style.right = Math.max(12, (pos.right ?? 18)) + 'px'
    panel.style.top = Math.min(window.innerHeight - 240, (pos.top ?? 76) + 50) + 'px'
  }

  let dragging = false, moved = false, startX = 0, startY = 0, startRight = 18, startTop = 76
  fab.addEventListener('pointerdown', (e) => {
    dragging = true; moved = false
    startX = e.clientX; startY = e.clientY
    startRight = parseInt(fab.style.right || '18', 10)
    startTop = parseInt(fab.style.top || '76', 10)
    fab.setPointerCapture(e.pointerId)
  })
  fab.addEventListener('pointermove', (e) => {
    if (!dragging) return
    const dx = e.clientX - startX, dy = e.clientY - startY
    if (Math.abs(dx) > 4 || Math.abs(dy) > 4) moved = true
    if (!moved) return
    cfg.btnPos = {
      right: Math.max(8, Math.min(window.innerWidth - 52, startRight - dx)),
      top: Math.max(8, Math.min(window.innerHeight - 52, startTop + dy)),
    }
    applyFabPos()
  })
  fab.addEventListener('pointerup', (e) => {
    if (!dragging) return
    dragging = false
    try { fab.releasePointerCapture(e.pointerId) } catch {}
    if (moved) {
      saveCfg({ btnPos: cfg.btnPos })
    } else {
      panelOpen = !panelOpen
      panel.classList.toggle('open', panelOpen)
      if (panelOpen) loadStatus()
    }
  })

  async function saveCfg(patch) {
    Object.assign(cfg, patch)
    fab.classList.toggle('active', !!cfg.enabled)
    try {
      await fetch('/dsh-aichan/config.json', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(patch),
      })
      panel.querySelector('#ac-status').textContent = '配置已自动保存'
    } catch {}
  }

  function applyFabVisibility() {
    const show = !!cfg.showFab
    fab.classList.toggle('visible', show)
    if (!show && panelOpen) {
      panelOpen = false
      panel.classList.remove('open')
    }
  }

  function syncUi() {
    fab.classList.toggle('active', !!cfg.enabled)
    applyFabVisibility()
    panel.querySelector('#ac-enabled').checked = !!cfg.enabled
    panel.querySelector('#ac-show-fab').checked = !!cfg.showFab
    panel.querySelector('#ac-bg-rot').checked = !!cfg.bgRotation
    panel.querySelector('#ac-expr-rot').checked = !!cfg.exprRotation
    panel.querySelector('#ac-merge').checked = !!cfg.mergeBatch
    panel.querySelector('#ac-skip-code').checked = !!cfg.skipCodeBlock
    panel.querySelector('#ac-fmt').value = cfg.imageFormat || 'jpeg'
    panel.querySelector('#ac-max-units').value = cfg.maxUnits || 42
    panel.querySelector('#ac-max-bubbles').value = cfg.maxBubbles || 4
    panel.querySelector('#ac-prompt').value = cfg.promptText || ''
    panel.querySelector('#ac-sent').checked = !!cfg.sentimentEnabled
    panel.querySelector('#ac-ai-url').value = cfg.aiBaseUrl || ''
    panel.querySelector('#ac-ai-model').value = cfg.aiModel || ''
    panel.querySelector('#ac-q').value = cfg.quality || 85
    panel.querySelector('#ac-q-lbl').textContent = '画质质量 (q)：' + (cfg.quality || 85)
    const w = cfg.maxWidth || 959
    panel.querySelector('#ac-w').value = w
    panel.querySelector('#ac-w-lbl').textContent = `分辨率：${w}×${Math.max(1, Math.round(w * 854 / 2560))}`
    if (serverInfo) {
      const cs = panel.querySelector('#ac-char')
      cs.innerHTML = (serverInfo.characters || []).map((c) => `<option value="${c.id}">${c.name} (${c.id})</option>`).join('')
      cs.value = cfg.character || 'deepseek'
      const bs = panel.querySelector('#ac-bg')
      bs.innerHTML = (serverInfo.backgrounds || []).map((b) => `<option value="${b.number}">${String(b.number).padStart(2, '0')} - ${b.name}</option>`).join('')
      bs.value = String(cfg.backgroundNumber || 1)
    }
    applyFabPos()
  }

  async function loadStatus() {
    try {
      const r = await (await fetch('/dsh-aichan/status.json')).json()
      if (r.config) Object.assign(cfg, r.config)
      if (r.cli_path) cliPath = r.cli_path
      if (r.online && r.server) {
        serverInfo = r.server
        panel.querySelector('#ac-status').textContent = `本地渲染服务在线 · ${r.server.characters.length} 角色 / ${r.server.background_count} 背景`
      } else {
        panel.querySelector('#ac-status').textContent = '渲染服务未运行（启用或出图时将自动静默拉起）'
      }
      syncUi()
    } catch (err) {
      panel.querySelector('#ac-status').textContent = '状态查询失败: ' + err
    }
  }

  panel.querySelector('#ac-enabled').addEventListener('change', (e) => saveCfg({ enabled: e.target.checked }))
  panel.querySelector('#ac-show-fab').addEventListener('change', (e) => {
    saveCfg({ showFab: e.target.checked })
    applyFabVisibility()
  })
  panel.querySelector('#ac-char').addEventListener('change', (e) => saveCfg({ character: e.target.value }))
  panel.querySelector('#ac-bg').addEventListener('change', (e) => saveCfg({ backgroundNumber: +e.target.value }))
  panel.querySelector('#ac-bg-rot').addEventListener('change', (e) => saveCfg({ bgRotation: e.target.checked }))
  panel.querySelector('#ac-expr-rot').addEventListener('change', (e) => saveCfg({ exprRotation: e.target.checked }))
  panel.querySelector('#ac-merge').addEventListener('change', (e) => saveCfg({ mergeBatch: e.target.checked }))
  panel.querySelector('#ac-skip-code').addEventListener('change', (e) => saveCfg({ skipCodeBlock: e.target.checked }))
  panel.querySelector('#ac-fmt').addEventListener('change', (e) => saveCfg({ imageFormat: e.target.value }))
  panel.querySelector('#ac-max-units').addEventListener('change', (e) => saveCfg({ maxUnits: Math.max(14, +e.target.value || 42) }))
  panel.querySelector('#ac-max-bubbles').addEventListener('change', (e) => saveCfg({ maxBubbles: Math.max(1, +e.target.value || 4) }))
  panel.querySelector('#ac-prompt').addEventListener('change', (e) => saveCfg({ promptText: e.target.value }))
  panel.querySelector('#ac-q').addEventListener('input', (e) => {
    panel.querySelector('#ac-q-lbl').textContent = '画质质量 (q)：' + e.target.value
  })
  panel.querySelector('#ac-q').addEventListener('change', (e) => saveCfg({ quality: +e.target.value }))
  panel.querySelector('#ac-w').addEventListener('input', (e) => {
    const w = +e.target.value
    panel.querySelector('#ac-w-lbl').textContent = `分辨率：${w}×${Math.max(1, Math.round(w * 854 / 2560))}`
  })
  panel.querySelector('#ac-w').addEventListener('change', (e) => saveCfg({ maxWidth: +e.target.value }))

  panel.querySelector('#ac-save-ai').addEventListener('click', () => {
    const patch = {
      sentimentEnabled: panel.querySelector('#ac-sent').checked,
      aiBaseUrl: panel.querySelector('#ac-ai-url').value.trim(),
      aiModel: panel.querySelector('#ac-ai-model').value.trim(),
    }
    const k = panel.querySelector('#ac-ai-key').value.trim()
    if (k) patch.aiApiKey = k
    saveCfg(patch)
  })

  panel.querySelector('#ac-copy-qq-guide').addEventListener('click', async () => {
    const guide =
      `当我们在 QQ 里聊天时，请用 AI-Chan TextBox 生成 Galgame 文本框图片来回复我：\n` +
      `1. 先运行本地出图命令：node "${cliPath || 'render-cli.mjs'}" --text "<你的回复内容>" --emotion "<情绪>"\n` +
      `2. 拿到返回的 JSON 中 files 里的每个 file_path 后，直接调用你已安装的 QQ 聊天插件发图工具（如 qq_send_image）依次把图片发给我，无需再重复发文字。\n` +
      `3. 台词与情绪规范：${cfg.promptText || ''}`
    try {
      await navigator.clipboard.writeText(guide)
      panel.querySelector('#ac-status').textContent = '已复制 QQ 对话出图指令，可直接粘贴进 DSH 人设或发给 DeepSeek'
    } catch {
      panel.querySelector('#ac-status').textContent = '复制失败，请检查剪贴板权限'
    }
  })

  panel.querySelector('#ac-test-btn').addEventListener('click', async () => {
    panel.querySelector('#ac-status').textContent = '渲染测试图中...'
    try {
      const r = await fetch('/dsh-aichan/render_batch.json', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          text: '你好，DSH QQ 聊天[文本框插件]已就绪啦！',
          emotion: '开心',
          max_width: Math.max(cfg.maxWidth || 959, 1280),
          quality: Math.max(cfg.quality || 85, 92),
        }),
      })
      const data = await r.json()
      if (data.ok && data.items && data.items.length > 0) {
        const it = data.items[0]
        const img = panel.querySelector('#aichan-dsh-preview')
        img.src = `data:${it.mime_type || 'image/jpeg'};base64,${it.image_base64}`
        img.style.display = 'block'
        panel.querySelector('#ac-status').textContent = `测试成功 · ${it.width}×${it.height} · ${(it.bytes / 1024).toFixed(1)} KB`
      } else {
        panel.querySelector('#ac-status').textContent = data.error || '渲染失败'
      }
    } catch (err) {
      panel.querySelector('#ac-status').textContent = '渲染失败: ' + err
    }
  })

  window.__DSH_AICHAN_APPLY_CONFIG__ = function (nextCfg) {
    if (!nextCfg || typeof nextCfg !== 'object') return
    Object.assign(cfg, nextCfg)
    syncUi()
  }

  window.addEventListener('keydown', (e) => {
    if (e.altKey && e.shiftKey && (e.key === 'A' || e.key === 'a')) {
      panelOpen = !panelOpen
      panel.classList.toggle('open', panelOpen)
      if (panelOpen) loadStatus()
    }
  })

  loadStatus()
})()
