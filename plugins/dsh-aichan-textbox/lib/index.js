import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { spawn } from 'node:child_process'

const PACKAGE_ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const DSH_HOME = process.env.DSH_HOME || path.join(os.homedir(), '.dsh')
const CONFIG_FILE = path.join(DSH_HOME, '.dsh-aichan-textbox.json')
const OUT_TEMP_DIR = path.join(os.tmpdir(), 'aichan_dsh_qq_renders')

const DEFAULT_PROMPT =
  '请用 Galgame 对话框的节奏回复：可以把想说的话分成 1 到 3 段，段与段之间用空行隔开，每段精炼自然、保持在 35 字左右。平时直接用自然白话输出，只有在情绪特别强烈、提到最核心的关键词时，才偶尔用 [词语] 高亮一处；回复最后顺手附一个 <emo:情绪>（可选：平静、开心、喜爱、调皮、害羞、无语、生气、困惑、惊讶、悲伤）。'

export const DEFAULT_CONFIG = {
  enabled: true,
  showFab: false,
  serverUrl: 'http://127.0.0.1:5230',
  autoStartServer: true,
  serverExePath: '',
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
  promptText: DEFAULT_PROMPT,
  sentimentEnabled: false,
  aiBaseUrl: '',
  aiApiKey: '',
  aiModel: '',
  btnPos: { right: 18, top: 76 },
}

const JSON_HEADERS = {
  'Content-Type': 'application/json; charset=utf-8',
  'Cache-Control': 'no-store',
}

const DESKTOP_INJECT_SCRIPT =
  '(function(){try{var d=document.body||document.head||document.documentElement;if(!d)return;' +
  'if(document.getElementById("__dsh_aichan_script"))return;' +
  'var s=document.createElement("script");s.id="__dsh_aichan_script";s.src="/dsh-aichan/client.js";' +
  's.onerror=function(){};d.appendChild(s)}catch(e){}})()'

export function readConfig() {
  try {
    if (fs.existsSync(CONFIG_FILE)) {
      const parsed = JSON.parse(fs.readFileSync(CONFIG_FILE, 'utf-8'))
      if (parsed && typeof parsed === 'object') {
        return Object.assign({}, DEFAULT_CONFIG, parsed)
      }
    }
  } catch {}
  return Object.assign({}, DEFAULT_CONFIG)
}

export function writeConfig(cfg) {
  try {
    fs.mkdirSync(path.dirname(CONFIG_FILE), { recursive: true })
    fs.writeFileSync(CONFIG_FILE, JSON.stringify(cfg, null, 2), 'utf-8')
  } catch {}
}

function readBody(req, maxBytes = 2 * 1024 * 1024) {
  return new Promise((resolve, reject) => {
    const chunks = []
    let total = 0
    req.on('data', (chunk) => {
      total += chunk.length
      if (total > maxBytes) {
        reject(new Error('payload too large'))
        try { req.destroy() } catch {}
        return
      }
      chunks.push(chunk)
    })
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf-8')))
    req.on('error', reject)
  })
}

export function findServerCommand(cfg) {
  let realRoot = PACKAGE_ROOT
  try { realRoot = fs.realpathSync(PACKAGE_ROOT) } catch {}
  const repoRoot = path.resolve(realRoot, '..', '..')
  const candidates = []
  if (cfg.serverExePath) candidates.push(cfg.serverExePath)
  candidates.push(
    path.join(repoRoot, 'release', 'AiChan.Server.exe'),
    path.join(repoRoot, 'AiChan.Server.exe'),
    path.join(repoRoot, 'Manosaba.Server.exe'),
    path.join(repoRoot, 'src-dotnet', 'src', 'Manosaba.Server', 'bin', 'Release', 'net9.0', 'Manosaba.Server.exe'),
    path.join(repoRoot, 'src-dotnet', 'src', 'Manosaba.Server', 'bin', 'Debug', 'net9.0', 'Manosaba.Server.exe'),
  )
  for (const p of candidates) {
    if (p && fs.existsSync(p)) {
      return { exe: p, args: ['--no-browser'], cwd: path.dirname(p) }
    }
  }
  return null
}

