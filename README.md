<p align="center">
  <img src="winui/Assets/AppIcon.svg" alt="Icona di Email" width="128">
</p>

<h1 align="center">Email</h1>

<p align="center">
  <b>Client di posta per Windows con interfaccia nativa WinUI 3 e Fluent Design, e motore in Rust.</b>
</p>

---

## Cos'è

Email è un client di posta desktop per Windows. L'interfaccia è un'app **WinUI 3** in C# e
XAML, con l'aspetto di Windows 11: sfondo Mica, barra del titolo integrata, controlli Fluent. Il
**motore** che scarica, conserva e invia la posta è scritto in **Rust**.

La posta viene conservata sul computer, quindi si può leggere anche senza connessione.

> **Stato:** in sviluppo. Si possono già aggiungere account, leggere, scrivere, rispondere e
> spostare la posta; la Tappa 3 aspetta la prova con un account vero (vedi [Tappe](#tappe)).

## Cosa fa oggi

**Barra multifunzione**
- Schede **Home** (nuovo, elimina, archivia, ignora, rispondi, sposta, letto, contrassegna, fissa in alto, categorizza, posticipa, annulla), **Invia/ricevi**, **Cartella** (nuova, rinomina, elimina, segna tutti come letti, pulisci), **Visualizza** (ordina, filtro, Posta evidenziata) e **Lettura**
- Messaggi **HTML formattati** (colori, tabelle, immagini), ricostruiti dall'app senza script e senza collegamenti alla rete
- Immagini da Internet scaricate solo con **Mostra immagini**, o sempre per i mittenti scelti

**Elenco e impostazioni**
- Titoli nell'elenco (Oggi, Ieri…) e vista per **conversazioni**
- **Impostazioni**: tema chiaro/scuro, colore di accento, elenco compatto, account, **firme** per ogni account
- **Scorciatoie da tastiera** in tutta la finestra (F1 le elenca)

**Calendario, Persone, Attività**
- Barra a sinistra per passare tra **Posta, Persone, Calendario e Attività**
- Ogni modulo ha la sua **barra multifunzione**, estesa o compatta come quella della posta
- **Calendario** giorno, settimana e mese: nuovi eventi, modifiche, inviti (accetta, forse, rifiuta)
- **Persone**: contatti con ricerca, scheda, nuovo, modifica, scrivi un messaggio
- **Attività**: da fare, prossimi 7 giorni, scadute, completate; scadenza e priorità
- **Note**: foglietti colorati con ricerca, nella scheda Note di Attività
- **Altri calendari**: quello di un'altra persona e i calendari Internet (iCal)

**Avvio**
- `Email.exe --calendario`, `--persone`, `--attivita`, `--nuovo` aprono direttamente quel modulo; una sola finestra alla volta
- Clic destro sull'icona nella barra delle applicazioni: Nuovo messaggio, Calendario, Persone

**Strumenti**
- **Regole** per smistare la posta che arriva, con Applica ora
- **Passaggi rapidi**: più azioni insieme in un clic
- **Risposte automatiche** quando sei via (se il server lo permette)
- **Stampa**: messaggi, calendario, persone e attività in PDF
- **File PST e OST** di Outlook: importa ed esporta
- **S/MIME e OpenPGP**: importa certificato e chiavi, firma e cifratura

**Account**
- Barra **estesa** o **compatta**, a scelta con la freccetta in basso a destra della barra; se
  la finestra è stretta, le barre scorrono di lato con le frecce o la rotellina
- **Impostazioni** dall'ingranaggio nella barra del titolo: una finestra a parte, con le sezioni
  (Account, File di dati, Generale, Posta, Calendario, Persone), le loro pagine e la ricerca
- Barra del titolo e barra laterale in **acrilico**; le finestre delle impostazioni seguono il tema
- **Menu del tasto destro** su messaggi, cartelle e nome dell'account

**Account**
- **Aggiungi account** a pagina intera in tre passi (provider, accesso, personalizza): i server
  vengono cercati da soli dall'indirizzo, e prima di salvare l'app verifica l'accesso a ognuno;
  alla fine scegli nome, colore e firma dell'account
- **Scrivere**: grassetto, corsivo, barrato, elenchi puntati e numerati, link e immagini nel testo;
  i nomi suggeriti mentre scrivi A, Cc e Ccn, **Controlla nomi**, **modelli** da salvare e
  inserire, priorità alta e conferma di lettura; il controllo ortografico di Windows in italiano
- **Posta indesiderata**: segnala, non indesiderata, blocca il mittente, mittenti attendibili e
  bloccati (Impostazioni › Posta › Posta indesiderata)
- **Allegati**: anteprima di immagini, testi e messaggi allegati, **Salva tutti gli allegati**
- **Preferiti** in cima alle cartelle, con Tutta la Posta in arrivo e Tutta la Posta inviata di
  ogni account insieme (tasto destro su una cartella › Aggiungi ai Preferiti); si spengono in
  Impostazioni › Posta › Preferiti e posta unificata
- **Promemoria** degli eventi: una notifica e la finestra Promemoria per posticipare o ignorare
- **Area di notifica**: chiudendo la finestra Email può restare accanto all'orologio, avviarsi lì
  e mostrare i messaggi da leggere; **notifiche** con un suono per ogni account
- **Accesso con Google e Microsoft** dal browser (Outlook.com compreso), dopo aver inserito in
  Impostazioni › Account i codici della registrazione dell'app presso Google e Microsoft
- Le tre colonne (cartelle, elenco, lettura) si **allargano e stringono** trascinando il bordo tra l'una e l'altra
- **Rinomina account** dal tasto destro sul nome o dalle Impostazioni
- Nella colonna delle cartelle, una **freccia** per mostrare o nascondere le cartelle di ogni
  account e un **semaforo** sullo stato: Connesso, In connessione, Disconnesso
- **Rimuovi account**: clic destro sul nome dell'account nella colonna delle cartelle (la posta sul server non viene toccata)
- Password nel **Gestore credenziali** di Windows (sotto il nome `Email`), mai nei file dell'app
- Avviso **Accedi di nuovo** quando il server rifiuta la password salvata

**Leggere**
- Finestra a tre riquadri, aperta a schermo intero: **cartelle**, **elenco dei messaggi** e
  **riquadro di lettura**
- Messaggi non letti evidenziati, con contrassegno e indicatore degli allegati
- Indirizzi web ed email nel testo come **link**, aperti solo se li clicchi
- **Allegati**: si aprono con un clic, si salvano con il tasto destro
- **Ricerca** dalla barra del titolo (`from:`, `subject:`, `has:attachment`, `is:unread` e altri)
- **Notifiche** di Windows per la posta nuova; cliccandone una si apre il messaggio

**Scrivere**
- **Nuovo messaggio**, **Rispondi**, **Rispondi a tutti**, **Inoltra**, nel riquadro di scrittura
- **Invia**, **Allega**, **Salva bozza**, **Scarta**
- Conferma prima di inviare se manca l'oggetto, se un indirizzo somiglia a uno che conosci senza
  esserlo, se il testo cita un allegato che non c'è o se molti destinatari vedono gli indirizzi
  degli altri

**Organizzare**
- **Elimina**, **Archivia**, **Sposta in** (anche trascinando i messaggi su una cartella),
  **Letto / non letto**, **Contrassegna**, **Annulla**, **Invia/ricevi**
- **Casella di esempio** per provare l'app senza un account vero

**Scorciatoie**

| Tasti | Azione |
|---|---|
| `Ctrl+N` | Nuovo messaggio |
| `Ctrl+R` | Rispondi |
| `Ctrl+Maiusc+R` | Rispondi a tutti |
| `Ctrl+F` | Inoltra |
| `Ctrl+Invio` | Invia (mentre scrivi) |
| `Canc` | Elimina |
| `Backspace` | Archivia |
| `Ctrl+Maiusc+V` | Sposta in un'altra cartella |
| `Ins` | Contrassegna |
| `Ctrl+Q / Ctrl+U` | Segna come letto / da leggere |
| `Ctrl+Z` | Annulla |
| `Ctrl+. / Ctrl+,` | Messaggio successivo / precedente |
| `Ctrl+E` | Cerca |
| `Ctrl+Maiusc+I` | Posta in arrivo |
| `Ctrl+Maiusc+E` | Nuova cartella |
| `F9` | Invia/ricevi |
| `F1` | Elenco delle scorciatoie |

## Account supportati

| Provider | Come si accede |
|---|---|
| Gmail (`gmail.com`, `googlemail.com`) | Con una **password per le app** (serve la verifica in due passaggi): si crea su `myaccount.google.com/apppasswords`; server riconosciuti subito; calendario e contatti tramite i server CalDAV e CardDAV di Google (da verificare con la password per le app) |
| Libero Mail (`libero.it`, `iol.it`, `inwind.it`, `blu.it`, `giallo.it`) | Con la password dell'account; server riconosciuti subito |
| Yahoo Mail (`yahoo.com`, `yahoo.it`, `ymail.com`, `rocketmail.com`) | Con una **password per le app**, da creare nelle impostazioni di sicurezza di Yahoo; server riconosciuti subito, con calendario e contatti |
| iCloud Mail (`icloud.com`, `me.com`, `mac.com`) | Con una **password specifica per le app**, da creare nelle impostazioni del tuo account Apple; server riconosciuti subito, con calendario e contatti |
| Infomaniak (`ik.me`, `ikmail.com`, `etik.com`) | Posta riconosciuta subito (`mail.infomaniak.com`). Calendario e contatti: Impostazioni › Account › **Calendario e contatti…**, con il nome utente breve (come `AB12345`) e la password per le app presi da `config.infomaniak.com` |
| Tiscali Mail (`tiscali.it`) | Posta riconosciuta subito (`imap.tiscali.it`, `smtp.tiscali.it`); calendario e contatti non offerti ad altre app |
| Virgilio Mail (`virgilio.it`) | Posta riconosciuta subito (`in.virgilio.it`, `out.virgilio.it`); con Password Sicura serve una password per le app |
| TIM Mail (`tim.it`, `alice.it`, `tin.it`) | Posta riconosciuta subito, con STARTTLS sulle porte 143 e 587; TIM accetta le app di posta solo per le caselle collegate a una linea TIM |
| GMX (`gmx.com`, `gmx.net`, `gmx.de`, `gmx.at`, `gmx.ch` e altri) | Posta riconosciuta subito (`imap.gmx.com` o `imap.gmx.net`); va prima attivato l'accesso IMAP nelle impostazioni di GMX |
| Aruba, Tiscali, domini propri e altri IMAP | Con la password dell'account; server cercati in rete |
| Outlook.com, Hotmail, Microsoft 365 | Serve l'accesso con Microsoft (OAuth): non ancora disponibile in questa build, perché richiede un'app registrata presso Microsoft |

L'accesso con il browser (OAuth) per Microsoft e Google si attiva inserendo i codici di un'app
registrata come secrets del repository (`MAILCRAFT_MICROSOFT_CLIENT_ID`,
`MAILCRAFT_GOOGLE_CLIENT_ID`, `MAILCRAFT_GOOGLE_CLIENT_SECRET`).

## Scaricare e avviare

1. Apri la scheda **[Actions](../../actions)** del repository e scegli l'ultima esecuzione
   riuscita di **WinUI app** (serve essere collegati a GitHub).
2. In fondo alla pagina scarica **Email-win-x64** ed estrai lo zip in una cartella.
3. Avvia **`Email.exe`**. Al primo avvio Windows SmartScreen può bloccarlo, perché l'eseguibile
   non è firmato: scegli **Ulteriori informazioni**, poi **Esegui comunque**.

Non serve installare niente: la cartella contiene tutto. Per partire direttamente con la casella
di esempio, avvia `Email.exe --sample`.

La posta e le impostazioni sono salvate in `%LOCALAPPDATA%\Email`. Se l'app non riesce ad
avviarsi, mostra l'errore e lo scrive in `%LOCALAPPDATA%\Email\errori.log`.

**Requisiti:** Windows 10 versione 1809 o successiva, oppure Windows 11, a 64 bit (x64).

## Compilare da sorgente

Servono, su Windows, [Rust](https://rustup.rs) (stabile), il
[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) e **Visual Studio 2022** (anche
Build Tools) con il carico di lavoro per lo sviluppo di app Windows.

```powershell
# 1. I motori: la posta, le presentazioni, le tabelle e i documenti (tre progetti Rust a parte,
#    i motori di DeckCraft, GridCraft e WordCraft)
cargo build --release -p mailcraft-host
cargo build --release --manifest-path apps\slides-host\Cargo.toml
cargo build --release --manifest-path apps\sheets-host\Cargo.toml
cargo build --release --manifest-path apps\docs-host\Cargo.toml

# 2. L'interfaccia, con l'MSBuild di Visual Studio (crea anche le risorse dell'app, resources.pri);
#    prende i motori da target\release e da apps\slides-host, apps\sheets-host e
#    apps\docs-host (target\release di ciascuno) e li mette accanto a Email.exe
msbuild winui\Email.WinUI.csproj /restore /t:Publish /p:Configuration=Release /p:Platform=x64 /p:RuntimeIdentifier=win-x64 /p:PublishDir=out\Email\

# 3. Avvio
winui\out\Email\Email.exe --sample

# 4. Facoltativo: il programma di installazione, con Inno Setup 6
iscc /DSourceDir=..\..\winui\out\Email winui\installer\Deskloft.iss
```

Lo stesso processo gira in automatico su GitHub Actions a ogni modifica
(`.github/workflows/winui.yml`) e si ferma se lo zip non contiene le risorse dell'app.

Le icone si rifanno dagli SVG in `winui/Assets/` con `python3 winui/Assets/icone.py`.

## Come è fatto

| Parte | Cartella | Linguaggio | Compito |
|---|---|---|---|
| Interfaccia | `winui/` | C#, XAML (WinUI 3) | Finestra, riquadri, comandi, finestre di dialogo |
| Ponte | `apps/mailcraft-host/` | Rust | Tiene aperto il motore, conserva le password e dialoga con l'interfaccia |
| Presentazioni | `apps/slides-host/` | Rust | Il motore di [DeckCraft](https://github.com/storytold/deckcraft): apre e salva .pptx, apre .ppt, disegna le diapositive |
| Documenti | `apps/docs-host/` | Rust | Il motore di [WordCraft](https://github.com/storytold/wordcraft): apre .docx, .doc, .odt, .rtf e .txt, impagina, salva .docx, .odt, .rtf, .txt e PDF |
| Tabelle | `apps/sheets-host/` | Rust | Il motore di [GridCraft](https://github.com/storytold/gridcraft): apre .xlsx, .xls, .ods e .csv, calcola le formule, salva .xlsx, .csv e PDF |
| Motore | `crates/` | Rust | Account, sincronizzazione IMAP/SMTP/JMAP/Exchange, cache, ricerca, sicurezza |

L'interfaccia avvia il ponte come processo separato e gli parla in JSON, un oggetto per riga,
sull'input e l'output standard. Ogni azione è un **comando** con un identificativo (`mail.delete`,
`folder.open`…). Dopo ogni modifica, l'interfaccia rilegge lo stato e aggiorna i riquadri; il
ponte la avvisa da solo quando arriva posta o quando una pagina va aperta nel browser.
Avere due processi separati evita codice `unsafe` tra Rust e C#, e un errore del motore non chiude
la finestra.

La guida delle tappe, in Word, è in `docs/email/` insieme allo script che la rigenera
(`python3 docs/email/genera.py`).

## Tappe

| | Tappa | Contenuto |
|---|---|---|
| ✅ | 1. Basi | Ponte verso il motore, progetto WinUI, eseguibile da GitHub Actions |
| ✅ | 2. Lettura | Finestra Fluent a tre riquadri, aperta a schermo intero, con la casella di esempio |
| 🔄 | 3. Posta reale | Account, password nel Gestore credenziali, scrivere, rispondere, inoltrare, allegati, spostare, notifiche |
| ✅ | 4. Uso quotidiano | Barra multifunzione completa, messaggi HTML formattati, categorie, filtri, conversazioni, impostazioni, firme, scorciatoie |
| ✅ | 5. Il resto | Calendario, attività, contatti, regole, S/MIME e OpenPGP, stampa in PDF, file PST |

## Licenza

Distribuito sotto licenza **MIT** oppure **Apache 2.0**, a scelta: vedi [LICENSE-MIT](LICENSE-MIT)
e [LICENSE-APACHE](LICENSE-APACHE).
