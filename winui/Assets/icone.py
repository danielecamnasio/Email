"""Le icone dell'app dai suoi SVG, ritagliate sul disegno (senza l'alone delle ombre) e centrate
in un quadrato, così in Start, sulla barra delle applicazioni e nella barra del titolo il disegno
riempie lo spazio come quello delle altre app.

    python3 winui/Assets/icone.py

AppIcon.svg   → AppIcon.ico (16-256 px: Email.exe, Start, barra delle applicazioni) e AppIcon.png
TitleIcon.svg → TitleIcon.png (disegnata a 80 px)
TitleLogoLight.svg → anche DeskloftIcon.ico e .png (la D del logo, da sola: l'installer) e le immagini BMP della procedura d'installazione (winui/installer)
TitleLogoLight.svg, TitleLogoDark.svg → .png alti 80 px (barra del titolo, mostrati alti 20 px: la D alta quanto l'icona di prima)
CalendarIcon.svg, PeopleIcon.svg, TasksIcon.svg, DocumentsIcon.svg, SheetsIcon.svg, SlidesIcon.svg → .ico (collegamenti e jump list) e .png a 96 px
DriveRail.svg → anche DriveTray.ico e DriveTrayDark.ico (la nuvola in un colore: l'icona di Drive vicino all'orologio)
DocumentsFile.svg, SheetsFile.svg, SlidesFile.svg (i file di Documenti, Tabelle e Presentazioni) → .ico (icona dei file in Esplora file) e .png a 64 px (Drive)
MailRail.svg, CalendarRail.svg, PeopleRail.svg, TasksRail.svg, DocumentsRail.svg, DriveRail.svg, SheetsRail.svg, SlidesRail.svg (senza quadrato e lettera) → .png a 96 px (barra dei moduli) e .ico (jump list e collegamenti nel menu Start)
Serve rsvg-convert e Pillow."""
import os, subprocess, tempfile
from PIL import Image

QUI = os.path.dirname(os.path.abspath(__file__))

def quadrato(svg, margine=0.0):
    """Il disegno di `svg` in un quadrato, a filo dei suoi bordi più `margine` (frazione del lato)."""
    with tempfile.TemporaryDirectory() as t:
        png = os.path.join(t, "a.png")
        subprocess.run(["rsvg-convert", "-w", "1024", "-h", "1024", svg, "-o", png], check=True)
        im = Image.open(png).convert("RGBA")
    l, t_, r, b = im.split()[3].point(lambda v: 255 if v > 40 else 0).getbbox()
    lato = max(r - l, b - t_) * (1 + 2 * margine)
    cx, cy = (l + r) / 2, (t_ + b) / 2
    box = [round(cx - lato / 2), round(cy - lato / 2), round(cx + lato / 2), round(cy + lato / 2)]
    sq = Image.new("RGBA", (box[2] - box[0], box[3] - box[1]))
    sq.paste(im.crop((max(box[0], 0), max(box[1], 0), min(box[2], 1024), min(box[3], 1024))), (max(0, -box[0]), max(0, -box[1])))
    return sq

app = quadrato(os.path.join(QUI, "AppIcon.svg"), 0.01)
misure = [16, 20, 24, 32, 40, 48, 64, 256]
imgs = [app.resize((s, s), Image.LANCZOS) for s in misure]
imgs[-1].save(os.path.join(QUI, "AppIcon.ico"), sizes=[(s, s) for s in misure], append_images=imgs[:-1])
app.resize((48, 48), Image.LANCZOS).save(os.path.join(QUI, "AppIcon.png"))
titolo = quadrato(os.path.join(QUI, "TitleIcon.svg"), 0.0)
titolo.resize((80, 80), Image.LANCZOS).save(os.path.join(QUI, "TitleIcon.png"))
# Deskloft's own icon, without the E: the installer's, and the app's in Settings › App.
imgs = [titolo.resize((s, s), Image.LANCZOS) for s in misure]
imgs[-1].save(os.path.join(QUI, "TitleIcon.ico"), sizes=[(s, s) for s in misure], append_images=imgs[:-1])
def logo(nome):
    """Il logo con la parola, ritagliato sul disegno: alto 80 px, largo quanto serve."""
    with tempfile.TemporaryDirectory() as t:
        png = os.path.join(t, "a.png")
        subprocess.run(["rsvg-convert", "-h", "1200", os.path.join(QUI, nome + ".svg"), "-o", png], check=True)
        im = Image.open(png).convert("RGBA")
    box = im.split()[3].point(lambda v: 255 if v > 40 else 0).getbbox()
    im = im.crop(box)
    im.resize((round(im.width * 80 / im.height), 80), Image.LANCZOS).save(os.path.join(QUI, nome + ".png"))

