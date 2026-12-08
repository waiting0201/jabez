import {AbstractControl, ValidationErrors} from '@angular/forms';

/**
 * 發票買方抬頭／統編驗證（單一真相）。
 *
 * 公司只有以下 6 組合法的「抬頭 ＋ 統編」組合，發票買受人必須為其一。
 * 上傳發票經 OCR 辨識買方抬頭與統編後，於上傳當下做即時驗證，
 * 抬頭與統編不符者在該列明細下方顯示警告（非阻擋式，仍可送出；使用者可勾「確認無誤」把警告轉為已確認樣式）。
 *
 * 未來增減公司只需維護 VALID_INVOICE_BUYERS（⚠ 後端 Api/Common/InvoiceBuyerTaxIdGuard.cs 的白名單須同步）。
 *
 * 另含 2026-12「有發票號碼就必須有買方統編」的**擋件**規則（檔尾 buyerTaxIdError / invoiceBuyerTaxIdValidator），
 * 與上述 OCR 抬頭提醒分開：前者擋送出，後者只提醒。
 */

export interface InvoiceBuyer {
  /** 抬頭（公司名稱） */
  title: string;
  /** 統一編號（8 碼數字） */
  taxId: string;
}

export const VALID_INVOICE_BUYERS: readonly InvoiceBuyer[] = [
  { title: '雅比斯國際創意策略股份有限公司', taxId: '28830371' },
  { title: '雅比斯國際創意策略股份有限公司壯圍營業所', taxId: '92663912' },
  { title: '疆界地域美學有限公司', taxId: '42837895' },
  { title: '疆界地域美學有限公司豐濱營業所', taxId: '60277862' },
  { title: '疆界地域美學有限公司成功營業所', taxId: '61629470' },
  { title: '樂樂院子創新有限公司', taxId: '54968007' },
] as const;

export type InvoiceBuyerLevel = 'ok' | 'warn';

export interface InvoiceBuyerResult {
  level: InvoiceBuyerLevel;
  message?: string;
}

/** 統編：全形數字轉半形後只留數字 */
const normalizeTaxId = (value: string) =>
  (value ?? '')
    .replace(/[０-９]/g, (d) => String.fromCharCode(d.charCodeAt(0) - 0xfee0))
    .replace(/\D/g, '');

/** 抬頭：移除所有空白（含全形）以容忍手寫間距差異 */
const normalizeTitle = (value: string) => (value ?? '').replace(/\s+/g, '').trim();

/** 統編檢查碼權重（財政部統一編號邏輯乘數） */
const TAX_ID_WEIGHTS = [1, 2, 1, 2, 1, 2, 4, 1] as const;

/**
 * 台灣統一編號格式 + 檢查碼驗證（財政部 2023 新制）。
 * 逐位乘以權重後「拆位相加」求總和，總和須為 5 的倍數；
 * 第 7 碼為 7 時另允許總和 +1 為 5 的倍數。
 *
 * 用途：區分「OCR 把手寫數字讀錯」與「這張發票真的不是開給本公司」——
 * 前者多半連檢查碼都過不了，可給使用者更精準的提示。
 */
export function isValidTaxIdFormat(taxId: string): boolean {
  const id = normalizeTaxId(taxId);
  if (id.length !== 8) return false;

  const sum = [...id].reduce((acc, ch, i) => {
    const product = Number(ch) * TAX_ID_WEIGHTS[i];
    return acc + Math.floor(product / 10) + (product % 10);
  }, 0);

  return sum % 5 === 0 || (id[6] === '7' && (sum + 1) % 5 === 0);
}

/** 抬頭「差 1 字」容錯的最短長度（太短的名稱差 1 字可能真的是別家公司） */
const TITLE_ONE_CHAR_MIN_LENGTH = 6;

/**
 * 兩個同長度字串是否「僅差 1 個字元」（漢明距離 1）。
 * 統編：手寫發票最常見的誤讀就是單一數字看錯（9→5、6→8）。
 * 抬頭：長中文公司名最常見的誤讀是單一形近字看錯（雅→羅）。
 */
const differsByOneChar = (a: string, b: string): boolean => {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) {
    if (a[i] !== b[i] && ++diff > 1) return false;
  }
  return diff === 1;
};

