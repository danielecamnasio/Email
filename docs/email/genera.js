// Costruisce il Word della guida dai contenuti di contenuto.js, in uno stile semplice e pulito:
// gli stili integrati di Word (Titolo, Titolo 1, Titolo 2, Normale), Calibri e Consolas, tabelle
// con una griglia leggera, numeri di pagina in fondo. Nessuna grafica. I numeri di pagina
// dell'indice vengono da pagine.json (genera.py li calcola dal PDF).
//
//   node genera.js <file.docx> [pagine.json]

const fs = require("fs");
const {
  Document, Packer, Paragraph, TextRun, Header, Footer, Table, TableRow, TableCell, WidthType,
  BorderStyle, ShadingType, AlignmentType, LevelFormat, PageNumber, TabStopType, HeadingLevel,
  VerticalAlign, TableLayoutType, LeaderType,
} = require("docx");

const C = require("./contenuto.js");
const OUT = process.argv[2] || "guida.docx";
const PAGINE = process.argv[3] && fs.existsSync(process.argv[3]) ? JSON.parse(fs.readFileSync(process.argv[3], "utf8")) : {};

const FONT = "Calibri", MONO = "Consolas";
const TESTO = "262626", GRIGIO = "595959", LINEE = "BFBFBF", FONDO = "F2F2F2", ACCENTO = "1F4E79";
const pt = (n) => Math.round(n * 20);                 // punti → twip
const hp = (n) => Math.round(n * 2);                  // punti → mezzi punti
const PW = 11906, PH = 16838, M = 1418;               // A4, margini di 2,5 cm
const COL = PW - 2 * M;