export async function isServerAlive(serverUrl) {
  try {
    const ctrl = new AbortController()
    const timer = setTimeout(() => ctrl.abort(), 1200)
    const r = await fetch(`${serverUrl.replace(/\/+$/, '')}/api/health`, { signal: ctrl.signal })
    clearTimeout(timer)
    return r.ok
  } catch {
    return false
  }
}

function cleanupOldTempFiles() {
  try {
    if (!fs.existsSync(OUT_TEMP_DIR)) return
    const now = Date.now()
    for (const name of fs.readdirSync(OUT_TEMP_DIR)) {
      const fp = path.join(OUT_TEMP_DIR, name)
      try {
        const st = fs.statSync(fp)
        if (now - st.mtimeMs > 10 * 60 * 1000) fs.unlinkSync(fp)
      } catch {}
    }
  } catch {}
}

export function saveBatchImagesToFiles(items, charId) {
  fs.mkdirSync(OUT_TEMP_DIR, { recursive: true })
  cleanupOldTempFiles()
  const ts = Date.now()
  const files = []
  for (let i = 0; i < items.length; i++) {
    const it = items[i]
    if (!it || !it.image_base64) continue
    const ext = (it.mime_type || '').includes('png') ? 'png'
      : (it.mime_type || '').includes('webp') ? 'webp' : 'jpg'
    const filePath = path.join(OUT_TEMP_DIR, `aichan_${charId}_${ts}_${i + 1}.${ext}`)
    fs.writeFileSync(filePath, Buffer.from(it.image_base64, 'base64'))
    files.push({
      file_path: filePath,
      width: it.width,
      height: it.height,
      bytes: it.bytes,
      text: it.text,
      merged_count: it.merged_count || 1,
    })
  }
  return files
}

