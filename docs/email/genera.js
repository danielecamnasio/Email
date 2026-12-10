// Costruisce il Word della guida dai contenuti di contenuto.js, con il design "Design & Codice":
// copertina, indice su pagina bianca, pagine con testata e piè di pagina. La grafica viene da
// grafica/ (grafica.py); i numeri di pagina dell'indice da pagine.json (genera.py li calcola).
//
//   node genera.js <file.docx> [pagine.json]

const fs = require("fs");
const path = require("path");
const {
  Document, Packer, Paragraph, TextRun, ImageRun, Header, Footer, Table, TableRow, TableCell,
  WidthType, BorderStyle, ShadingType, AlignmentType, LevelFormat, PageNumber, TabStopType,
  HorizontalPositionRelativeFrom, VerticalPositionRelativeFrom, TextWrappingType, VerticalAlign,
  TableLayoutType,
} = require("docx");

const C = require("./contenuto.js");
const OUT = process.argv[2] || "guida.docx";
const PAGINE = process.argv[3] && fs.existsSync(process.argv[3]) ? JSON.parse(fs.readFileSync(process.argv[3], "utf8")) : {};
const G = (f) => fs.readFileSync(path.join(__dirname, "grafica", f));

// ---- Colori, font, misure ----
const NAVY = "0B1F3A", CIANO = "00D4FF", TEAL = "037891", AZZ = "376CB3", GIALLO = "FFBA0A";
const TESTO = "33445E", LINEE = "C9D1DD", GRIGIO = "F2F4F7";
const F = { r: "Outfit", m: "Outfit Medium", sb: "Outfit SemiBold", mono: "JetBrains Mono" };
const pt = (n) => Math.round(n * 20);          // punti → twip
const hp = (n) => Math.round(n * 2);           // punti → mezzi punti
const px = (n) => n * 96 / 72;                 // punti → pixel (docx-js misura le immagini in px)
const emu = (n) => Math.round(n * 12700);      // punti → EMU
const PW = 595.28, PH = 841.89;                // A4 in punti
const COL = pt(PW - 114);                      // larghezza della colonna di testo

