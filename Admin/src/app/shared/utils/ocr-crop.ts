/**
 * 送發票 OCR 前自動裁掉掃描件的白邊（2026-12）。
 *
 * 起因：同仁把熱感應紙收據（電子發票證明聯）放在 A4 掃描器一角掃描，收據只佔整張約 15%。
 * Gemini 會把整張影像降採樣後再辨識，條碼上方「賣方NNNNNNNN　買方NNNNNNNN」那行小字因此糊掉，
 * 買方統編穩定讀成空白 → 表單跳「未填買方統編」警示。實測同一張圖裁掉白邊後 6/6 讀對
 * （調高 mediaResolution 無效、ultra_high 不穩且會讀錯日期）。
 *
 * 只影響「送 OCR 的那一份」：明細存檔的仍是使用者上傳的原檔。
 * 任何失敗（非圖片、解碼失敗、找不到內容、內容已佔大半張）一律回傳原檔，不擋 OCR。
 */

/** 分析用縮圖長邊（px）：只為找內容邊界，不需原解析度 */
const ANALYZE_SIZE = 600;
/** 灰階低於此值視為「有內容」的深色像素 */
const DARK_THRESHOLD = 170;
/** 四周各忽略此比例：掃描器常在邊緣留下整條灰線，不排除會把整張圖都算成內容 */
const EDGE_IGNORE_RATIO = 0.02;
/** 一列 / 一欄至少要有此比例的深色像素才算內容（濾掉零星灰塵點） */
const MIN_DARK_RATIO = 0.005;
/** 裁切框外擴比例，避免切到內容邊緣 */
const PAD_RATIO = 0.02;
/** 內容已佔原圖此比例以上就不裁（一般手機拍照，裁了沒有幫助） */
const MAX_CROP_AREA_RATIO = 0.6;

const CROPPABLE_TYPES = ['image/jpeg', 'image/png', 'image/webp'];

export async function cropWhitespaceForOcr(file: File): Promise<File> {
  if (!CROPPABLE_TYPES.includes(file.type.toLowerCase())) return file;
  try {
    const bitmap = await createImageBitmap(file);
    try {
      const box = findContentBox(bitmap);
      if (!box) return file;

      const canvas = document.createElement('canvas');
      canvas.width = box.w;
      canvas.height = box.h;
      const ctx = canvas.getContext('2d');
      if (!ctx) return file;
      ctx.fillStyle = '#fff';
      ctx.fillRect(0, 0, box.w, box.h);
      ctx.drawImage(bitmap, box.x, box.y, box.w, box.h, 0, 0, box.w, box.h);

      const blob = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/jpeg', 0.92));
      if (!blob) return file;
      const name = file.name.replace(/\.[^.]+$/, '') + '.jpg';
      return new File([blob], name, {type: 'image/jpeg'});
    } finally {
      bitmap.close();
    }
  } catch {
    return file;
  }
}

interface Box { x: number; y: number; w: number; h: number; }

/** 以縮圖統計每列 / 每欄深色像素數，取內容的外框（換算回原圖座標）；不需裁切時回 null */
function findContentBox(bitmap: ImageBitmap): Box | null {
  const W = bitmap.width;
  const H = bitmap.height;
  const scale = Math.min(1, ANALYZE_SIZE / Math.max(W, H));
  const w = Math.max(1, Math.round(W * scale));
  const h = Math.max(1, Math.round(H * scale));

  const canvas = document.createElement('canvas');
  canvas.width = w;
  canvas.height = h;
  const ctx = canvas.getContext('2d', {willReadFrequently: true});
  if (!ctx) return null;
  ctx.fillStyle = '#fff';
  ctx.fillRect(0, 0, w, h);
  ctx.drawImage(bitmap, 0, 0, w, h);
  const data = ctx.getImageData(0, 0, w, h).data;

  const mx = Math.round(w * EDGE_IGNORE_RATIO);
  const my = Math.round(h * EDGE_IGNORE_RATIO);
  const rows = new Array<number>(h).fill(0);
  const cols = new Array<number>(w).fill(0);
  for (let y = my; y < h - my; y++) {
    for (let x = mx; x < w - mx; x++) {
      const i = (y * w + x) * 4;
      const gray = 0.299 * data[i] + 0.587 * data[i + 1] + 0.114 * data[i + 2];
      if (gray < DARK_THRESHOLD) {
        rows[y]++;
        cols[x]++;
      }
    }
  }

  const minRow = Math.max(2, Math.round(w * MIN_DARK_RATIO));
  const minCol = Math.max(2, Math.round(h * MIN_DARK_RATIO));
  let y0 = -1, y1 = -1, x0 = -1, x1 = -1;
  for (let y = 0; y < h; y++) if (rows[y] >= minRow) { if (y0 < 0) y0 = y; y1 = y; }
  for (let x = 0; x < w; x++) if (cols[x] >= minCol) { if (x0 < 0) x0 = x; x1 = x; }
  if (y0 < 0 || x0 < 0) return null;

  const pad = Math.round(Math.max(w, h) * PAD_RATIO);
  x0 = Math.max(0, x0 - pad);
  y0 = Math.max(0, y0 - pad);
  x1 = Math.min(w, x1 + pad);
  y1 = Math.min(h, y1 + pad);
  if ((x1 - x0) * (y1 - y0) >= w * h * MAX_CROP_AREA_RATIO) return null;

  const box = {
    x: Math.round(x0 / scale),
    y: Math.round(y0 / scale),
    w: Math.round((x1 - x0) / scale),
    h: Math.round((y1 - y0) / scale),
  };
  return box.w > 0 && box.h > 0 ? box : null;
}
