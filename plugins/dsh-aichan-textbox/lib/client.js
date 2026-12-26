window.__ModuleLoader__.load({
  id: 'dsh-aichan-textbox',
  factory: (require) => {
    var module = { exports: {} }
    var exports = module.exports
    Object.defineProperty(exports, Symbol.toStringTag, { value: 'Module' })

    const React = require('react')
    const h = React.createElement
    const { useState, useEffect, useCallback } = React

    const STYLE_ID = 'dsh-aichan-native-settings-css'
    function ensureStyles() {
      if (typeof document === 'undefined' || document.getElementById(STYLE_ID)) return
      const el = document.createElement('style')
      el.id = STYLE_ID
      el.textContent = `
        .ac-native-root {
          display: flex; flex-direction: column; gap: 12px;
          color: var(--dsw-alias-label-primary, inherit);
          font-size: 13px; line-height: 1.5;
        }
        .ac-native-card {
          border: 1px solid var(--dsw-alias-border-l2, rgba(128,128,128,0.22));
          border-radius: 10px; padding: 14px;
          background: var(--dsw-alias-bg-layer-1, rgba(128,128,128,0.04));
          display: flex; flex-direction: column; gap: 10px;
        }
        .ac-native-head {
          display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap;
        }
        .ac-native-title { margin: 0; font-size: 15px; font-weight: 600; }
        .ac-native-notice {
          border: 1px solid rgba(234, 126, 168, 0.35);
          background: rgba(234, 126, 168, 0.08);
          border-radius: 8px; padding: 8px 10px; font-size: 12px;
        }
        .ac-native-row { display: flex; gap: 10px; align-items: flex-end; flex-wrap: wrap; }
        .ac-native-col { flex: 1; min-width: 150px; display: flex; flex-direction: column; gap: 4px; }
        .ac-native-lbl { font-size: 12px; color: var(--dsw-alias-label-secondary, #888); }
        .ac-native-input {
          width: 100%; box-sizing: border-box;
          background: var(--dsw-alias-bg-layer-2, rgba(128,128,128,0.08));
          color: var(--dsw-alias-label-primary, inherit);
          border: 1px solid var(--dsw-alias-border-l2, rgba(128,128,128,0.28));
          border-radius: 7px; padding: 6px 9px; font-size: 13px; font-family: inherit;
        }
        .ac-native-range { width: 100%; accent-color: #ea7ea8; cursor: pointer; }
        .ac-native-checks { display: flex; gap: 14px; flex-wrap: wrap; align-items: center; }
        .ac-native-chk { display: inline-flex; align-items: center; gap: 6px; cursor: pointer; user-select: none; }
        .ac-native-btn {
          background: #d96b96; color: #fff; border: none; border-radius: 7px;
          padding: 7px 13px; font-size: 12px; font-weight: 600; cursor: pointer;
        }
        .ac-native-btn.sub {
          background: var(--dsw-alias-bg-layer-2, rgba(128,128,128,0.14));
          color: var(--dsw-alias-label-primary, inherit);
          border: 1px solid var(--dsw-alias-border-l2, rgba(128,128,128,0.28));
        }
        .ac-native-btn:hover { filter: brightness(1.08); }
        .ac-native-details {
          border: 1px solid var(--dsw-alias-border-l2, rgba(128,128,128,0.22));
          border-radius: 8px; padding: 9px 11px;
        }
        .ac-native-details summary { cursor: pointer; font-size: 12px; color: var(--dsw-alias-label-secondary, #888); }
        .ac-native-status { font-size: 12px; color: #ea7ea8; }
        .ac-native-preview { width: 100%; max-width: 640px; border-radius: 8px; display: block; margin-top: 4px; }
      `
      document.head.appendChild(el)
    }

    const FALLBACK_CFG = {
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
    }

    function AiChanBundleConfig() {
      ensureStyles()
      const [cfg, setCfg] = useState(FALLBACK_CFG)
      const [server, setServer] = useState(null)
      const [cliPath, setCliPath] = useState('')
      const [status, setStatus] = useState('正在读取本地渲染服务状态...')
      const [previewSrc, setPreviewSrc] = useState('')
      const [aiKeyDraft, setAiKeyDraft] = useState('')

      const refresh = useCallback(async () => {
        try {
          const r = await fetch('/dsh-aichan/status.json')
          const data = await r.json()
          if (data.config) {
            setCfg((prev) => Object.assign({}, prev, data.config))
            if (typeof window.__DSH_AICHAN_APPLY_CONFIG__ === 'function') {
              window.__DSH_AICHAN_APPLY_CONFIG__(data.config)
            }
          }
          if (data.cli_path) setCliPath(data.cli_path)
          if (data.online && data.server) {
            setServer(data.server)
            setStatus(`本地渲染服务在线 · ${data.server.characters.length} 角色 / ${data.server.background_count} 背景`)
          } else {
            setStatus('本地渲染服务未运行（启用或出图时将自动静默拉起）')
          }
        } catch (err) {
          setStatus('读取状态失败：' + String(err))
        }
      }, [])

      useEffect(() => { refresh() }, [refresh])

      const savePatch = useCallback(async (patch) => {
        setCfg((prev) => {
          const next = Object.assign({}, prev, patch)
          if (typeof window.__DSH_AICHAN_APPLY_CONFIG__ === 'function') {
            window.__DSH_AICHAN_APPLY_CONFIG__(next)
          }
          return next
        })
        try {
          const r = await fetch('/dsh-aichan/config.json', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(patch),
          })
          const data = await r.json()
          if (data && data.ok && data.config) {
            setCfg((prev) => Object.assign({}, prev, data.config))
            if (typeof window.__DSH_AICHAN_APPLY_CONFIG__ === 'function') {
              window.__DSH_AICHAN_APPLY_CONFIG__(data.config)
            }
            setStatus('配置已保存')
          }
        } catch (err) {
          setStatus('保存失败：' + String(err))
        }
      }, [])

      const copyGuide = useCallback(async () => {
        const guide =
          `当我们在 QQ 里聊天时，请用 AI-Chan TextBox 生成 Galgame 文本框图片来回复我：\n` +
          `1. 先运行本地出图命令：node "${cliPath || 'render-cli.mjs'}" --text "<你的回复内容>" --emotion "<情绪>"\n` +
          `2. 拿到返回的 JSON 中 files 里的每个 file_path 后，直接调用你已安装的 QQ 聊天插件发图工具（如 qq_send_image）依次把图片发给我，无需再重复发文字。\n` +
          `3. 台词与情绪规范：${cfg.promptText || ''}`
        try {
          await navigator.clipboard.writeText(guide)
          setStatus('已复制 QQ 对话出图指令，可直接粘贴进 DSH 人设或发给 DeepSeek')
        } catch {
          setStatus('复制失败，请检查剪贴板权限')
        }
      }, [cliPath, cfg.promptText])

      const renderTest = useCallback(async () => {
        setStatus('正在渲染测试图...')
        try {
          const r = await fetch('/dsh-aichan/render_batch.json', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
              text: '你好，DSH 插件设置页[直连测试]成功啦！',
              emotion: '开心',
              max_width: Math.max(cfg.maxWidth || 959, 1280),
              quality: Math.max(cfg.quality || 85, 92),
            }),
          })
          const data = await r.json()
          if (data && data.ok && Array.isArray(data.items) && data.items.length > 0) {
            const it = data.items[0]
            setPreviewSrc(`data:${it.mime_type || 'image/jpeg'};base64,${it.image_base64}`)
            setStatus(`测试成功 · ${it.width}×${it.height} · ${(it.bytes / 1024).toFixed(1)} KB`)
          } else {
            setStatus((data && data.error) || '渲染失败')
          }
        } catch (err) {
          setStatus('渲染失败：' + String(err))
        }
      }, [cfg.maxWidth, cfg.quality])

      const widthVal = Number(cfg.maxWidth || 959)
      const heightVal = Math.max(1, Math.round(widthVal * 854 / 2560))
      const chars = (server && server.characters) || [
        { id: 'deepseek', name: 'DeepSeek' },
        { id: 'gemini', name: 'Gemini' },
        { id: 'claude', name: '克劳德' },
        { id: 'gpt', name: 'Chat GPT' },
        { id: 'kimi', name: 'Kimi' },
        { id: 'glm', name: 'GLM' },
        { id: 'qwen', name: '千问' },
        { id: 'doubao', name: '豆包' },
      ]
      const bgs = (server && server.backgrounds) || [{ number: cfg.backgroundNumber || 1, name: `背景 #${cfg.backgroundNumber || 1}` }]

      return h('div', { className: 'ac-native-root' },
        h('div', { className: 'ac-native-card' },
          h('div', { className: 'ac-native-head' },
            h('h3', { className: 'ac-native-title' }, 'AI-Chan TextBox · 插件设置'),
            h('div', { className: 'ac-native-checks' },
              h('label', { className: 'ac-native-chk' },
                h('input', {
                  type: 'checkbox',
                  checked: !!cfg.enabled,
                  onChange: (e) => savePatch({ enabled: e.target.checked }),
                }),
                '启用文本框出图'
              ),
              h('label', { className: 'ac-native-chk', title: '关闭时界面无任何悬浮按钮，随时可回本插件详情页调整配置' },
                h('input', {
                  type: 'checkbox',
                  checked: !!cfg.showFab,
                  onChange: (e) => savePatch({ showFab: e.target.checked }),
                }),
                '显示右上角悬浮小图标'
              )
            )
          ),

          h('div', { className: 'ac-native-notice' },
            h('b', null, '前置说明：'),
            '本插件为附加功能插件，仅负责渲染 Galgame 文本框图片，需搭配任意已安装的 DSH QQ 聊天插件（如 dsh-qq / dsh-napcat-bridge / dsh-channel-qq 等）发图使用。'
          ),

          h('div', { className: 'ac-native-row' },
            h('div', { className: 'ac-native-col' },
              h('label', { className: 'ac-native-lbl' }, '默认 AI 娘角色'),
              h('select', {
                className: 'ac-native-input',
                value: cfg.character || 'deepseek',
                onChange: (e) => savePatch({ character: e.target.value }),
              }, chars.map((c) => h('option', { key: c.id, value: c.id }, `${c.name} (${c.id})`)))
            ),
            h('div', { className: 'ac-native-col' },
              h('label', { className: 'ac-native-lbl' }, '背景场景'),
              h('select', {
                className: 'ac-native-input',
                value: String(cfg.backgroundNumber || 1),
                onChange: (e) => savePatch({ backgroundNumber: Number(e.target.value) }),
              }, bgs.map((b) => h('option', { key: b.number, value: String(b.number) }, `${String(b.number).padStart(2, '0')} - ${b.name}`)))
            )
          ),

          h('div', { className: 'ac-native-checks' },
            h('label', { className: 'ac-native-chk' },
              h('input', { type: 'checkbox', checked: !!cfg.bgRotation, onChange: (e) => savePatch({ bgRotation: e.target.checked }) }),
              '背景轮换'
            ),
            h('label', { className: 'ac-native-chk' },
              h('input', { type: 'checkbox', checked: !!cfg.exprRotation, onChange: (e) => savePatch({ exprRotation: e.target.checked }) }),
              '表情轮换'
            ),
            h('label', { className: 'ac-native-chk' },
              h('input', { type: 'checkbox', checked: !!cfg.mergeBatch, onChange: (e) => savePatch({ mergeBatch: e.target.checked }) }),
              '多段拼图'
            ),
            h('label', { className: 'ac-native-chk' },
              h('input', { type: 'checkbox', checked: !!cfg.skipCodeBlock, onChange: (e) => savePatch({ skipCodeBlock: e.target.checked }) }),
              '跳过代码块'
            )
          ),

          h('div', { className: 'ac-native-row' },
            h('div', { className: 'ac-native-col' },
              h('label', { className: 'ac-native-lbl' }, '输出格式'),
              h('select', {
                className: 'ac-native-input',
                value: cfg.imageFormat || 'jpeg',
                onChange: (e) => savePatch({ imageFormat: e.target.value }),
              },
                h('option', { value: 'jpeg' }, 'JPEG（推荐）'),
                h('option', { value: 'webp' }, 'WebP'),
                h('option', { value: 'png' }, 'PNG（无损）')
              )
            ),
            h('div', { className: 'ac-native-col' },
              h('label', { className: 'ac-native-lbl' }, '单张字数上限'),
              h('input', {
                className: 'ac-native-input',
                type: 'number', min: 14, max: 120,
                value: cfg.maxUnits || 42,
                onChange: (e) => savePatch({ maxUnits: Math.max(14, Number(e.target.value) || 42) }),
              })
            ),
            h('div', { className: 'ac-native-col' },
              h('label', { className: 'ac-native-lbl' }, '最多连发张数'),
              h('input', {
                className: 'ac-native-input',
                type: 'number', min: 1, max: 8,
                value: cfg.maxBubbles || 4,
                onChange: (e) => savePatch({ maxBubbles: Math.max(1, Number(e.target.value) || 4) }),
              })
            )
          ),

          h('div', { className: 'ac-native-row' },
            h('div', { className: 'ac-native-col' },
              h('label', { className: 'ac-native-lbl' }, `画质质量 (q)：${cfg.quality || 85}`),
              h('input', {
                className: 'ac-native-range',
                type: 'range', min: 40, max: 100, step: 1,
                value: cfg.quality || 85,
                onChange: (e) => setCfg((prev) => Object.assign({}, prev, { quality: Number(e.target.value) })),
                onMouseUp: (e) => savePatch({ quality: Number(e.target.value) }),
                onTouchEnd: (e) => savePatch({ quality: Number(e.target.value) }),
              })
            ),
            h('div', { className: 'ac-native-col' },
              h('label', { className: 'ac-native-lbl' }, `分辨率：${widthVal}×${heightVal}`),
              h('input', {
                className: 'ac-native-range',
                type: 'range', min: 640, max: 2560, step: 1,
                value: widthVal,
                onChange: (e) => setCfg((prev) => Object.assign({}, prev, { maxWidth: Number(e.target.value) })),
                onMouseUp: (e) => savePatch({ maxWidth: Number(e.target.value) }),
                onTouchEnd: (e) => savePatch({ maxWidth: Number(e.target.value) }),
              })
            )
          ),

          h('div', { className: 'ac-native-col' },
            h('label', { className: 'ac-native-lbl' }, '提示词'),
            h('textarea', {
              className: 'ac-native-input',
              rows: 3,
              value: cfg.promptText || '',
              onChange: (e) => setCfg((prev) => Object.assign({}, prev, { promptText: e.target.value })),
              onBlur: (e) => savePatch({ promptText: e.target.value }),
            })
          ),

          h('div', { className: 'ac-native-row' },
            h('button', { type: 'button', className: 'ac-native-btn', onClick: copyGuide }, '复制 QQ 对话出图指令'),
            h('button', { type: 'button', className: 'ac-native-btn sub', onClick: renderTest }, '渲染测试图'),
            h('button', { type: 'button', className: 'ac-native-btn sub', onClick: refresh }, '刷新服务状态')
          ),

          previewSrc ? h('img', { className: 'ac-native-preview', src: previewSrc, alt: '测试预览图' }) : null,

          h('details', { className: 'ac-native-details' },
            h('summary', null, '备用：启用外部模型情绪分析（通常无需开启，推荐 AI 自判 <emo:情绪>）'),
            h('div', { style: { marginTop: '10px', display: 'flex', flexDirection: 'column', gap: '8px' } },
              h('label', { className: 'ac-native-chk' },
                h('input', {
                  type: 'checkbox',
                  checked: !!cfg.sentimentEnabled,
                  onChange: (e) => setCfg((prev) => Object.assign({}, prev, { sentimentEnabled: e.target.checked })),
                }),
                '启用外部模型情绪分析'
              ),
              h('div', { className: 'ac-native-col' },
                h('label', { className: 'ac-native-lbl' }, 'API Base URL'),
                h('input', {
                  className: 'ac-native-input', type: 'text',
                  placeholder: 'https://api.deepseek.com/v1',
                  value: cfg.aiBaseUrl || '',
                  onChange: (e) => setCfg((prev) => Object.assign({}, prev, { aiBaseUrl: e.target.value })),
                })
              ),
              h('div', { className: 'ac-native-col' },
                h('label', { className: 'ac-native-lbl' }, 'API Key'),
                h('input', {
                  className: 'ac-native-input', type: 'password',
                  placeholder: '留空表示不修改',
                  value: aiKeyDraft,
                  onChange: (e) => setAiKeyDraft(e.target.value),
                })
              ),
              h('div', { className: 'ac-native-col' },
                h('label', { className: 'ac-native-lbl' }, '模型名称'),
                h('input', {
                  className: 'ac-native-input', type: 'text',
                  placeholder: 'deepseek-chat',
                  value: cfg.aiModel || '',
                  onChange: (e) => setCfg((prev) => Object.assign({}, prev, { aiModel: e.target.value })),
                })
              ),
              h('div', null,
                h('button', {
                  type: 'button',
                  className: 'ac-native-btn sub',
                  onClick: () => {
                    const patch = {
                      sentimentEnabled: !!cfg.sentimentEnabled,
                      aiBaseUrl: (cfg.aiBaseUrl || '').trim(),
                      aiModel: (cfg.aiModel || '').trim(),
                    }
                    if (aiKeyDraft.trim()) patch.aiApiKey = aiKeyDraft.trim()
                    savePatch(patch)
                  },
                }, '保存外部情绪配置')
              )
            )
          ),

          h('div', { className: 'ac-native-status' }, status)
        )
      )
    }

    const inject = ['slots']

    function apply(ctx) {
      if (typeof window !== 'undefined') window.__DSH_AICHAN_NATIVE_SETTINGS__ = true
      ctx.slots.inject('plugins.bundle.config', () =>
        ctx.slots.register({
          name: 'plugins.bundle.config',
          key: 'dsh-aichan-textbox',
        }, AiChanBundleConfig)
      )
    }

    exports.inject = inject
    exports.apply = apply
    return module.exports
  },
})