// ---- Testo con **grassetto** e `codice` ----
function runs(text, base = {}) {
  const out = [];
  const re = /(\*\*[^*]+\*\*|`[^`]+`)/g;
  let last = 0, m;
  const plain = (t) => t && out.push(new TextRun({ text: t, font: F.r, color: TESTO, ...base }));
  while ((m = re.exec(text))) {
    plain(text.slice(last, m.index));
    const t = m[0];
    if (t.startsWith("**")) {
      out.push(new TextRun({ text: t.slice(2, -2), font: F.r, bold: true, color: NAVY, ...base }));
    } else {
      out.push(new TextRun({ text: t.slice(1, -1), font: F.mono, size: hp(8.5), color: NAVY, shading: { type: ShadingType.CLEAR, fill: GRIGIO, color: "auto" }, ...base, ...(base.size ? {} : { size: hp(8.5) }) }));
    }
    last = m.index + t.length;
  }
  plain(text.slice(last));
  return out;
}

const para = (text, opts = {}) => new Paragraph({ style: "Testo", children: runs(text), ...opts });

// ---- Tabelle ----
const lineBorder = { style: BorderStyle.SINGLE, size: 4, color: LINEE };
const noBorder = { style: BorderStyle.NONE, size: 0, color: "FFFFFF" };
function table(heads, rows, perc) {
  const widths = perc.map((p) => Math.round(COL * p / 100));
  widths[widths.length - 1] = COL - widths.slice(0, -1).reduce((a, b) => a + b, 0);
  const borders = { top: lineBorder, bottom: lineBorder, left: noBorder, right: noBorder };
  const cell = (children, w, fill) => new TableCell({
    width: { size: w, type: WidthType.DXA }, borders, verticalAlign: VerticalAlign.CENTER,
    shading: { type: ShadingType.CLEAR, fill, color: "auto" },
    margins: { top: pt(5), bottom: pt(5), left: pt(7), right: pt(7) }, children,
  });
  const head = new TableRow({
    tableHeader: true, cantSplit: true,
    children: heads.map((h, i) => cell([new Paragraph({ style: "Cella", children: [new TextRun({ text: h.toUpperCase(), font: F.sb, size: hp(7.2), color: "FFFFFF", characterSpacing: 10 })] })], widths[i], NAVY)),
  });
  const body = rows.map((r, j) => new TableRow({
    cantSplit: true,
    children: r.map((t, i) => cell([new Paragraph({ style: "Cella", children: runs(t, i === 0 ? { bold: true, color: NAVY, size: hp(8.3) } : { size: hp(8.3) }) })], widths[i], j % 2 ? GRIGIO : "FFFFFF")),
  }));
  return [new Table({ width: { size: COL, type: WidthType.DXA }, columnWidths: widths, layout: TableLayoutType.FIXED, rows: [head, ...body] }), spacer(6)];
}

// ---- Box (suggerimento, nota) e codice: una cella con la barra a sinistra ----
function boxTable(children, fill, bar) {
  return new Table({
    width: { size: COL, type: WidthType.DXA }, columnWidths: [COL], layout: TableLayoutType.FIXED,
    rows: [new TableRow({ cantSplit: true, children: [new TableCell({
      width: { size: COL, type: WidthType.DXA },
      borders: { left: { style: BorderStyle.SINGLE, size: 24, color: bar }, top: noBorder, bottom: noBorder, right: noBorder },
      shading: { type: ShadingType.CLEAR, fill, color: "auto" },
      margins: { top: pt(10), bottom: pt(10), left: pt(13), right: pt(13) }, children,
    })] })],
  });
}
function box(kind, label, paras) {
  const nota = kind === "nota";
  const lab = new Paragraph({ style: "Etichetta", children: [new TextRun({ text: label.toUpperCase(), font: F.sb, size: hp(7), color: nota ? NAVY : TEAL, characterSpacing: 16 })] });
  return [boxTable([lab, ...paras.map((t) => new Paragraph({ style: "Testo", spacing: { after: 0 }, children: runs(t) }))], nota ? "FFF6DD" : "E6FAFF", nota ? GIALLO : CIANO), spacer(8)];
}
function code(lang, lines) {
  const lab = new Paragraph({ alignment: AlignmentType.RIGHT, spacing: { after: pt(2) }, children: [new TextRun({ text: lang.toUpperCase(), font: F.sb, size: hp(7), color: TEAL, characterSpacing: 16 })] });
  const ls = lines.map((l) => new Paragraph({ style: "Codice", children: [new TextRun({ text: l, font: F.mono, size: hp(8.5), color: l.startsWith("//") ? AZZ : NAVY })] }));
  return [boxTable([lab, ...ls], GRIGIO, CIANO), spacer(8)];
}

const spacer = (after) => new Paragraph({ spacing: { before: 0, after: pt(after), line: pt(after || 1), lineRule: "exact" }, children: [] });

function stato(s) {
  const colors = { "completata": TEAL, "in corso": GIALLO, "da fare": AZZ };
  return [new Paragraph({ style: "Testo", spacing: { after: pt(8) }, children: [
    new TextRun({ text: "STATO   ", font: F.sb, size: hp(7), color: TEAL, characterSpacing: 16 }),
    new TextRun({ text: "●  ", font: F.mono, size: hp(9), color: colors[s] || AZZ }),
    new TextRun({ text: s.charAt(0).toUpperCase() + s.slice(1), font: F.sb, size: hp(9.5), color: NAVY }),
  ] })];
}

let listCount = 0;
function list(kind, items) {
  const instance = ++listCount;
  return [...items.map((t) => new Paragraph({ style: "Testo", spacing: { after: pt(3) }, numbering: { reference: kind === "ol" ? "numeri" : "punti", level: 0, instance }, children: runs(t) })), spacer(4)];
}

function blocco(b) {
  const [k, ...a] = b;
  switch (k) {
    case "p": return [para(a[0])];
    case "h2": return [new Paragraph({ style: "Passo", children: [new TextRun(a[0])] })];
    case "ul": case "ol": return list(k, a[0]);
    case "table": return table(a[0], a[1], a[2]);
    case "box": return box(a[0], a[1], a[2]);
    case "code": return code(a[0], a[1]);
    case "stato": return stato(a[0]);
    default: throw new Error("blocco sconosciuto: " + k);
  }
}

const num = (i) => String(i + 1).padStart(2, "0");

// ---- Grafica ancorata alla pagina, dietro al testo ----
function floating(file, x, y, w, h) {
  return new ImageRun({
    type: "png", data: G(file), transformation: { width: px(w), height: px(h) },
    floating: {
      horizontalPosition: { relative: HorizontalPositionRelativeFrom.PAGE, offset: emu(x) },
      verticalPosition: { relative: VerticalPositionRelativeFrom.PAGE, offset: emu(y) },
      behindDocument: true, allowOverlap: true, lockAnchor: true, wrap: { type: TextWrappingType.NONE },
    },
  });
}

const page = (margin) => ({ page: { size: { width: pt(PW), height: pt(PH) }, margin } });
const empty = () => ({ default: new Header({ children: [new Paragraph({ children: [] })] }) });
const emptyF = () => ({ default: new Footer({ children: [new Paragraph({ children: [] })] }) });

// Copertina: la grafica a pagina intera, titolo e sottotitolo come testo vero.
const copertina = {
  properties: page({ top: 0, bottom: 0, left: 0, right: 0, header: 0, footer: 0 }),
  headers: empty(), footers: emptyF(),
  children: [
    new Paragraph({ spacing: { before: 0, after: 0 }, children: [floating("copertina.png", 0, 0, PW, PH)] }),
    new Paragraph({ indent: { left: pt(45.4), right: pt(45) }, spacing: { before: pt(600), after: pt(14), line: pt(42), lineRule: "exact" },
      children: [new TextRun({ text: C.titolo, font: F.r, bold: true, size: hp(40), color: "F2F7FF" })] }),
    new Paragraph({ indent: { left: pt(45.4) }, spacing: { before: 0, after: 0 },
      children: [new TextRun({ text: C.sottotitolo, font: F.r, size: hp(10), color: "A3C0E8" })] }),
  ],
};

// Indice: pagina bianca, una riga per sezione con il numero di pagina vero.
const indice = {
  properties: page({ top: pt(80), bottom: pt(70), left: pt(57), right: pt(57), header: 0, footer: 0 }),
  headers: empty(), footers: emptyF(),
  children: [
    new Paragraph({ style: "TitoloDoc", children: [new TextRun("Indice")] }),
    spacer(10),
    ...C.sezioni.map((s, i) => new Paragraph({
      tabStops: [{ type: TabStopType.RIGHT, position: COL }],
      spacing: { before: pt(9), after: pt(9) },
      border: { bottom: { style: BorderStyle.SINGLE, size: 4, color: LINEE, space: 9 } },
      children: [
        new TextRun({ text: num(i), font: F.r, bold: true, size: hp(13), color: CIANO }),
        new TextRun({ text: "   " + s.titolo, font: F.r, bold: true, size: hp(11.5), color: NAVY }),
        new TextRun({ text: "\t" + (PAGINE[s.titolo] || "–"), font: F.r, size: hp(11), color: TEAL }),
      ],
    })),
  ],
};

// Contenuto: testata e piè di pagina su ogni pagina.
const intestazione = new Header({ children: [new Paragraph({
  alignment: AlignmentType.RIGHT, spacing: { before: 0, after: 0 },
  children: [floating("testata.png", 0, 0, 354, 57), new TextRun({ text: C.testata.toUpperCase(), font: F.r, bold: true, size: hp(9.5), color: NAVY, characterSpacing: 24 })],
})] });
const piede = new Footer({ children: [
  new Paragraph({ indent: { left: pt(31) }, spacing: { before: 0, after: pt(4), line: pt(10), lineRule: "exact" }, children: [
    floating("piede.png", 419, PH - 86, PW - 419, 86), floating("lineetta.png", 57, PH - 45, 22, 4),
    new TextRun({ text: "// design & codice", font: F.r, size: hp(8), color: AZZ }),
  ] }),
  new Paragraph({ indent: { left: pt(31) }, spacing: { before: 0, after: 0, line: pt(10), lineRule: "exact" }, children: [
    new TextRun({ text: C.piede.toLowerCase() + " · ", font: F.r, size: hp(8), color: AZZ }),
    new TextRun({ children: [PageNumber.CURRENT], font: F.r, size: hp(8), color: AZZ }),
    new TextRun({ text: "/", font: F.r, size: hp(8), color: AZZ }),
    new TextRun({ children: [PageNumber.TOTAL_PAGES], font: F.r, size: hp(8), color: AZZ }),
  ] }),
] });

const corpo = [
  new Paragraph({ style: "TitoloDoc", children: [new TextRun(C.titolo)] }),
  new Paragraph({ style: "Sottotitolo", children: [new TextRun(C.sottotitolo)] }),
  ...C.intro.map((t) => para(t.replace("{aggiornato}", C.aggiornato))),
  spacer(4),
];
C.sezioni.forEach((s, i) => {
  // Una sezione che in fondo alla pagina avrebbe meno di 230 pt parte dalla pagina dopo
  // (genera.py lo vede nel PDF e lo segna in pagine.json).
  const salta = (PAGINE.__salti || []).includes(s.titolo);
  corpo.push(new Paragraph({ style: "TitoloSezione", pageBreakBefore: salta, children: [
    new TextRun({ text: num(i), color: CIANO }), new TextRun({ text: "   " + s.titolo }),
  ] }));
  s.blocchi.forEach((b) => corpo.push(...blocco(b)));
});

const contenuto = {
  properties: page({ top: pt(88), bottom: pt(100), left: pt(57), right: pt(57), header: pt(20), footer: pt(22) }),
  headers: { default: intestazione }, footers: { default: piede },
  children: corpo,
};

// ---- Stili con nome, riusabili in Word ----
const style = (id, name, run, paragraph) => ({ id, name, basedOn: "Normal", next: "Testo", quickFormat: true, run, paragraph });
const doc = new Document({
  creator: "Daniele Camnasio", title: C.titolo, description: C.sottotitolo,
  styles: {
    default: { document: { run: { font: F.r, size: hp(9.5), color: TESTO } } },
    paragraphStyles: [
      style("Testo", "Testo", { font: F.r, size: hp(9.5), color: TESTO }, { spacing: { before: 0, after: pt(6), line: pt(14), lineRule: "exact" } }),
      style("Cella", "Cella", { font: F.r, size: hp(8.3), color: TESTO }, { spacing: { before: 0, after: 0, line: pt(11), lineRule: "atLeast" } }),
      style("TitoloDoc", "Titolo documento", { font: F.r, bold: true, size: hp(24), color: NAVY }, { spacing: { before: 0, after: pt(4), line: pt(29), lineRule: "exact" }, keepNext: true }),
      style("Sottotitolo", "Sottotitolo", { font: F.r, size: hp(11.5), color: TEAL }, { spacing: { before: 0, after: pt(12) }, keepNext: true }),
      style("TitoloSezione", "Titolo sezione", { font: F.r, bold: true, size: hp(14), color: NAVY }, { spacing: { before: pt(18), after: pt(8) }, keepNext: true, keepLines: true, outlineLevel: 0 }),
      style("Passo", "Sottotitolo sezione", { font: F.sb, size: hp(11), color: NAVY }, { spacing: { before: pt(10), after: pt(5) }, keepNext: true, outlineLevel: 1 }),
      style("Etichetta", "Etichetta", { font: F.sb, size: hp(7), color: TEAL }, { spacing: { before: 0, after: pt(4) }, keepNext: true }),
      style("Codice", "Codice", { font: F.mono, size: hp(8.5), color: NAVY }, { spacing: { before: 0, after: 0, line: pt(12), lineRule: "exact" } }),
      style("Didascalia", "Didascalia", { font: F.r, size: hp(8), color: AZZ }, { alignment: AlignmentType.CENTER, spacing: { before: pt(4), after: pt(10) } }),
    ],
  },
  numbering: { config: [
    { reference: "punti", levels: [{ level: 0, format: LevelFormat.BULLET, text: "•", alignment: AlignmentType.LEFT,
      style: { paragraph: { indent: { left: pt(20), hanging: pt(12) } }, run: { font: F.r, size: hp(11), color: CIANO } } }] },
    { reference: "numeri", levels: [{ level: 0, format: LevelFormat.DECIMAL, text: "%1.", alignment: AlignmentType.LEFT,
      style: { paragraph: { indent: { left: pt(22), hanging: pt(16) } }, run: { font: F.sb, size: hp(9.5), color: TEAL } } }] },
  ] },
  sections: [copertina, indice, contenuto],
});

Packer.toBuffer(doc).then((b) => { fs.writeFileSync(OUT, b); console.log("scritto", OUT); });