logo("TitleLogoLight")
logo("TitleLogoDark")
for nome in ("CalendarIcon", "PeopleIcon", "TasksIcon", "DocumentsIcon", "SheetsIcon", "SlidesIcon"):
    sq = quadrato(os.path.join(QUI, nome + ".svg"), 0.01)
    imgs = [sq.resize((s, s), Image.LANCZOS) for s in misure]
    imgs[-1].save(os.path.join(QUI, nome + ".ico"), sizes=[(s, s) for s in misure], append_images=imgs[:-1])
    sq.resize((96, 96), Image.LANCZOS).save(os.path.join(QUI, nome + ".png"))
for nome in ("MailRail", "CalendarRail", "PeopleRail", "TasksRail", "DocumentsRail", "DriveRail", "SheetsRail", "SlidesRail"):
    sq = quadrato(os.path.join(QUI, nome + ".svg"), 0.01)
    sq.resize((96, 96), Image.LANCZOS).save(os.path.join(QUI, nome + ".png"))
    # Every one as .ico too: the jump list and the Start menu's link to each app.
    imgs = [sq.resize((s, s), Image.LANCZOS) for s in misure]
    imgs[-1].save(os.path.join(QUI, nome + ".ico"), sizes=[(s, s) for s in misure], append_images=imgs[:-1])

for nome in ("DocumentsFile", "SheetsFile", "SlidesFile"):
    sq = quadrato(os.path.join(QUI, nome + ".svg"), 0.01)
    sq.resize((64, 64), Image.LANCZOS).save(os.path.join(QUI, nome + ".png"))
    imgs = [sq.resize((s, s), Image.LANCZOS) for s in misure]
    imgs[-1].save(os.path.join(QUI, nome + ".ico"), sizes=[(s, s) for s in misure], append_images=imgs[:-1])

# Drive's icon by the clock: its cloud in one colour, white for a dark taskbar (DriveTray) and
# near black for a light one (DriveTrayDark); the soft shadow left out.
nuvola = quadrato(os.path.join(QUI, "DriveRail.svg"), 0.04)
forma = nuvola.split()[3].point(lambda v: 255 if v > 150 else 0)
for nome, colore in (("DriveTray", (255, 255, 255)), ("DriveTrayDark", (32, 32, 32))):
    tinta = Image.new("RGBA", nuvola.size, colore + (0,))
    tinta.putalpha(forma)
    imgs = [tinta.resize((s, s), Image.LANCZOS) for s in misure]
    imgs[-1].save(os.path.join(QUI, nome + ".ico"), sizes=[(s, s) for s in misure], append_images=imgs[:-1])

# Deskloft's own icon: the D of its logo, alone. The installer's icon (Deskloft-Setup.exe), the
# app's in Settings › App, and its wizard's pictures (BMP, on white, as Inno Setup wants them).
with tempfile.TemporaryDirectory() as t:
    png = os.path.join(t, "logo.png")
    subprocess.run(["rsvg-convert", "-h", "1024", os.path.join(QUI, "TitleLogoLight.svg"), "-o", png], check=True)
    logo = Image.open(png).convert("RGBA")
alpha = logo.split()[3].point(lambda v: 255 if v > 40 else 0)
w, h = logo.size
cols = [alpha.crop((x, 0, x + 1, h)).getbbox() is not None for x in range(w)]
start = cols.index(True)
end = start
while end < w and cols[end]:
    end += 1
d = logo.crop((start, 0, end, h))
d = d.crop(d.split()[3].point(lambda v: 255 if v > 40 else 0).getbbox())
lato = round(max(d.size) * 1.12)
quad = Image.new("RGBA", (lato, lato))
quad.paste(d, ((lato - d.width) // 2, (lato - d.height) // 2), d)
imgs = [quad.resize((s, s), Image.LANCZOS) for s in misure]
imgs[-1].save(os.path.join(QUI, "DeskloftIcon.ico"), sizes=[(s, s) for s in misure], append_images=imgs[:-1])
quad.resize((96, 96), Image.LANCZOS).save(os.path.join(QUI, "DeskloftIcon.png"))
def bianco(size, box):
    fondo = Image.new("RGB", size, "white")
    piccolo = quad.resize((box, box), Image.LANCZOS)
    fondo.paste(piccolo, ((size[0] - box) // 2, (size[1] - box) // 2), piccolo)
    return fondo
bianco((55, 58), 48).save(os.path.join(QUI, "..", "installer", "WizardSmall.bmp"))
bianco((110, 116), 96).save(os.path.join(QUI, "..", "installer", "WizardSmall2x.bmp"))
bianco((164, 314), 120).save(os.path.join(QUI, "..", "installer", "WizardLarge.bmp"))
bianco((328, 628), 240).save(os.path.join(QUI, "..", "installer", "WizardLarge2x.bmp"))
print("icone rifatte in", QUI)
