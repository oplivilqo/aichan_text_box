#!/usr/bin/env node
/**
 * AI-Chan TextBox · DSH QQ 聊天通用出图 CLI
 * 供 DSH 中的 DeepSeek Agent 在任意 QQ 聊天插件（dsh-qq / dsh-napcat-bridge / dsh-channel-qq 等）下调用：
 *   node render-cli.mjs --text "你好，我是[DeepSeek]！\n\n很高兴见到你~" --emotion "开心"
 * 输出 JSON：{"ok":true,"files":[{"file_path":"C:\\...\\aichan_deepseek_xxx_1.jpg",...}]}
 * Agent 拿到 file_path 后，直接调用当前已安装的 QQ 插件发图工具发送即可。
 */
import { spawn } from 'node:child_process'
import {
  readConfig,
  writeConfig,
  findServerCommand,
  isServerAlive,
  saveBatchImagesToFiles,
} from '../lib/index.js'

const EMO_TAG_RE = /\s*[<\[【]emo[:：]\s*([^>\]】\s]+)\s*[>\]】]\s*/gi

function parseArgs(argv) {
  const out = {}
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i]
    if (a.startsWith('--')) {
      const k = a.slice(2)
      const v = argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[++i] : 'true'
      out[k] = v
    }
  }
  return out
}

function extractEmotion(raw) {
  let emotion = null
  let m
  EMO_TAG_RE.lastIndex = 0
  while ((m = EMO_TAG_RE.exec(raw)) !== null) {
    emotion = m[1].trim()
  }
  return { text: raw.replace(EMO_TAG_RE, '').trim(), emotion }
}

async function ensureServer(cfg) {
  const baseUrl = String(cfg.serverUrl || 'http://127.0.0.1:5230').replace(/\/+$/, '')
  if (await isServerAlive(baseUrl)) return baseUrl
  if (!cfg.autoStartServer) return null
  const found = findServerCommand(cfg)
  if (!found) return null
  const child = spawn(found.exe, found.args, {
    cwd: found.cwd,
    detached: true,
    stdio: 'ignore',
    windowsHide: true,
  })
  child.unref()
  for (let i = 0; i < 30; i++) {
    await new Promise((r) => setTimeout(r, 250))
    if (await isServerAlive(baseUrl)) return baseUrl
  }
  return null
}

async function main() {
  const args = parseArgs(process.argv.slice(2))
  const cfg = readConfig()

  if (args.status === 'true') {
    const baseUrl = String(cfg.serverUrl || 'http://127.0.0.1:5230').replace(/\/+$/, '')
    const alive = await isServerAlive(baseUrl)
    console.log(JSON.stringify({ ok: true, enabled: !!cfg.enabled, server_online: alive, config: cfg }))
    return
  }

  if (!cfg.enabled && args.force !== 'true') {
    console.log(JSON.stringify({ ok: false, disabled: true, message: 'AI-Chan TextBox 当前在 DSH 设置面板中处于关闭状态，请直接发纯文本。' }))
    return
  }

  const rawText = String(args.text || '').replace(/\\n/g, '\n')
  const { text, emotion: tagEmo } = extractEmotion(rawText)
  if (!text) {
    console.log(JSON.stringify({ ok: false, error: '缺少 --text 参数' }))
    process.exit(1)
  }

  if (cfg.skipCodeBlock && text.includes('```')) {
    console.log(JSON.stringify({ ok: false, skipped_code_block: true, text }))
    return
  }

  const baseUrl = await ensureServer(cfg)
  if (!baseUrl) {
    console.log(JSON.stringify({ ok: false, error: '无法连接或自动拉起本地 AI-Chan 渲染服务 (127.0.0.1:5230)' }))
    process.exit(1)
  }

  const charId = args.character || cfg.character || 'deepseek'
  const emotion = args.emotion || tagEmo || undefined
  let bgNum = args.background ? Number(args.background) : (cfg.backgroundNumber || 1)
  if (cfg.bgRotation && !args.background) {
    bgNum = (bgNum % 35) + 1
    cfg.backgroundNumber = bgNum
    writeConfig(cfg)
  }

  const payload = {
    text,
    character: charId,
    background_number: bgNum,
    emotion,
    use_sentiment: !!cfg.sentimentEnabled,
    image_format: cfg.imageFormat || 'jpeg',
    quality: Number(cfg.quality || 85),
    max_width: Number(cfg.maxWidth || 959),
    max_units: Number(cfg.maxUnits || 42),
    max_bubbles: Number(cfg.maxBubbles || 4),
    merge_vertical: args.merge !== undefined ? args.merge === 'true' : !!cfg.mergeBatch,
    temporary_override: true,
  }

  const resp = await fetch(`${baseUrl}/api/render_batch`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  })
  const data = await resp.json()
  if (!data || !data.ok) {
    console.log(JSON.stringify({ ok: false, error: data?.error || '渲染失败' }))
    process.exit(1)
  }
  if (data.skipped_too_long) {
    console.log(JSON.stringify({ ok: false, skipped_too_long: true, text }))
    return
  }

  const files = saveBatchImagesToFiles(data.items || [], charId)
  console.log(JSON.stringify({
    ok: true,
    count: files.length,
    files,
    hint: '请调用你已安装的 QQ 聊天插件发图工具（如 qq_send_image）把上述 file_path 依次发给用户，不要再重复发送相同文字。',
  }))
}

main().catch((err) => {
  console.log(JSON.stringify({ ok: false, error: String(err) }))
  process.exit(1)
})
