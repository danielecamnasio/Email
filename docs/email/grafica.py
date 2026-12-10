"""La grafica del documento delle tappe (design "Design & Codice"): testata, piè di pagina e
copertina, disegnati con ReportLab e salvati in PNG a 300 dpi in grafica/. Nessun testo: titoli,
numeri di pagina e scritte sono testo vero nel Word (genera.js)."""
import os, subprocess, tempfile
from reportlab.pdfgen import canvas
from reportlab.lib.pagesizes import A4
from reportlab.lib.colors import HexColor, white

NAVY = HexColor("#0B1F3A"); BLU = HexColor("#143C71"); CIANO = HexColor("#00D4FF")
TEAL = HexColor("#037891"); AZZ = HexColor("#376CB3"); GIALLO = HexColor("#FFBA0A")
W, H = A4
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "grafica")

def dots(c, x, y, cols, rows, step=6.5, r=0.8, col=AZZ):
    c.setFillColor(col)
    for i in range(cols):
        for j in range(rows):
            c.circle(x + i * step, y - j * step, r, stroke=0, fill=1)

def hatch(c, x, y, s=26, col=AZZ, n=7):
    c.saveState(); p = c.beginPath(); p.rect(x, y, s, s); c.clipPath(p, stroke=0)
    c.setStrokeColor(col); c.setLineWidth(1.2)
    for k in range(-n, n + 1):
        o = k * s / n
        c.line(x + o, y, x + o + s, y + s)
    c.restoreState()

def ring(c, cx, cy, r, w=3.6, col=CIANO):
    c.setStrokeColor(col); c.setLineWidth(w); c.circle(cx, cy, r, stroke=1, fill=0)

def header_guida(c):
    hw, hh = 354, 57
    c.saveState(); p = c.beginPath(); p.rect(0, H - hh, hw, hh); c.clipPath(p, stroke=0)
    c.setFillColor(NAVY); c.rect(0, H - hh, hw, hh, stroke=0, fill=1)
    c.setFillColor(BLU); c.circle(320, H - 8, 34, stroke=0, fill=1)
    c.restoreState()
    ring(c, 286, H - 28, 19)
    dots(c, 57, H - 19, 8, 3)
    c.setFillColor(TEAL); c.rect(209, H - 41, 20, 20, stroke=0, fill=1)
    hatch(c, 244, H - 48, 20)
    c.setFillColor(GIALLO); c.circle(340, H - 44, 6, stroke=0, fill=1)

def footer_guida(c):
    x0, fh = 419, 86
    c.saveState(); p = c.beginPath(); p.rect(x0, 0, W - x0, fh); c.clipPath(p, stroke=0)
    c.setFillColor(NAVY); c.rect(x0, 0, W - x0, fh, stroke=0, fill=1)
    c.setFillColor(BLU); c.circle(W - 15, 0, 48, stroke=0, fill=1)
    ring(c, 475, 68, 25)
    c.restoreState()
    dots(c, 445, 52, 4, 3, step=7, col=white)
    hatch(c, 520, 14, 26)
    c.setFillColor(GIALLO); c.circle(569, 69, 7, stroke=0, fill=1)

def dash(c):
    c.setStrokeColor(CIANO); c.setLineWidth(2.2); c.line(57, 43, 79, 43)

def cover(c):
    c.setFillColor(NAVY); c.rect(0, 0, W, H, stroke=0, fill=1)
    c.setFillColor(BLU); c.circle(505.5, H - 188.5, 135.5, stroke=0, fill=1)
    ring(c, 505.5, H - 188.5, 82, w=10)
    c.setFillColor(GIALLO); c.circle(597.4, H - 87, 26.6, stroke=0, fill=1)
    c.setFillColor(TEAL); c.rect(355.5, H - 178.9, 96.8, 96.8, stroke=0, fill=1)
    dots(c, 341, H - 275.6, 5, 5, step=16.95, r=3.4, col=HexColor("#7FA4D6"))
    c.saveState(); p = c.beginPath(); p.rect(530, H - 348.2, 82.2, 82.2); c.clipPath(p, stroke=0)
    c.setStrokeColor(AZZ); c.setLineWidth(1.6)
    for k in range(16):
        x = 462.0 + k * 9.69
        c.line(x, H - 266.0, x + 82.2, H - 348.2)
    c.restoreState()

def render(name, draw, x, y, w, h):
    """Disegna `draw` sulla pagina A4 e ne salva il riquadro (x, y, w, h) in PNG a 300 dpi."""
    with tempfile.TemporaryDirectory() as t:
        pdf = os.path.join(t, "a.pdf")
        c = canvas.Canvas(pdf, pagesize=(w, h))
        c.translate(-x, -y)
        draw(c)
        c.showPage(); c.save()
        subprocess.run(["pdftoppm", "-r", "300", "-png", "-singlefile", pdf, os.path.join(OUT, name)], check=True)

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    render("testata", header_guida, 0, H - 57, 354, 57)
    render("piede", footer_guida, 419, 0, W - 419, 86)
    render("lineetta", dash, 57, 41, 22, 4)
    render("copertina", cover, 0, 0, W, H)
    print("grafica in", OUT)
