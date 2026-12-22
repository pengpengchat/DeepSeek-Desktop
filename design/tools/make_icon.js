/*
 * 生成 DeepSeek 桌面版应用/托盘图标（多尺寸 ICO）
 * 设计：品牌蓝渐变圆角方形（squircle）+ 官方原版白色鲸鱼徽标，
 *      与 design/tokens.css 的品牌渐变 / 圆角语言一致；小尺寸下放大鲸鱼占比以保证可读性。
 *
 * 依赖：Node.js（仅内置模块）+ 本机 Edge 无头渲染 + design/assets/deepseek-logo.png
 * 用法：node design/tools/make_icon.js
 * 产物：DeepSeek.ico（仓库根目录，同时同步到 WindowsFormsApp1/bin/Debug/）
 *      design/assets/deepseek-app-icon-256.png（预览用大图）
 */
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');
const { execFileSync } = require('child_process');

const ROOT = path.resolve(__dirname, '..', '..');
const LOGO = path.join(ROOT, 'design', 'assets', 'deepseek-logo.png');
const ICO_OUT = path.join(ROOT, 'DeepSeek.ico');
const ICO_BIN = path.join(ROOT, 'WindowsFormsApp1', 'bin', 'Debug', 'DeepSeek.ico');
const PNG_PREVIEW = path.join(ROOT, 'design', 'assets', 'deepseek-app-icon-256.png');
const TMP = path.join(process.env.TEMP || process.env.TMP || 'C:\\Windows\\Temp', 'dsd_icon_render');

const EDGE_CANDIDATES = [
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe'
];
const EDGE = EDGE_CANDIDATES.find((p) => fs.existsSync(p));
if (!EDGE) { console.error('未找到 Edge / Chrome'); process.exit(1); }

const SIZES = [16, 20, 24, 32, 40, 48, 64, 256];
const logoUri = 'data:image/png;base64,' + fs.readFileSync(LOGO).toString('base64');

/* ---------- 1. 渲染每个尺寸的 PNG（透明背景） ---------- */
function htmlFor(size) {
  const small = size <= 24;
  const mark = small ? 72 : 66;           // 鲸鱼占比：小尺寸略放大
  const inset = (100 - mark) / 2;
  const ring = size >= 32
    ? `box-shadow: inset 0 0 0 1px rgba(255,255,255,.20), inset 0 -${Math.max(1, Math.round(size * 0.03))}px ${Math.max(1, Math.round(size * 0.06))}px rgba(26,42,150,.18);`
    : 'box-shadow: none;';
  const shadow = size >= 32
    ? `filter: drop-shadow(0 ${Math.max(1, Math.round(size * 0.016))}px ${Math.max(1, Math.round(size * 0.02))}px rgba(20,34,130,.30));`
    : 'filter: none;';
  return `<!DOCTYPE html><html><head><meta charset="utf-8"><style>
html,body{margin:0;padding:0;background:transparent;width:${size}px;height:${size}px;overflow:hidden;}
.ico{position:relative;width:${size}px;height:${size}px;border-radius:23%;background:
 radial-gradient(120% 82% at 30% -4%, rgba(255,255,255,.28) 0%, rgba(255,255,255,.07) 40%, rgba(255,255,255,0) 62%),
 linear-gradient(152deg, #7E92FF 0%, #5470FC 48%, #3A54E8 100%);
 ${ring}}
.mark{position:absolute;left:${inset}%;top:${inset}%;width:${mark}%;height:${mark}%;background:#fff;
 -webkit-mask:url("${logoUri}") center/contain no-repeat;
 mask:url("${logoUri}") center/contain no-repeat;${shadow}}
</style></head><body><div class="ico"><div class="mark"></div></div></body></html>`;
}

function renderPng(size) {
  const htmlPath = path.join(TMP, `icon-${size}.html`);
  const pngPath = path.join(TMP, `icon-${size}.png`);
  fs.writeFileSync(htmlPath, htmlFor(size), 'utf8');
  execFileSync(EDGE, [
    '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run',
    '--force-device-scale-factor=1', '--default-background-color=00000000',
    `--window-size=${size},${size}`, '--virtual-time-budget=1500',
    `--screenshot=${pngPath}`,
    'file:///' + htmlPath.replace(/\\/g, '/')
  ], { stdio: 'ignore' });
  return fs.readFileSync(pngPath);
}

