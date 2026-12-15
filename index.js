import { execFile } from 'node:child_process'
import { copyFile, mkdir, readFile, stat, writeFile } from 'node:fs/promises'
import { existsSync } from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { randomBytes } from 'node:crypto'

const HERE = path.dirname(fileURLToPath(import.meta.url))
const SCRIPTS = path.join(HERE, 'scripts')
const PS_RUNNER = path.join(SCRIPTS, 'run-jsx.ps1')
const PAINT_RUNNER = path.join(SCRIPTS, 'paint-runner.ps1')
const DEFAULT_PAINT_EXE = path.join(os.homedir(), '.dsh', 'skills', 'photoshop-pencil', 'scripts', 'Paint.exe')
const DEFAULT_VAR_PAINT_EXE = path.join(os.homedir(), '.dsh', 'skills', 'photoshop-pencil', 'scripts', 'PaintVar.exe')
const BUNDLED_VAR_PAINT_EXE = path.join(SCRIPTS, 'PaintVar.exe')
const POWERSHELL = 'powershell.exe'

// Local bundles are linked from outside the profile; keep the plugin self-contained
// by using the plain tool-definition shape accepted by ctx.tools.register.
const defineTool = (definition) => definition

const BASE_HELP =
  'Controls the desktop Adobe Photoshop on this Windows machine through COM/ExtendScript. ' +
  'Photoshop must already be running. ExtendScript return values come back as text; ExtendScript is ES3 with no JSON global, so build any structured string manually. ' +
  'Prefer run_jsx for operations not covered by the named actions, and photoshop_replay to re-draw a saved .pspaint/.json stroke plan.'

function fail(message) {
  return { ok: false, text: String(message) }
}

function clip(text, max = 12000) {
  const s = String(text ?? '')
  if (s.length <= max) return s
  return `${s.slice(0, max)}\n...[truncated ${s.length - max} chars]`
}

const OUTPUT = {
  schema: {
    type: 'object',
    additionalProperties: false,
    required: ['ok', 'text'],
    properties: {
      ok: { type: 'boolean' },
      text: { type: 'string' },
      psd: { type: 'string' },
      png: { type: 'string' },
      batches: { type: 'number' },
      strokes: { type: 'number' },
      elapsedMs: { type: 'number' },
      replayDir: { type: 'string' },
      logTail: { type: 'string' },
    },
  },
  render: (_args, v) => [{ type: 'text', text: v.text }],
}

function runFile(file, args, options = {}) {
  return new Promise((resolve) => {
    execFile(file, args, {
      windowsHide: true,
      encoding: 'utf8',
      maxBuffer: 32 * 1024 * 1024,
      timeout: options.timeoutMs ?? 0,
      ...options,
    }, (error, stdout, stderr) => {
      resolve({ code: error ? (typeof error.code === 'number' ? error.code : 1) : 0, stdout: stdout ?? '', stderr: stderr ?? '', error: error ?? null })
    })
  })
}

