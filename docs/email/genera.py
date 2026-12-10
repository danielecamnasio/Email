"""Rigenera il Word della guida delle tappe: grafica (se manca), poi il .docx più volte, finché i
numeri di pagina dell'indice corrispondono alle pagine vere (letti dal PDF che LibreOffice ne fa).

    python3 docs/email/genera.py

Serve: node con il pacchetto docx, LibreOffice, poppler (pdftotext) e i font Outfit e JetBrains
Mono installati (servono a LibreOffice per impaginare come Word)."""
import json, os, re, subprocess, sys, tempfile
import pdfplumber

# Il titolo di una sezione con meno di questo spazio sotto (fino al piè di pagina) va a pagina nuova.
SPAZIO_MIN = 230
PIEDE = 100

QUI = os.path.dirname(os.path.abspath(__file__))
NOME = "[GUIDA] Le tappe di Email con WinUI.docx"
OUT = os.path.join(QUI, NOME)

def pdf_pages(docx, tmp):
    subprocess.run(["soffice", "--headless", "--convert-to", "pdf", "--outdir", tmp, docx], check=True, capture_output=True)
    pdf = os.path.join(tmp, os.path.splitext(os.path.basename(docx))[0] + ".pdf")
    text = subprocess.run(["pdftotext", "-layout", pdf, "-"], check=True, capture_output=True, text=True).stdout
    return pdf, text.split("\f")

def titoli_in_fondo(pdf, titoli):
    """I titoli di sezione con meno di SPAZIO_MIN punti sotto, prima del piè di pagina."""
    trovati = []
    with pdfplumber.open(pdf) as doc:
        for page in doc.pages[2:]:
            for line in page.extract_text_lines():
                for i, t in enumerate(titoli):
                    if re.fullmatch(r"%02d\s+%s" % (i + 1, re.escape(t)), line["text"].strip()):
                        if page.height - line["top"] - PIEDE < SPAZIO_MIN:
                            trovati.append(t)
    return trovati

def main():
    if not os.path.exists(os.path.join(QUI, "grafica", "testata.png")):
        subprocess.run([sys.executable, os.path.join(QUI, "grafica.py")], check=True)
    titoli = json.loads(subprocess.run(["node", "-e", "console.log(JSON.stringify(require(process.argv[1]).sezioni.map(s=>s.titolo)))", os.path.join(QUI, "contenuto.js")], check=True, capture_output=True, text=True).stdout)
    pagine = {}
    with tempfile.TemporaryDirectory() as tmp:
        pj = os.path.join(tmp, "pagine.json")
        salti = []
        for passata in range(8):
            with open(pj, "w") as f:
                json.dump({**pagine, "__salti": salti}, f)
            subprocess.run(["node", os.path.join(QUI, "genera.js"), OUT, pj], check=True, capture_output=True)
            pdf, pages = pdf_pages(OUT, tmp)
            nuove = {}
            for i, t in enumerate(titoli):
                pat = re.compile(r"^\s*%02d\s+%s\s*$" % (i + 1, re.escape(t)), re.M)
                # dalla terza pagina: copertina e indice esclusi
                for n, p in enumerate(pages[2:], start=3):
                    if pat.search(p):
                        nuove[t] = n
                        break
            nuovi_salti = salti + [t for t in titoli_in_fondo(pdf, titoli) if t not in salti][:1]
            if nuove == pagine and nuovi_salti == salti:
                break
            pagine, salti = nuove, nuovi_salti
        mancano = [t for t in titoli if t not in pagine]
        if mancano:
            print("titoli non trovati nel PDF:", mancano, file=sys.stderr)
        subprocess.run(["cp", pdf, os.path.join("/tmp", "anteprima-guida.pdf")])
    subprocess.run(["zip", "-d", OUT, "*/"], capture_output=True)
    print(OUT, "·", len([p for p in pages if p.strip()]), "pagine ·", pagine)

if __name__ == "__main__":
    main()