/* ---------- 2. PNG 解码（8bit RGB / RGBA，非隔行） ---------- */
function decodePng(buf) {
  let p = 8, W = 0, H = 0, colorType = 0, bitDepth = 0;
  const idat = [];
  while (p < buf.length) {
    const len = buf.readUInt32BE(p);
    const type = buf.toString('ascii', p + 4, p + 8);
    const data = buf.slice(p + 8, p + 8 + len);
    if (type === 'IHDR') {
      W = data.readUInt32BE(0); H = data.readUInt32BE(4);
      bitDepth = data[8]; colorType = data[9];
      if (data[12] !== 0) throw new Error('不支持隔行 PNG');
    } else if (type === 'IDAT') idat.push(data);
    else if (type === 'IEND') break;
    p += 12 + len;
  }
  if (bitDepth !== 8 || (colorType !== 6 && colorType !== 2)) {
    throw new Error('意外的 PNG 格式：bitDepth=' + bitDepth + ' colorType=' + colorType);
  }
  const ch = colorType === 6 ? 4 : 3;
  const raw = zlib.inflateSync(Buffer.concat(idat));
  const stride = W * ch;
  const px = Buffer.alloc(stride * H);
  let prev = Buffer.alloc(stride);
  for (let y = 0; y < H; y++) {
    const ft = raw[y * (stride + 1)];
    const line = Buffer.from(raw.slice(y * (stride + 1) + 1, y * (stride + 1) + 1 + stride));
    for (let x = 0; x < stride; x++) {
      const a = x >= ch ? line[x - ch] : 0, b = prev[x], c = x >= ch ? prev[x - ch] : 0;
      let v = line[x];
      if (ft === 1) v = (v + a) & 255;
      else if (ft === 2) v = (v + b) & 255;
      else if (ft === 3) v = (v + ((a + b) >> 1)) & 255;
      else if (ft === 4) {
        const pa = Math.abs(b - c), pb = Math.abs(a - c), pc = Math.abs(a + b - 2 * c);
        v = (v + (pa <= pb && pa <= pc ? a : pb <= pc ? b : c)) & 255;
      }
      line[x] = v;
    }
    line.copy(px, y * stride);
    prev = line;
  }
  const rgba = Buffer.alloc(W * H * 4);
  for (let i = 0; i < W * H; i++) {
    rgba[i * 4] = px[i * ch];
    rgba[i * 4 + 1] = px[i * ch + 1];
    rgba[i * 4 + 2] = px[i * ch + 2];
    rgba[i * 4 + 3] = ch === 4 ? px[i * ch + 3] : 255;
  }
  return { w: W, h: H, rgba };
}

/* ---------- 3. 组装 ICO（16-64 用 32bpp BMP，256 用 PNG 压缩） ---------- */
function bmpEntry(img) {
  const { w, h, rgba } = img;
  const xorSize = w * h * 4;
  const maskRow = Math.ceil(w / 32) * 4;
  const maskSize = maskRow * h;
  const header = Buffer.alloc(40);
  header.writeUInt32LE(40, 0);
  header.writeInt32LE(w, 4);
  header.writeInt32LE(h * 2, 8);
  header.writeUInt16LE(1, 12);
  header.writeUInt16LE(32, 14);
  header.writeUInt32LE(0, 16);
  header.writeUInt32LE(xorSize + maskSize, 20);
  const xor = Buffer.alloc(xorSize);
  const mask = Buffer.alloc(maskSize);
  for (let y = 0; y < h; y++) {
    const srcY = h - 1 - y;
    for (let x = 0; x < w; x++) {
      const si = (srcY * w + x) * 4;
      const di = (y * w + x) * 4;
      xor[di] = rgba[si + 2];
      xor[di + 1] = rgba[si + 1];
      xor[di + 2] = rgba[si];
      xor[di + 3] = rgba[si + 3];
      if (rgba[si + 3] < 128) mask[y * maskRow + (x >> 3)] |= (0x80 >> (x & 7));
    }
  }
  return Buffer.concat([header, xor, mask]);
}

function buildIco(entries) {
  const n = entries.length;
  const head = Buffer.alloc(6 + n * 16);
  head.writeUInt16LE(0, 0);
  head.writeUInt16LE(1, 2);
  head.writeUInt16LE(n, 4);
  let offset = head.length;
  const blobs = [];
  entries.forEach((e, i) => {
    const o = 6 + i * 16;
    head[o] = e.size >= 256 ? 0 : e.size;
    head[o + 1] = e.size >= 256 ? 0 : e.size;
    head[o + 2] = 0;
    head[o + 3] = 0;
    head.writeUInt16LE(1, o + 4);
    head.writeUInt16LE(32, o + 6);
    head.writeUInt32LE(e.data.length, o + 8);
    head.writeUInt32LE(offset, o + 12);
    offset += e.data.length;
    blobs.push(e.data);
  });
  return Buffer.concat([head].concat(blobs));
}

/* ---------- 4. 执行 ---------- */
fs.mkdirSync(TMP, { recursive: true });
const entries = [];
SIZES.forEach((size) => {
  const png = renderPng(size);
  const img = decodePng(png);
  if (img.w !== size || img.h !== size) {
    throw new Error(`尺寸不符：渲染 ${size} 得到 ${img.w}x${img.h}`);
  }
  // 校验透明背景与主体
  const a = (x, y) => img.rgba[(y * img.w + x) * 4 + 3];
  const cx = img.rgba[((img.h >> 1) * img.w + (img.w >> 1)) * 4 + 3];
  console.log(`size ${size}: cornerAlpha=${a(0, 0)} centerAlpha=${cx} pngBytes=${png.length}`);
  if (a(0, 0) !== 0) throw new Error(`size ${size} 背景不透明（角像素 alpha=${a(0, 0)}）`);
  if (cx === 0) throw new Error(`size ${size} 中心像素透明`);
  if (size === 256) {
    entries.push({ size, data: png });
    fs.writeFileSync(PNG_PREVIEW, png);
  } else {
    entries.push({ size, data: bmpEntry(img) });
  }
});

const ico = buildIco(entries);
fs.writeFileSync(ICO_OUT, ico);
if (fs.existsSync(path.dirname(ICO_BIN))) fs.writeFileSync(ICO_BIN, ico);
console.log('ICO written:', ICO_OUT, ico.length, 'bytes, entries:', entries.map((e) => e.size).join('/'));
console.log('ICO synced :', ICO_BIN);
console.log('Preview   :', PNG_PREVIEW);