async function runJsx(code, timeoutMs = 10 * 60 * 1000) {
  const dir = path.join(os.tmpdir(), 'dsh-photoshop-jsx')
  await mkdir(dir, { recursive: true })
  const file = path.join(dir, `script-${Date.now()}-${randomBytes(3).toString('hex')}.jsx`)
  await writeFile(file, code, 'utf8')
  const r = await runFile(POWERSHELL, ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', PS_RUNNER, '-ScriptPath', file], { timeoutMs })
  if (r.code !== 0) {
    const msg = (r.stderr || r.stdout || (r.error && r.error.message) || 'Photoshop did not answer').trim()
    return fail(msg)
  }
  return { ok: true, text: r.stdout ?? '', data: null }
}

function resolveExe(config, variable) {
  const explicit = (config && config.paintExe) || process.env.PS_PAINT_EXE
  if (explicit) return explicit
  // Prefer the engine bundled with this plugin. PaintVar.exe is a drop-in
  // superset of Paint.exe: it replays uniform [x, y] plans and variable-width
  // [x, y, width] plans, so a fresh install needs no separate skill.
  if (existsSync(BUNDLED_VAR_PAINT_EXE)) return BUNDLED_VAR_PAINT_EXE
  // Fall back to engines installed by the optional photoshop-pencil skill.
  if (variable && existsSync(DEFAULT_VAR_PAINT_EXE)) return DEFAULT_VAR_PAINT_EXE
  return DEFAULT_PAINT_EXE
}

// Executables started directly from a sandboxed workspace can inherit a restricted
// process view on Windows (Process.GetProcessesByName("Photoshop") comes back empty).
// The bundled engine must therefore run from a neutral cache directory, together
// with its paint.jsx companion; engines installed outside the workspace are used as-is.
async function stageBundledEngine(exe) {
  const resolved = path.resolve(exe)
  if (resolved !== path.resolve(BUNDLED_VAR_PAINT_EXE)) return exe
  const dir = path.join(os.tmpdir(), 'dsh-photoshop-engine')
  await mkdir(dir, { recursive: true })
  const staged = path.join(dir, path.basename(resolved))
  await copyFile(resolved, staged)
  const companion = path.join(SCRIPTS, 'paint.jsx')
  if (existsSync(companion)) await copyFile(companion, path.join(dir, 'paint.jsx'))
  return staged
}

function isVariablePlan(plan) {
  if (plan.engine && /var/i.test(String(plan.engine))) return true
  for (const b of plan.batches) {
    for (const s of (Array.isArray(b.strokes) ? b.strokes : [])) {
      if (!Array.isArray(s)) continue
      const w0 = s.length && s[0].length >= 3 ? s[0][2] : (b.size ?? 1)
      for (const p of s) {
        if (Array.isArray(p) && p.length >= 3 && Math.abs(p[2] - w0) >= 0.25) return true
      }
    }
  }
  return false
}

function expandHome(p) {
  if (!p) return p
  if (p === '~') return os.homedir()
  if (p.startsWith('~/') || p.startsWith('~\\')) return path.join(os.homedir(), p.slice(2))
  return p
}

function resolvePath(p) {
  return path.resolve(process.cwd(), expandHome(String(p)))
}

const infoTool = defineTool({
  name: 'photoshop_info',
  description: 'Read the running Photoshop version, open documents (name, width, height, layer count) and the active document.',
  parameters: {},
  output: OUTPUT,
  async execute() {
    const code = `(function(){
      function esc(s) {
        s = String(s);
        var out = '';
        for (var k = 0; k < s.length; k++) {
          var c = s.charAt(k);
          if (c === '"' || c === '\\\\') out += '\\\\' + c;
          else if (c === '\\n') out += '\\\\n';
          else if (c === '\\r') out += '\\\\r';
          else out += c;
        }
        return '"' + out + '"';
      }
      var docs = [];
      for (var i = 0; i < app.documents.length; i++) {
        var d = app.documents[i];
        docs.push('{"name":' + esc(d.name) + ',"width":' + d.width.as('px') + ',"height":' + d.height.as('px') + ',"layers":' + d.layers.length + ',"active":' + (d === app.activeDocument) + '}');
      }
      return '{"version":' + esc(app.version) + ',"documents":[' + docs.join(',') + ']}';
    })()`
    const r = await runJsx(code, 60000)
    if (!r.ok) return r
    let data = null
    try { data = JSON.parse(r.text) } catch {}
    if (!data) return { ok: true, text: r.text }
    const lines = [`Photoshop ${data.version}`, `${data.documents.length} document(s) open`]
    for (const d of data.documents) lines.push(`- ${d.active ? '* ' : ''}${d.name} (${d.width}x${d.height}, ${d.layers} layer${d.layers === 1 ? '' : 's'})`)
    return { ok: true, text: lines.join('\n') }
  },
})

const doTool = defineTool({
  name: 'photoshop_do',
  description: BASE_HELP,
  parameters: {
    action: {
      type: 'string',
      enum: ['run_jsx', 'open', 'zoom', 'fit', 'close', 'save_png'],
      required: true,
      description: 'run_jsx executes ExtendScript; open opens a file; zoom sets the active document zoom (0.05-8) and centers it; fit fits the active document on screen; close closes the active document without saving; save_png writes the active document to a PNG file.',
    },
    code: { type: 'string', description: 'run_jsx: ExtendScript source. Takes precedence over file.' },
    file: { type: 'string', description: 'run_jsx: path to a .jsx file; open/save_png: image or file path.' },
    zoom: { type: 'number', description: 'zoom: target zoom factor, e.g. 0.9.' },
    maxChars: { type: 'integer', description: 'run_jsx: maximum characters of the returned value to include (default 12000).' },
  },
  output: OUTPUT,
  async execute(args) {
    if (args.action === 'run_jsx') {
      let code = args.code
      if (!code && args.file) {
        const f = resolvePath(args.file)
        try { code = await readFile(f, 'utf8') } catch (e) { return fail(`cannot read ${f}: ${e.message}`) }
      }
      if (!code || !code.trim()) return fail('run_jsx needs code or file')
      const r = await runJsx(code)
      if (!r.ok) return r
      return { ok: true, text: args.maxChars ? clip(r.text, args.maxChars) : clip(r.text) }
    }
    if (args.action === 'open') {
      if (!args.file) return fail('open needs file')
      const f = resolvePath(args.file)
      const code = `(function(){
        var f = new File(${JSON.stringify(f)});
        if (!f.exists) throw new Error('File not found: ' + f.fsName);
        var d = app.open(f);
        return d.name + ' (' + d.width.as('px') + 'x' + d.height.as('px') + ', ' + d.layers.length + ' layers)';
      })()`
      const r = await runJsx(code, 120000)
      if (!r.ok) return r
      return { ok: true, text: `Opened ${f}: ${r.text}` }
    }
    if (args.action === 'zoom') {
      if (typeof args.zoom !== 'number' || !(args.zoom >= 0.05 && args.zoom <= 8)) return fail('zoom must be a number between 0.05 and 8')
      const z = args.zoom
      const code = `(function(){
        if (!app.documents.length) throw new Error('No open document');
        var doc = app.activeDocument;
        var z = ${z};
        var desc = new ActionDescriptor();
        desc.putDouble(stringIDToTypeID('x'), doc.width.as('px') * 0.5 * z / 1.5);
        desc.putDouble(stringIDToTypeID('y'), doc.height.as('px') * 0.5 * z / 1.5);
        desc.putDouble(stringIDToTypeID('z'), z);
        desc.putBoolean(stringIDToTypeID('resize'), false);
        desc.putBoolean(stringIDToTypeID('animate'), false);
        executeAction(stringIDToTypeID('setPanZoom'), desc, DialogModes.NO);
        return 'zoom=' + z;
      })()`
      const r = await runJsx(code)
      if (!r.ok) return r
      return { ok: true, text: `Active document ${r.text}` }
    }
    if (args.action === 'fit') {
      const code = `(function(){
        if (!app.documents.length) throw new Error('No open document');
        app.runMenuItem(stringIDToTypeID('fitOnScreen'));
        return 'fit on screen';
      })()`
      const r = await runJsx(code)
      if (!r.ok) return r
      return { ok: true, text: 'Active document fitted on screen' }
    }
    if (args.action === 'close') {
      const code = `(function(){
        if (!app.documents.length) return 'no open document';
        var d = app.activeDocument;
        var n = d.name;
        d.close(SaveOptions.DONOTSAVECHANGES);
        return 'closed ' + n;
      })()`
      const r = await runJsx(code)
      if (!r.ok) return r
      return { ok: true, text: r.text }
    }
    if (args.action === 'save_png') {
      if (!args.file) return fail('save_png needs file')
      const f = resolvePath(args.file)
      const code = `(function(){
        if (!app.documents.length) throw new Error('No open document');
        var d = app.activeDocument;
        var f = new File(${JSON.stringify(f)});
        f.parent.create();
        var opt = new PNGSaveOptions();
        opt.compression = 6;
        opt.interlaced = false;
        d.saveAs(f, opt, true, Extension.LOWERCASE);
        return f.fsName + ' exists=' + f.exists;
      })()`
      const r = await runJsx(code, 120000)
      if (!r.ok) return r
      return { ok: true, text: `Saved PNG: ${f}` }
    }
    return fail(`unknown action: ${args.action}`)
  },
})

const replayTool = defineTool({
  name: 'photoshop_replay',
  description:
    'Replay a saved Photoshop brush-stroke plan (.pspaint or Paint.exe JSON: title, width, height, layer, zoom, speed, batches of brush/color/size/strokes) ' +
    'on the running Photoshop by physically dragging the brushes with the bundled engine (PaintVar.exe, a drop-in superset of Paint.exe). ' +
    'A stroke point is [x, y] or [x, y, width]; when any point carries a per-point width, the brush diameter is ramped along the stroke between those widths. ' +
    'Each replay runs in a fresh uniquely-named copy, so existing output files are never overwritten, and produces a layered .psd plus a .png. ' +
    'A full painting can take several minutes; the call returns when the replay finishes.',
  parameters: {
    file: { type: 'string', required: true, description: 'Path to the .pspaint / .json stroke plan to reproduce.' },
    outputDir: { type: 'string', description: 'Directory for the replayed .psd and .png (default: the plan file\'s directory).' },
    zoom: { type: 'number', description: 'Optional zoom override (0.05-8); omit to use the plan zoom.' },
    speed: { type: 'number', description: 'Optional speed override (0.35-2); omit to use the plan speed.' },
    timeoutMinutes: { type: 'integer', description: 'Maximum minutes to wait for the replay (default 180).' },
    savePsd: { type: 'boolean', description: 'Keep the layered PSD (default true).' },
    savePng: { type: 'boolean', description: 'Keep the PNG (default true).' },
  },
  output: OUTPUT,
  timeoutMs: 3 * 60 * 60 * 1000,
  async execute(args) {
    const file = resolvePath(args.file)
    let plan
    try {
      plan = JSON.parse(await readFile(file, 'utf8'))
    } catch (e) {
      return fail(`cannot read stroke plan ${file}: ${e.message}`)
    }
    if (!plan || !Array.isArray(plan.batches) || plan.batches.length === 0) return fail('stroke plan has no batches')
    if (!plan.width || !plan.height) return fail('stroke plan needs width and height')
    const variable = isVariablePlan(plan)
    let exe
    try {
      exe = await stageBundledEngine(resolveExe(args._config, variable))
    } catch (e) {
      return fail(`cannot prepare the bundled painting engine: ${e.message}`)
    }
    if (!existsSync(exe)) {
      return fail(variable
        ? `variable-width engine PaintVar.exe not found at ${exe}; reinstall the plugin bundle, install the photoshop-pencil skill, or set PS_PAINT_EXE/paintExe`
        : `no painting engine found at ${exe}; reinstall the plugin bundle, install the photoshop-pencil skill, or set PS_PAINT_EXE/paintExe`)
    }
    if (variable && /paint\.exe$/i.test(path.basename(exe))) {
      return fail(`this plan uses variable brush widths per point ([x, y, width]) but PS_PAINT_EXE/paintExe points to Paint.exe; point it to PaintVar.exe or leave it unset to auto-select the bundled engine`)
    }
    if (typeof args.zoom === 'number') plan.zoom = Math.max(0.05, Math.min(8, args.zoom))
    if (typeof args.speed === 'number') plan.speed = Math.max(0.35, Math.min(2, args.speed))
    const strokes = plan.batches.reduce((n, b) => n + (Array.isArray(b.strokes) ? b.strokes.length : 0), 0)
    const stamp = new Date().toISOString().replace(/[-:T]/g, '').slice(0, 14)
    const stem = `replay-${stamp}-${randomBytes(2).toString('hex')}`
    // Paint.exe refuses to open a second document with the same title, so every
    // replay gets a unique title (<= 80 chars, the Paint.exe limit).
    const baseTitle = String(plan.title || 'Photoshop Replay').slice(0, 56)
    plan.title = `${baseTitle} (${stem.slice(-6)})`.slice(0, 80)
    const tmp = path.join(os.tmpdir(), 'dsh-photoshop-replay', stem)
    await mkdir(tmp, { recursive: true })
    const planPath = path.join(tmp, `${stem}.json`)
    await writeFile(planPath, JSON.stringify(plan), 'utf8')
    const timeoutMs = Math.max(1, args.timeoutMinutes ?? 180) * 60 * 1000
    const started = Date.now()
    const r = await runFile(POWERSHELL, ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', PAINT_RUNNER, '-Plan', planPath, '-Exe', exe, '-Mode', '--drag'], { timeoutMs })
    const elapsedMs = Date.now() - started
    const logTail = clip([r.stdout, r.stderr].filter(Boolean).join('\n'), 4000)
    if (r.code !== 0 || /STOP after/.test(r.stdout + r.stderr)) {
      return fail(`replay failed (exit ${r.code}, ${Math.round(elapsedMs / 1000)}s)\\n${logTail}`)
    }
    const outDir = args.outputDir ? resolvePath(args.outputDir) : path.dirname(file)
    await mkdir(outDir, { recursive: true })
    const srcPsd = path.join(tmp, `${stem}.psd`)
    const srcPng = path.join(tmp, `${stem}.png`)
    const finalPsd = path.join(outDir, `${stem}.psd`)
    const finalPng = path.join(outDir, `${stem}.png`)
    const keepPsd = args.savePsd !== false
    const keepPng = args.savePng !== false
    let psd = null
    let png = null
    if (keepPsd && existsSync(srcPsd)) { await copyFile(srcPsd, finalPsd); psd = finalPsd }
    if (keepPng && existsSync(srcPng)) { await copyFile(srcPng, finalPng); png = finalPng }
    const title = plan.title || stem
    const lines = [
      `Replayed "${title}": ${plan.batches.length} batches, ${strokes} strokes in ${(elapsedMs / 1000).toFixed(1)}s.`,
      variable ? `Variable-width plan: replayed with ${path.basename(exe)}.` : null,
      psd ? `PSD: ${psd}` : null,
      png ? `PNG: ${png}` : null,
      `Replay folder: ${tmp}`,
    ].filter(Boolean)
    return { ok: true, text: lines.join('\n'), ...(psd ? { psd } : {}), ...(png ? { png } : {}), batches: plan.batches.length, strokes, elapsedMs, replayDir: tmp, logTail }
  },
})

export const inject = ['tools']

export function apply(ctx, config) {
  // Keep the plugin config reachable from tools without changing their JSON schema.
  for (const def of [infoTool, doTool, replayTool]) {
    if (def === replayTool) {
      const orig = def.execute
      def.execute = (args, exec) => orig({ ...args, _config: config }, exec)
    }
    ctx.tools.register(def)
  }
}