// ---- Testo con **grassetto** e `codice` ----
function runs(text, base = {}) {
  const out = [];
  const re = /(\*\*[^*]+\*\*|`[^`]+`)/g;
  let last = 0, m;
  const plain = (t) => t && out.push(new TextRun({ text: t, ...base }));
  while ((m = re.exec(text))) {
    plain(text.slice(last, m.index));
    const t = m[0];
    out.push(t.startsWith("**")
      ? new TextRun({ text: t.slice(2, -2), bold: true, ...base })
      : new TextRun({ text: t.slice(1, -1), font: MONO, ...base, size: hp(10) }));
    last = m.index + t.length;
  }
  plain(text.slice(last));
  return out;
}
const para = (text, opts = {}) => new Paragraph({ children: runs(text), ...opts });

// ---- Tabelle ----
const line = { style: BorderStyle.SINGLE, size: 4, color: LINEE };
function table(heads, rows, perc) {
  const widths = perc.map((p) => Math.round(COL * p / 100));
  widths[widths.length - 1] = COL - widths.slice(0, -1).reduce((a, b) => a + b, 0);
  const borders = { top: line, bottom: line, left: line, right: line };
  const cell = (children, w, fill) => new TableCell({
    width: { size: w, type: WidthType.DXA }, borders, verticalAlign: VerticalAlign.CENTER,
    shading: fill ? { type: ShadingType.CLEAR, fill, color: "auto" } : undefined,
    margins: { top: pt(3), bottom: pt(3), left: pt(5), right: pt(5) }, children,
  });
  const cellPara = (children) => new Paragraph({ spacing: { before: 0, after: 0 }, children });
  const head = new TableRow({ tableHeader: true, cantSplit: true,
    children: heads.map((h, i) => cell([cellPara([new TextRun({ text: h, bold: true, size: hp(10) })])], widths[i], FONDO)) });
  const body = rows.map((r) => new TableRow({ cantSplit: true,
    children: r.map((t, i) => cell([cellPara(runs(t, { size: hp(10) }))], widths[i])) }));
  return [new Table({ width: { size: COL, type: WidthType.DXA }, columnWidths: widths, layout: TableLayoutType.FIXED, rows: [head, ...body] }), spacer()];
}

// ---- Riquadri (nota, suggerimento) e codice: una cella con il bordo ----
function framed(children, fill) {
  return new Table({
    width: { size: COL, type: WidthType.DXA }, columnWidths: [COL], layout: TableLayoutType.FIXED,
    rows: [new TableRow({ cantSplit: true, children: [new TableCell({
      width: { size: COL, type: WidthType.DXA },
      borders: { top: line, bottom: line, left: line, right: line },
      shading: { type: ShadingType.CLEAR, fill, color: "auto" },
      margins: { top: pt(6), bottom: pt(6), left: pt(8), right: pt(8) }, children,
    })] })],
  });
}
function box(kind, label, paras) {
  const title = new Paragraph({ spacing: { before: 0, after: pt(3) }, keepNext: true, children: [new TextRun({ text: label, bold: true })] });
  return [framed([title, ...paras.map((t) => para(t, { spacing: { before: 0, after: 0 } }))], FONDO), spacer()];
}
function code(lang, lines) {
  return [framed(lines.map((l) => new Paragraph({ spacing: { before: 0, after: 0 }, children: [new TextRun({ text: l, font: MONO, size: hp(9.5), color: l.startsWith("//") ? GRIGIO : TESTO })] })), FONDO), spacer()];
}
const spacer = () => new Paragraph({ spacing: { before: 0, after: pt(6) }, children: [] });

function stato(s) {
  return [new Paragraph({ children: [new TextRun({ text: "Stato: ", bold: true }), new TextRun(s.charAt(0).toUpperCase() + s.slice(1))] })];
}

let listCount = 0;
function list(kind, items) {
  const instance = ++listCount;
  return [...items.map((t) => new Paragraph({ spacing: { after: pt(3) }, numbering: { reference: kind === "ol" ? "numeri" : "punti", level: 0, instance }, children: runs(t) })), spacer()];
}

function blocco(b) {
  const [k, ...a] = b;
  switch (k) {
    case "p": return [para(a[0])];
    case "h2": return [new Paragraph({ heading: HeadingLevel.HEADING_2, children: [new TextRun(a[0])] })];
    case "ul": case "ol": return list(k, a[0]);
    case "table": return table(a[0], a[1], a[2]);
    case "box": return box(a[0], a[1], a[2]);
    case "code": return code(a[0], a[1]);
    case "stato": return stato(a[0]);
    default: throw new Error("blocco sconosciuto: " + k);
  }
}

// ---- Il documento ----
const titoloSezione = (s, i) => `${i + 1}. ${s.titolo}`;

const inizio = [
  new Paragraph({ heading: HeadingLevel.TITLE, children: [new TextRun(C.titolo)] }),
  new Paragraph({ spacing: { after: pt(4) }, children: [new TextRun({ text: C.sottotitolo, size: hp(13), color: GRIGIO })] }),
  new Paragraph({ spacing: { after: pt(18) }, children: [new TextRun({ text: "Aggiornata al " + C.aggiornato, color: GRIGIO })] }),
  ...C.intro.map((t) => para(t.replace("{aggiornato}", C.aggiornato))),
  new Paragraph({ heading: HeadingLevel.HEADING_1, spacing: { before: pt(18) }, children: [new TextRun("Indice")] }),
  ...C.sezioni.map((s, i) => new Paragraph({
    tabStops: [{ type: TabStopType.RIGHT, position: COL, leader: LeaderType.DOT }],
    spacing: { before: pt(2), after: pt(2) },
    children: [new TextRun(titoloSezione(s, i)), new TextRun("\t" + (PAGINE[s.titolo] || "–"))],
  })),
];

const corpo = [];
C.sezioni.forEach((s, i) => {
  corpo.push(new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: i === 0 || (PAGINE.__salti || []).includes(s.titolo), children: [new TextRun(titoloSezione(s, i))] }));
  s.blocchi.forEach((b) => corpo.push(...blocco(b)));
});

const doc = new Document({
  creator: "Daniele Camnasio", title: C.titolo, description: C.sottotitolo,
  styles: {
    default: { document: { run: { font: FONT, size: hp(11), color: TESTO }, paragraph: { spacing: { after: pt(6), line: 276 } } } },
    paragraphStyles: [
      { id: "Title", name: "Title", basedOn: "Normal", next: "Normal", run: { font: FONT, size: hp(26), bold: true, color: ACCENTO }, paragraph: { spacing: { before: 0, after: pt(4) } } },
      { id: "Heading1", name: "Heading 1", basedOn: "Normal", next: "Normal", quickFormat: true, run: { font: FONT, size: hp(16), bold: true, color: ACCENTO }, paragraph: { spacing: { before: pt(18), after: pt(8) }, keepNext: true, keepLines: true, outlineLevel: 0 } },
      { id: "Heading2", name: "Heading 2", basedOn: "Normal", next: "Normal", quickFormat: true, run: { font: FONT, size: hp(13), bold: true, color: TESTO }, paragraph: { spacing: { before: pt(12), after: pt(4) }, keepNext: true, keepLines: true, outlineLevel: 1 } },
    ],
  },
  numbering: { config: [
    { reference: "punti", levels: [{ level: 0, format: LevelFormat.BULLET, text: "•", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: pt(18), hanging: pt(12) } } } }] },
    { reference: "numeri", levels: [{ level: 0, format: LevelFormat.DECIMAL, text: "%1.", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: pt(18), hanging: pt(14) } } } }] },
  ] },
  sections: [{
    properties: { page: { size: { width: PW, height: PH }, margin: { top: M, bottom: M, left: M, right: M, header: 709, footer: 709 } } },
    headers: { default: new Header({ children: [new Paragraph({ alignment: AlignmentType.RIGHT, children: [new TextRun({ text: C.titolo, size: hp(9), color: GRIGIO })] })] }) },
    footers: { default: new Footer({ children: [new Paragraph({ alignment: AlignmentType.CENTER, children: [
      new TextRun({ text: "Pagina ", size: hp(9), color: GRIGIO }),
      new TextRun({ children: [PageNumber.CURRENT], size: hp(9), color: GRIGIO }),
      new TextRun({ text: " di ", size: hp(9), color: GRIGIO }),
      new TextRun({ children: [PageNumber.TOTAL_PAGES], size: hp(9), color: GRIGIO }),
    ] })] }) },
    children: [...inizio, ...corpo],
  }],
});

Packer.toBuffer(doc).then((b) => { fs.writeFileSync(OUT, b); console.log("scritto", OUT); });