export default {
  name: 'dsh-aichan-textbox',
  apply(root) {
    const disposers = []
    let serverProc = null
    let startingPromise = null

    // ① 第一时间注册桌面端注入行（不等待任何服务，避免竞态）
    disposers.push(root.on('webserver/index-inject', (table) => {
      try {
        if (!Array.isArray(table)) return
        for (const row of table) {
          if (row && typeof row.text === 'string' && row.text.includes('/dsh-aichan/client.js')) return
        }
        table.push({ kind: 'script', placement: 'body', text: DESKTOP_INJECT_SCRIPT })
      } catch {}
    }))

    async function ensureServerRunning(cfg) {
      const baseUrl = String(cfg.serverUrl || 'http://127.0.0.1:5230').replace(/\/+$/, '')
      if (await isServerAlive(baseUrl)) return true
      if (!cfg.autoStartServer) return false
      try {
        const u = new URL(baseUrl)
        if (!['127.0.0.1', 'localhost', '::1'].includes(u.hostname)) return false
      } catch {
        return false
      }
      if (startingPromise) return startingPromise
      startingPromise = (async () => {
        try {
          const found = findServerCommand(cfg)
          if (!found) return false
          const env = Object.assign({}, process.env)
          try {
            const u = new URL(baseUrl)
            if (u.port) env.AICHAN_SERVER_PORT = u.port
            if (u.hostname) env.AICHAN_SERVER_HOST = u.hostname
          } catch {}
          serverProc = spawn(found.exe, found.args, {
            cwd: found.cwd,
            env,
            detached: false,
            stdio: 'ignore',
            windowsHide: true,
          })
          for (let i = 0; i < 30; i++) {
            await new Promise((r) => setTimeout(r, 250))
            if (await isServerAlive(baseUrl)) return true
          }
          return false
        } catch {
          return false
        } finally {
          startingPromise = null
        }
      })()
      return startingPromise
    }

    async function syncExternalAiToServer(cfg) {
      const baseUrl = String(cfg.serverUrl || 'http://127.0.0.1:5230').replace(/\/+$/, '')
      if (!(await isServerAlive(baseUrl))) return
      const params = {
        enabled: !!cfg.sentimentEnabled,
        base_url: cfg.aiBaseUrl || '',
        model: cfg.aiModel || '',
      }
      if (cfg.aiApiKey) params.api_key = cfg.aiApiKey
      try {
        await fetch(`${baseUrl}/api/command`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ action: 'configure_ai', params }),
        })
      } catch {}
    }

    // ② 挂载 WebServer 路由 + 网页端注入
    root.inject(['webServer'], (ctx) => {
      function registerRoute(route) {
        return ctx.webServer.register(route)
      }

      disposers.push(registerRoute({
        kind: 'exact',
        path: '/dsh-aichan/icon.png',
        handler: (req, res) => {
          try {
            const bytes = fs.readFileSync(path.join(PACKAGE_ROOT, 'icon.png'))
            res.writeHead(200, { 'Content-Type': 'image/png', 'Cache-Control': 'public, max-age=3600', 'Content-Length': String(bytes.length) })
            res.end(bytes)
          } catch {
            res.writeHead(404)
            res.end('not found')
          }
        },
      }))

      disposers.push(registerRoute({
        kind: 'exact',
        path: '/dsh-aichan/client.js',
        handler: (req, res) => {
          try {
            const js = fs.readFileSync(path.join(PACKAGE_ROOT, 'assets', 'aichan-dsh.js'), 'utf-8')
            res.writeHead(200, { 'Content-Type': 'application/javascript; charset=utf-8', 'Cache-Control': 'no-store' })
            res.end(js)
          } catch (err) {
            res.writeHead(500, { 'Content-Type': 'text/plain; charset=utf-8' })
            res.end(String(err))
          }
        },
      }))

      disposers.push(registerRoute({
        kind: 'exact',
        path: '/dsh-aichan/config.json',
        handler: async (req, res) => {
          if (req.method === 'POST') {
            try {
              const body = JSON.parse(await readBody(req))
              const next = Object.assign({}, readConfig(), body)
              writeConfig(next)
              if ('sentimentEnabled' in body || 'aiBaseUrl' in body || 'aiApiKey' in body || 'aiModel' in body) {
                syncExternalAiToServer(next)
              }
              res.writeHead(200, JSON_HEADERS)
              res.end(JSON.stringify({ ok: true, config: next }))
            } catch (err) {
              res.writeHead(400, JSON_HEADERS)
              res.end(JSON.stringify({ ok: false, error: String(err) }))
            }
            return
          }
          res.writeHead(200, JSON_HEADERS)
          res.end(JSON.stringify({
            ok: true,
            config: readConfig(),
            cli_path: path.join(PACKAGE_ROOT, 'bin', 'render-cli.mjs'),
          }))
        },
      }))

      disposers.push(registerRoute({
        kind: 'exact',
        path: '/dsh-aichan/status.json',
        handler: async (req, res) => {
          const cfg = readConfig()
          const baseUrl = String(cfg.serverUrl || 'http://127.0.0.1:5230').replace(/\/+$/, '')
          let alive = await isServerAlive(baseUrl)
          if (!alive && cfg.enabled) {
            alive = await ensureServerRunning(cfg)
          }
          if (!alive) {
            res.writeHead(200, JSON_HEADERS)
            res.end(JSON.stringify({ ok: false, online: false, config: cfg, cli_path: path.join(PACKAGE_ROOT, 'bin', 'render-cli.mjs') }))
            return
          }
          try {
            const r = await fetch(`${baseUrl}/api/status`)
            const data = await r.json()
            res.writeHead(200, JSON_HEADERS)
            res.end(JSON.stringify({ ok: true, online: true, server: data, config: cfg, cli_path: path.join(PACKAGE_ROOT, 'bin', 'render-cli.mjs') }))
          } catch (err) {
            res.writeHead(200, JSON_HEADERS)
            res.end(JSON.stringify({ ok: false, online: false, error: String(err), config: cfg }))
          }
        },
      }))

      // 通用出图接口：支持返回 base64 或直接落盘本地 JPG 路径（供任意 DSH QQ 插件发图）
      async function handleBatchRender(req, res, saveFiles) {
        try {
          const cfg = readConfig()
          const baseUrl = String(cfg.serverUrl || 'http://127.0.0.1:5230').replace(/\/+$/, '')
          const alive = await ensureServerRunning(cfg)
          if (!alive) {
            res.writeHead(503, JSON_HEADERS)
            res.end(JSON.stringify({ ok: false, error: 'AI-Chan 渲染服务未启动，请确认 AiChan.Server.exe 可用' }))
            return
          }
          const raw = JSON.parse(await readBody(req))
          const charId = raw.character || cfg.character || 'deepseek'
          let bgNum = raw.background_number || cfg.backgroundNumber || 1
          if (cfg.bgRotation && !raw.background_number) {
            const totalBg = raw.background_count || 35
            bgNum = (bgNum % totalBg) + 1
            cfg.backgroundNumber = bgNum
            writeConfig(cfg)
          }
          const payload = {
            text: String(raw.text || ''),
            character: charId,
            background_number: bgNum,
            emotion: raw.emotion || undefined,
            use_sentiment: raw.use_sentiment !== undefined ? !!raw.use_sentiment : !!cfg.sentimentEnabled,
            image_format: raw.image_format || cfg.imageFormat || 'jpeg',
            quality: Number(raw.quality || cfg.quality || 85),
            max_width: Number(raw.max_width || cfg.maxWidth || 959),
            max_units: Number(raw.max_units || cfg.maxUnits || 42),
            max_bubbles: Number(raw.max_bubbles || cfg.maxBubbles || 4),
            merge_vertical: raw.merge_vertical !== undefined ? !!raw.merge_vertical : !!cfg.mergeBatch,
            temporary_override: true,
          }
          const r = await fetch(`${baseUrl}/api/render_batch`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload),
          })
          const data = await r.json()
          if (saveFiles && data && data.ok && Array.isArray(data.items)) {
            const files = saveBatchImagesToFiles(data.items, charId)
            res.writeHead(200, JSON_HEADERS)
            res.end(JSON.stringify({
              ok: true,
              skipped_too_long: !!data.skipped_too_long,
              count: files.length,
              files,
              instruction: '请直接调用当前已安装的 QQ 聊天插件发图工具（如 qq_send_image）依次发送 files 中的 file_path。',
            }))
            return
          }
          res.writeHead(r.status, JSON_HEADERS)
          res.end(JSON.stringify(data))
        } catch (err) {
          res.writeHead(500, JSON_HEADERS)
          res.end(JSON.stringify({ ok: false, error: String(err) }))
        }
      }

      disposers.push(registerRoute({
        kind: 'exact',
        path: '/dsh-aichan/render_batch.json',
        handler: (req, res) => handleBatchRender(req, res, false),
      }))

      disposers.push(registerRoute({
        kind: 'exact',
        path: '/dsh-aichan/render_to_files.json',
        handler: (req, res) => handleBatchRender(req, res, true),
      }))

      if (typeof ctx.webServer.tapIndex === 'function') {
        disposers.push(ctx.webServer.tapIndex((html) => {
          if (html.includes('/dsh-aichan/client.js')) return html
          const tag = '<script id="__dsh_aichan_script" defer src="/dsh-aichan/client.js"></script>'
          if (html.includes('</body>')) return html.replace('</body>', tag + '</body>')
          return html + tag
        }))
      }
    })

    root.effect(() => () => {
      for (const d of disposers) {
        try { d() } catch {}
      }
      if (serverProc && !serverProc.killed) {
        try { serverProc.kill() } catch {}
        serverProc = null
      }
    })
  },
}