/**
 * 抬頭相容性比對（容忍 OCR 對長中文公司名常見的缺字 / 截斷）。
 * 統編已唯一識別公司實體，此處只要抬頭「明顯屬於同一家」即視為相容：
 * 完全相等、互為子字串、公司名前 3 個識別字相同（如「雅比斯」「疆界地」），
 * 或**同長度僅差 1 個字**（如「雅比斯…」被讀成「羅比斯…」）。
 * 不同公司（前綴不同）才會判為不符。
 *
 * 「差 1 字」容錯與既有的「統編差 1 碼」同一思路：統一編號是法定唯一識別碼，
 * 統編已完全命中白名單時，長中文公司名只差 1 個字幾乎必為 OCR 形近字誤讀
 * （實測收銀機發票把「雅比斯」讀成「羅比斯」），不應為此跳假警告。
 * 白名單 6 組的抬頭彼此不會落入「同長度差 1 字」，不會互相誤放行。
 */
const titleCompatible = (entryTitle: string, ocrTitle: string): boolean => {
  const a = normalizeTitle(entryTitle);
  const b = normalizeTitle(ocrTitle);
  if (!b) return true; // 抬頭讀不到 → 以統編為準
  if (a === b || a.includes(b) || b.includes(a)) return true;
  if (a.slice(0, 3) === b.slice(0, 3)) return true;
  return a.length >= TITLE_ONE_CHAR_MIN_LENGTH && differsByOneChar(a, b);
};

/**
 * OCR 當下的「買方抬頭」提醒（非阻擋式，可勾「確認無誤」）。
 *
 * 2026-12 起統編本身的對錯改由表單「買方統編」欄位擋件（見檔尾 buyerTaxIdError），
 * 此處只剩**抬頭與統編不符**一種提醒：OCR 統編（經 resolveOcrBuyerTaxId 修正手寫誤讀後）命中公司某組，
 * 但讀到的抬頭明顯是別家公司（例：統編是雅比斯、抬頭卻是疆界）。
 * 抬頭讀不到、統編讀不到 / 不在白名單（交給統編欄位處理）→ ok。
 *
 * @param sellerTaxId 賣方統編（OCR 一併辨識的發票專用章統編），用於交叉比對排除抓錯欄位；可不帶。
 */
export function validateInvoiceBuyer(
  buyerName: string,
  buyerTaxId: string,
  sellerTaxId = '',
): InvoiceBuyerResult {
  if (!normalizeTitle(buyerName)) return { level: 'ok' };

  const taxId = resolveOcrBuyerTaxId(buyerName, buyerTaxId, sellerTaxId);
  const entry = VALID_INVOICE_BUYERS.find((b) => b.taxId === taxId);
  if (!entry || titleCompatible(entry.title, buyerName)) return { level: 'ok' };

  return { level: 'warn', message: `買方抬頭「${buyerName}」與統編 ${taxId} 不符，請確認。` };
}

// ─────────────────────────────────────────────────────────────────────────────
// 買方統編「必填 + 白名單」擋件（2026-12）
//
// 明細發票號碼抽得出標準統一發票號碼（2 碼英文 + 8 碼數字）時：買方統編必填且須為 VALID_INVOICE_BUYERS 之一；
// 發票確實未打統編者勾「無統編」並填原因。收據 / 票根 / 空白不檢查。
// 與後端 Api/Common/InvoiceBuyerTaxIdGuard.cs 同一套規則（白名單兩處必須同步），後端為最終把關。
// 只比對統編、不比對抬頭（抬頭仍由上方 validateInvoiceBuyer 於 OCR 當下提醒）。
// ─────────────────────────────────────────────────────────────────────────────

/** 「無統編」原因長度上限（與後端 / DB 一致） */
export const NO_BUYER_TAX_ID_REASON_MAX = 200;

/** 發票號碼正規化：去空白與連字號、轉大寫（同後端 InvoiceNoHelper.Normalize） */
const normalizeInvoiceNo = (value: string | null | undefined) =>
  (value ?? '').replace(/[\s　 \-－–—‐]/g, '').toUpperCase();

/** 抽出標準統一發票號碼；抽不出（收據 / 票根 / 空白）回 null（同後端 InvoiceNoHelper.ExtractUniformInvoiceNo） */
export function extractUniformInvoiceNo(invoiceNo: string | null | undefined): string | null {
  const m = normalizeInvoiceNo(invoiceNo).match(/(?<![A-Z])[A-Z]{2}\d{8}(?!\d)/);
  return m ? m[0] : null;
}

