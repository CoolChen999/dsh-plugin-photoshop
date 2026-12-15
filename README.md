# dsh-plugin-photoshop

一个把 **DeepSeek Harness（DSH）** 接到 Windows 桌面版 **Adobe Photoshop** 的 DSH 插件：可以查询文档、执行 ExtendScript、切换工具与缩放，还能读取保存好的笔触计划，在真实画布上**用鼠标逐笔重放**——包括一条线在绘制过程中自动变粗填满色块、再收细的**平滑变宽笔触**。

![Windows](https://img.shields.io/badge/platform-Windows-0078D6)
![DSH](https://img.shields.io/badge/DSH-%3E%3D0.3.0--rc.2-4D6BFE)
![License](https://img.shields.io/badge/license-MIT-green)

[English](README.en.md) · [完整参考](docs/DETAIL.md) · [示例说明](examples/README.md)

| 原图（参考） | 效果图（Photoshop 重放成品） |
|---|---|
| ![原图](assets/reference.png) | ![效果图](assets/result.png) |

> **展示作品**——右图是在 Photoshop CC 2018 里从一份 `.pspaint` 文件用真实鼠标逐笔重放出来的：8 个颜色批次、1,282 笔、1,871 个变宽线段、约 8.7 万个坐标点、约 3.1 万次笔内鼠标移动，耗时约 13 分钟。计划与成品在 [`examples/showcase/`](examples/showcase/)，完整录屏和 PSD/PNG 放在 GitHub Release 附件中。

## 功能特性

- **`photoshop_info`** —— 读取 Photoshop 版本和所有打开的文档（名称、尺寸、活动文档、图层数）。
- **`photoshop_do`** —— 支持 `run_jsx`、`open`、`zoom`、`fit`、`close`、`save_png` 这些固定动作，也可以通过 ExtendScript/COM 桥执行任意 ExtendScript。
- **`photoshop_replay`** —— 读取 `.pspaint` 计划，在真实 Photoshop 画布上逐笔重画，返回全新命名的分层 `.psd` 与 `.png`，永不覆盖已有文件。
- **变宽笔触** —— 每个点可以写成 `[x, y]` 或 `[x, y, width]`。同一条笔触里宽度变化时，内置引擎（`scripts/PaintVar.exe`）会抬起笔、设置新的画笔直径、在原坐标重新落笔，因此一条连续的路径可以像真实画笔一样由细变粗再收细。
- **开箱即用** —— 绘画引擎已经随插件打包，源码在 [`engine/src`](engine/src)，不依赖额外的技能包。

## 工作原理

```mermaid
flowchart LR
    A[DSH Agent / 用户] --> B[dsh-plugin-photoshop<br/>index.js]
    B -->|run-jsx.ps1| C[Photoshop COM / ExtendScript<br/>paint.jsx]
    B -->|paint-runner.ps1| D[scripts/PaintVar.exe<br/>engine/src + paint.jsx]
    D -->|Win32 SendInput<br/>鼠标 + 键盘| C
    C --> E[Photoshop 画布<br/>图层]
    C --> F[.psd / .png 输出]
```

这不是离屏渲染器。引擎在运行中的 Photoshop 窗口上移动真实的鼠标、按下/抬起左键、必要时发送键盘按键：先通过工具栏/脚本选好工具、预设、颜色和直径，再沿着计划坐标拖动。所以每次重放都像一个人（非常快地）在画布上作画；也正因为如此，重放期间 Photoshop 必须在前台且不能被遮挡。

## 环境要求

- **Windows 10/11 桌面会话**（插件声明了 `os: ["win32"]`，依赖 Win32 鼠标键盘输入和 PowerShell 5.1）。
- 运行中的 **Adobe Photoshop 桌面版**，并且 COM/ExtendScript 接口可用。测试环境为 **Adobe Photoshop CC 2018（19.1.9）**；支持经典脚本接口的较新版本理论可用，但未在本仓库验证。
- **DeepSeek Harness ≥ 0.3.0-rc.2**（Windows 桌面版 profile）。
- 系统自带的 PowerShell 5.1（`powershell.exe`）和 .NET Framework 4.x。除 DSH 本身外无需 Node 运行时，也没有任何需要 `npm install` 的依赖。

## 安装

### 通过 GitHub 安装（推荐）

1. 打开 DSH → **插件**（Plugins）→ **添加插件**。
2. 填仓库地址，二选一：
   - `https://github.com/CoolChen999/dsh-plugin-photoshop`
   - 显式 git 规格：`git+https://github.com/CoolChen999/dsh-plugin-photoshop.git`（也可以锁定提交：`git+https://github.com/CoolChen999/dsh-plugin-photoshop.git#<40 位 commit SHA>`）。
3. 确认安装，并在插件列表里启用 **Photoshop 绘画控制** / **Photoshop Control**。
4. 确保 Photoshop 已启动并可响应脚本。若工具没有出现，重新加载插件或重启 DSH。

### 从本地目录安装

```powershell
git clone https://github.com/CoolChen999/dsh-plugin-photoshop.git
```

然后在 DSH 里把这个目录作为本地插件 bundle 添加；或者把整个目录放进 DSH profile 的 `node_modules`，再在 profile 的 `cordis.patch.yml` 中引用 `dsh-plugin-photoshop` 这一行。bundle 清单是 `package.json` → `dsh.bundle.patch: ./cordis.patch.yml`。

### 验证安装

在 Photoshop 已打开的情况下，让 DSH 会话执行：

```text
用 photoshop_info 列出 Photoshop 当前打开的文档。
在 Photoshop 里复现 examples/quick-check.pspaint。
```

也可以直接让 Agent 调用 `photoshop_replay` 重放 [`examples/quick-check.pspaint`](examples/quick-check.pspaint)（两批铅笔笔触、共 4 笔，其中包含变宽线和普通等宽线，几秒完成）。结果默认输出到计划所在目录，也可以用 `outputDir` 指定目录。

## 工具说明

### `photoshop_info`

无参数。返回 Photoshop 版本以及所有打开文档的像素尺寸、图层数，并用 `*` 标出活动文档。

### `photoshop_do`

| 参数 | 类型 | 说明 |
|---|---|---|
| `action` | string | `run_jsx`、`open`、`zoom`、`fit`、`close` 或 `save_png` |
| `code` | string | `run_jsx`：ExtendScript 源码，优先级高于 `file` |
| `file` | string | `run_jsx`：`.jsx` 脚本路径；`open`/`save_png`：目标文件路径 |
| `zoom` | number | `zoom`：0.05–8，同时把文档居中 |
| `maxChars` | integer | `run_jsx`：返回文本截断长度（默认 12000） |

ExtendScript 是 ES3，没有全局 `JSON`，需要手工拼字符串返回。`save_png` 会把当前文档的合并副本另存为 PNG（不关闭文档）；`close` 会丢弃未保存的修改并关闭当前文档。

### `photoshop_replay`

| 参数 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `file` | string | 必填 | `.pspaint` / `.json` 计划文件 |
| `outputDir` | string | 计划所在目录 | 输出的 `.psd` 与 `.png` 复制到这里 |
| `zoom` | number | 计划里的 `zoom` | 覆盖缩放，0.05–8 |
| `speed` | number | 计划里的 `speed` | 覆盖速度，0.35–2，越大越快 |
| `timeoutMinutes` | integer | `180` | 超时分钟数 |
| `savePsd` | boolean | `true` | 是否保留分层 PSD |
| `savePng` | boolean | `true` | 是否保留 PNG |

返回值包含 `ok`、`text`、`psd`、`png`、`batches`、`strokes`、`elapsedMs`、`replayDir`、`logTail`。每次重放都会新建一个带随机后缀标题的 Photoshop 文档，避免和已打开文档重名；输出文件名是 `replay-时间戳-随机串.*`，不会覆盖已有文件。

## 笔触计划格式（`.pspaint`）

计划就是一个普通 JSON 文件，最小可用示例：

```json
{
  "title": "My Painting",
  "width": 1254,
  "height": 1254,
  "layer": "Brushwork",
  "zoom": 1.05,
  "speed": 1.5,
  "batches": [
    {
      "brush": "pencil",
      "color": "3B3877",
      "size": 12,
      "strokes": [
        [[200, 300, 4], [300, 300, 20], [400, 300, 34], [500, 300, 20], [600, 300, 4]]
      ]
    },
    {
      "brush": "pencil",
      "color": "E9AF80",
      "size": 18,
      "strokes": [
        [[850, 900], [900, 902], [1000, 900], [1050, 900]]
      ]
    }
  ]
}
```

| 字段 | 必填 | 说明 |
|---|---|---|
| `title` | 建议 | 文档标题前缀，非空且不超过 80 字符（重放时会再追加后缀）。 |
| `width`、`height` | 是 | 画布像素尺寸，16–30000；所有坐标都必须落在 `0 .. width-1`、`0 .. height-1` 内。 |
| `layer` | 建议 | 接收笔触的图层名（不超过 80 字符）。 |
| `zoom` | 否 | 初始缩放，默认 0.5，范围 0.05–8。请选择能让整张画布完整出现在 Photoshop 工作区里的缩放。 |
| `speed` | 否 | 重放速度倍率，0.35–2.0，默认 1。 |
| `batches[]` | 是 | 有序的笔触批次；每批设置一次画笔、颜色、基础直径，然后按顺序画完这批次里的笔触。 |
| `batches[].brush` | 是 | `pencil` 铅笔（不需要预设）；`hard`、`soft`、`hb`、`graphite`、`charcoal`、`pastel`、`ink` 对应画笔工具预设；`oil`、`filbert` 对应混合器画笔预设；`erase` 橡皮擦预设。 |
| `batches[].preset` | 否 | 在 Photoshop 画笔列表中查找的预设名称。省略时使用内置表（见下），预设名与 Photoshop 界面语言有关。 |
| `batches[].color` | 是 | 六位十六进制 `RRGGBB`，**不要带 `#`**。 |
| `batches[].size` | 是 | 基础直径（1–5000 像素）；变宽笔触里表示起始直径提示，实际宽度由每个点的第三个数决定。 |
| `batches[].strokes[]` | 是 | 每条笔触 2–20000 个点，每点 `[x, y]` 或 `[x, y, width]`。 |
| `batches[].opacity`、`flow` | 否 | 1–100 的整数百分比，默认 100。 |
| `batches[].wet`、`mix`、`load` | 否 | 混合器画笔参数，`wet`/`mix` 为 0–100（默认 70/22），`load` 为 1–100（默认 95）。 |
| `batches[].pace` | 否 | 该批次的速度倍率，0.35–2.0。 |
| `batches[].pressure` | 否 | 必须为 `false`（引擎模拟鼠标，不支持压感笔）。 |
| `engine` | 否 | 设为 `"varwidth"` 可强制走变宽引擎；当任一点的第三个值与首点宽度不同时会自动识别。 |

计划还可以带少量高级字段（`previous`、`sameLayer`、`fade`、`pan`、`zoomOutTo`），详见 [engine/README.md](engine/README.md)。

> **画笔预设名与语言环境相关。** 省略 `preset` 时引擎使用的内置表是：`hard → 硬边圆`、`soft → 柔边圆`、`hb → Kyle 的绘画盒 - 快乐 HB`、`graphite → KYLE 终极硬心铅笔`、`charcoal → KYLE 终极炭笔 25 px 中等 2`、`pastel → Kyle 的终极粉彩派对`、`ink → KYLE 终极上墨（粗和细）`、`oil → Kyle 的真实油画 - 01`、`filbert → Kyle 的实际油画圆形 Flex 潮湿`、`erase → Kyle 的橡皮擦 - 自然边缘`。这些名字来自测试所用的简体中文版 Photoshop。英文或其他语言的 Photoshop 请优先用 `pencil`（无需预设），或把 `preset` 显式写成你画笔面板里的完整名称。

**编写计划的小建议**

- 把相同画笔 + 颜色 + 大小的笔触归到同一批。每次切换批次都有固定开销，合批是提升速度最有效的手段。
- 先用大笔触铺底，再细化；点的顺序就是绘制顺序。曲线按 3–5 像素重新采样，既平滑又不会让文件过大。
- 等宽笔触用两元点；需要粗细变化时用三元点。连续相同宽度会被引擎合并成一次连续按住鼠标的拖动。
- `zoom` 只影响绘制时画布的显示大小。runner 会临时把 Photoshop 最大化并按计划缩放居中；如果缩放太大导致画布超出工作区，边缘的点就会不可达，因此建议使用能在你的屏幕上完整显示画布的缩放（测试机 2560×1600、150% 缩放下为 1.05）。

### 坐标与绘制模型

坐标是**画布像素**坐标，原点在画布左上角。重放时引擎根据 Photoshop 的文档视图位置和当前缩放把画布坐标换算成屏幕坐标，并在开始绘制前校验每个点；越界或被窗口遮挡的计划会立即失败，而不是只画一半。

对于三元点，第三个值是精确的画笔直径（像素）。引擎会把一条笔触切成若干等宽段：每到宽度边界，先结束上一段（抬起鼠标），再通过 Photoshop 工具选项设置新直径（因此可以使用任意精确直径，而不只是键盘 `[`/`]` 的档位），最后在同一点重新按下鼠标继续画。成品就是前后衔接的一串按住-拖动段，看起来像一条中途变粗又收细的线。`PaintVar.exe` 在运行时还会忽略指针漂移和短暂失焦（按 **Esc** 仍会停止），方便把鼠标停在画布附近而不中断长笔触。

## 展示作品

| | |
|---|---|
| ![效果图：`photoshop_replay` 输出的最终 PNG](examples/showcase/result.png) | ![Photoshop 重放中](assets/photoshop-replay.jpg) |
| 效果图：`photoshop_replay` 输出的最终 PNG | 重放中的 Photoshop（105% 缩放，截自完整录屏） |

- 计划：[`examples/showcase/whale.pspaint`](examples/showcase/whale.pspaint)
- 画布 1254×1254，背景 + `Pencil - growing line` 两个图层；颜色取自参考图的 10 个主色；全部使用铅笔变宽笔触，没有平涂填充或混合模式。
- 测试机实测：8 个批次、1,282 笔、1,871 个变宽段、87,433 个点、约 26.9 万像素的笔迹行程、31,103 次笔内鼠标移动，在 1.05 缩放、速度 2.0 下总耗时 **774 秒**（约 13 分钟）。
- 同一份计划可以稳定重放：修正计划后通过插件完整重放过一次，耗时和画面一致（PSD + PNG）。

完整 13 分钟录屏（`whale-pencil-replay.mp4`，2560×1600、15fps）以及成品 `whale-pencil.psd` / `.png` 作为 GitHub Release 附件提供，仓库本身不保存大体积媒体。

## 仓库结构

```text
dsh-plugin-photoshop/
├─ index.js                  # DSH 插件入口：工具与参数 schema
├─ package.json              # DSH bundle 清单（dsh.bundle.patch）
├─ cordis.patch.yml          # bundle patch 行
├─ icon.svg                  # 插件图标
├─ locale/{en,zh}.json       # 插件标题与简介
├─ scripts/
│  ├─ PaintVar.exe           # 打包的绘画引擎（由 engine/src 编译）
│  ├─ paint.jsx              # PaintVar.exe 加载的 ExtendScript 助手
│  ├─ paint-runner.ps1       # 启动引擎、处理停止文件与日志
│  └─ run-jsx.ps1            # photoshop_info / photoshop_do 的 Photoshop COM 桥
├─ engine/
│  ├─ build.ps1              # 一键重新编译 PaintVar.exe（无需 SDK）
│  ├─ src/                   # C# 引擎源码 + paint.jsx
│  └─ README.md              # 引擎架构、计划字段、构建说明
├─ examples/
│  ├─ quick-check.pspaint    # 小型变宽示例
│  ├─ showcase/              # 13 分钟完整展示计划 + 效果图
│  └─ README.md
├─ docs/DETAIL.md            # 工具参考、格式、限制与故障排查
├─ assets/                   # README 用图（原图、效果图、重放截图）
├─ LICENSE                   # MIT
├─ README.md                 # 本文件（中文说明）
└─ README.en.md              # 英文说明
```

## 配置项

| 配置 | 位置 | 作用 |
|---|---|---|
| `paintExe` | 插件行 `config`（例如 DSH 插件设置里） | 指定引擎可执行文件绝对路径；留空则使用打包的 `scripts/PaintVar.exe`。 |
| `PS_PAINT_EXE` | 环境变量 | 同上；两者都设置时 `config.paintExe` 优先。 |
| `outputDir` | `photoshop_replay` 工具参数 | 重放结果输出目录（默认计划所在目录）。 |

引擎解析顺序：`config.paintExe` / `PS_PAINT_EXE` → 内置 `scripts/PaintVar.exe` →（仅变宽计划）`~/.dsh/skills/photoshop-pencil/scripts/PaintVar.exe` → `~/.dsh/skills/photoshop-pencil/scripts/Paint.exe`。内置引擎（连同 `paint.jsx`）会在每次重放前复制到 `%TEMP%\dsh-photoshop-engine` 再启动，避免在受限的工作区目录内直接运行可执行文件。如果把 `paintExe` 指到旧的 `Paint.exe`，变宽计划会直接给出明确错误，而不会画错。

## 从源码构建引擎

`PaintVar.exe` 由 [`engine/src`](engine/src) 里的 C# 源码编译，使用 Windows 自带的经典 .NET Framework 编译器，不需要 Visual Studio 或 .NET SDK：

```powershell
# 在仓库根目录执行
powershell -NoProfile -ExecutionPolicy Bypass -File .\engine\build.ps1
# 或：npm run build:engine
```

编译产物会写到 `scripts/PaintVar.exe` 并自动把 `engine/src/paint.jsx` 复制到旁边。架构说明、完整字段表与构建细节见 [`engine/README.md`](engine/README.md)。

## 限制与故障排查

| 现象 | 可能原因 / 处理 |
|---|---|
| 重放中断并提示 `Paused: pointer moved` | 有其他程序抢占了鼠标或焦点。内置引擎会忽略运行中的指针漂移，但旧的 `Paint.exe` 回退路径不会。重放期间不要动鼠标、不要切换窗口。 |
| 提示 `Point covered …` / `outside …` | 画布没有完整显示、缩放相对工作区太大，或某点被弹窗遮挡。关闭对话框并调小 `zoom`（或在调用时传 `zoom`）。 |
| 提示 `variable-width engine PaintVar.exe not found` | 重新安装插件 bundle 确保 `scripts/PaintVar.exe` 存在，或把 `PS_PAINT_EXE` / `config.paintExe` 指到有效引擎。 |
| 内置引擎报 `No visible Photoshop window` | 使用插件自带引擎（会自动复制到 `%TEMP%\dsh-photoshop-engine`）；如果手动设置了 `paintExe`，请指向工作区沙箱之外的可执行文件，并确认 Photoshop 已在运行且有可见主窗口。 |
| 提示 `Title already open` | Photoshop 里还开着同标题文档。正常情况下插件会给标题加随机后缀，遇到此错误多半是 Photoshop 忙碌或此前残留了需要恢复的文档，关闭后重试。 |
| 画面完全没动 | Photoshop 不在前台/被最小化，或系统锁屏。把 Photoshop 切到前台并保持会话解锁。 |
| 重放比预期慢很多 | 批次太碎、点太密，或 `speed` 太低。合并批次并把速度保持在 1.5–2.0。 |
| 安装后找不到工具 | 确认 DSH 运行在 Windows 且 ≥ 0.3.0-rc.2、bundle 已启用，并且 Photoshop 的脚本接口在同一个用户会话里可用。 |

**运行限制**

- 仅支持 Windows 桌面，不支持 macOS/Linux。
- 插件会移动真实鼠标和键盘，重放期间请不要操作电脑。
- 完整重放会临时改变 Photoshop 当前工具、颜色与画笔参数；结束时引擎会尽量恢复之前的工具/画笔设置。文档会保留打开状态，方便检查或保存。
- 录屏由外部工具完成（任何录屏软件均可，例如 `ffmpeg -f gdigrab -i desktop ...`），插件本身不带录制功能。
- 超长计划受 `timeoutMinutes`（默认 180 分钟）和 Photoshop 响应速度限制。按每秒约 140–450 像素的笔迹速度估算，完整的大画通常需要数分钟到十几分钟。

## 安全与隐私

- 插件**不发起任何网络请求**，只通过 PowerShell COM/ExtendScript 和本地引擎与 Photoshop 通信。
- `photoshop_do` 的 `run_jsx` 可以在 Photoshop 里执行任意 ExtendScript。请把它看作把当前 Photoshop 会话的控制权交给 Agent，只运行你信任的计划和提示词。
- 重放会移动鼠标、发送按键，并可能在你指定的输出目录创建文件（文件名带时间戳与随机串，不覆盖已有文件）。
- 本仓库和引擎二进制中不包含任何 API Key 或个人信息。

## 致谢与许可

作者：[CoolChen999](https://github.com/CoolChen999)。引擎基于 `photoshop-pencil` 技能原有的 `Paint.exe` 自动化思路扩展而来（增加了自定义直径的变宽笔触、无障碍绘制保护、视口查看等），与插件一起以 MIT 许可发布。参考原图与重放成品图均随项目提供。

完整工具参考见 [docs/DETAIL.md](docs/DETAIL.md)，英文文档见 [README.en.md](README.en.md)。