/**
 * 依 OCR 結果決定預填的買方統編：
 * 命中白名單 → 原值（**優先於賣方比對**：LLM 偶爾把賣方欄也填成同一組公司統編，不可因此清空）；
 * 買方不在白名單、賣方卻是公司統編 → 視為買賣方對調，改帶賣方欄的值（公司不會向自己請款）；
 * 讀不到 / 抄到賣方統編 → 空白；
 * 檢查碼不合且與某組僅差 1 碼、抬頭相容（手寫誤讀）→ 直接帶入該組；其餘照讀到的值帶入（由擋件訊息提示修正）。
 *
 * 2026-12：電子發票證明聯（「賣方NNNNNNNN　買方NNNNNNNN」並排印、無發票專用章）買方 28830371 讀對了，
 * 欄位卻是空的、跳「請填寫買方統編」—— 原本先比對賣方、後比對白名單，買賣方被 LLM 填成同一組或對調時就被清空。
 */
export function resolveOcrBuyerTaxId(buyerName: string, buyerTaxId: string, sellerTaxId = ''): string {
  const taxId  = normalizeTaxId(buyerTaxId);
  const seller = normalizeTaxId(sellerTaxId);
  const isCompany = (id: string) => VALID_INVOICE_BUYERS.some((b) => b.taxId === id);
  if (taxId && isCompany(taxId)) return taxId;
  if (seller && isCompany(seller)) return seller;
  if (!taxId || taxId === seller) return '';
  if (!isValidTaxIdFormat(taxId)) {
    const misread = VALID_INVOICE_BUYERS.find(
      (b) => differsByOneChar(b.taxId, taxId) && titleCompatible(b.title, buyerName),
    );
    if (misread) return misread.taxId;
  }
  return taxId;
}

/**
 * 買方統編擋件訊息（null ＝ 通過）。
 * @param noTaxId 是否勾選「無統編」
 */
export function buyerTaxIdError(
  invoiceNo: string | null | undefined,
  buyerTaxId: string | null | undefined,
  noTaxId: boolean,
  reason: string | null | undefined,
): string | null {
  if (!extractUniformInvoiceNo(invoiceNo)) return null;

  if (noTaxId) {
    const r = (reason ?? '').trim();
    if (!r) return '已勾選「無統編」，請填寫原因。';
    if (r.length > NO_BUYER_TAX_ID_REASON_MAX) return `「無統編」原因請在 ${NO_BUYER_TAX_ID_REASON_MAX} 字以內。`;
    return null;
  }

  const taxId = normalizeTaxId(buyerTaxId ?? '');
  if (!taxId) return '請填寫買方統編；若發票未打統編，請勾選「無統編」並填寫原因。';
  if (!VALID_INVOICE_BUYERS.some((b) => b.taxId === taxId)) {
    return `買方統編「${taxId}」不是公司統編，請確認發票抬頭。`;
  }
  return null;
}

/**
 * 發票明細列（FormGroup）的群組驗證器：需含 invoiceNo / buyerTaxId / noBuyerTaxId / noBuyerTaxIdReason 四個 control。
 * 錯誤 key 為 `buyerTaxId`，值為訊息字串；表單整體 invalid 即鎖住儲存 / 送出鈕。
 */
export function invoiceBuyerTaxIdValidator(group: AbstractControl): ValidationErrors | null {
  const msg = buyerTaxIdError(
    group.get('invoiceNo')?.value,
    group.get('buyerTaxId')?.value,
    !!group.get('noBuyerTaxId')?.value,
    group.get('noBuyerTaxIdReason')?.value,
  );
  return msg ? { buyerTaxId: msg } : null;
}

/** 送出 payload 用：依勾選狀態只帶其中一個值（另一個為 null） */
export function buyerTaxIdPayload(group: AbstractControl): { buyerTaxId: string | null; noBuyerTaxIdReason: string | null } {
  const noTaxId = !!group.get('noBuyerTaxId')?.value;
  const taxId   = normalizeTaxId(group.get('buyerTaxId')?.value ?? '');
  const reason  = (group.get('noBuyerTaxIdReason')?.value ?? '').trim();
  return noTaxId
    ? { buyerTaxId: null, noBuyerTaxIdReason: reason || null }
    : { buyerTaxId: taxId || null, noBuyerTaxIdReason: null };
}
