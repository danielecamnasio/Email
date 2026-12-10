<h1 align="center">MailCraft</h1>

<p align="center">
  <b>Email local-first: un'alternativa open source e clean-room a Microsoft Outlook, scritta in Rust.</b><br>
  <i>Di Zinadin Zidan e dei contributori di MailCraft.</i>
</p>

<p align="center">
  <a href="https://github.com/ZIDAN44/mailcraft/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/ZIDAN44/mailcraft/actions/workflows/ci.yml/badge.svg"></a>
  <img alt="Licenza: MIT OR Apache-2.0" src="https://img.shields.io/badge/license-MIT%20%2F%20Apache--2.0-0e7c86?style=flat-square">
</p>

<p align="center">
  <a href="https://mailcraft.dev">mailcraft.dev</a> · <a href="https://mailcraft.dev/#download">Download</a> · <a href="CHANGELOG.md">Changelog</a> · <a href="ROADMAP.md">Roadmap</a>
</p>

<p align="center">
  <img src="docs/images/reading.png" alt="MailCraft con la casella di esempio: riquadro delle cartelle, barra multifunzione, Posta in arrivo raggruppata per data e riquadro di lettura" width="100%">
</p>

<table>
<tr>
<td width="50%"><img src="docs/images/search-dark.png" alt="Modalità scura con una ricerca in tutte le caselle di posta" width="100%"></td>
<td width="50%"><img src="docs/images/compose.png" alt="Scrittura di una risposta nel riquadro di lettura" width="100%"></td>
</tr>
</table>

MailCraft offre il flusso di lavoro quotidiano della posta di Outlook con i tuoi server di posta. Tiene
una copia della tua posta sul tuo computer, quindi funziona anche offline.

## Funzionalità

- **Familiare:** tre riquadri, una barra multifunzione e le solite scorciatoie di Outlook. Trascina i messaggi sulle cartelle.
- **Account:** IMAP o POP con SMTP, JMAP ed Exchange Online (Graph) o locale (EWS). Accedi con Microsoft, aggiungi Gmail con una [password per le app](docs/oauth.md#add-the-account-with-an-app-password), consulta *Tutte le caselle Posta in arrivo*, apri file `.pst` e `.ost` ed esporta in `.pst`.
- **Funziona offline:** ogni cartella è conservata sul disco e sincronizzata in background. Le modifiche fatte offline arrivano al server quando ti riconnetti.
- **Lettura e scrittura:** conversazioni, HTML formattato, miniature delle immagini, risposte in formato RTF, firme, bozze, una Posta in uscita, **Stampa** e **Salva come PDF**.
- **Organizzazione:** archivia, contrassegna, fissa, posticipa, categorie, Evidenziata e Altra, regole e Annulla.
- **Ricerca:** funziona offline, con `from:`, `subject:`, `has:attachment`, `is:unread` e altro.
- **Calendario e persone:** viste per giorno, settimana e mese, inviti alle riunioni, attività, una barra To-Do accanto alla posta, una rubrica e CalDAV/CardDAV, insieme a un account di posta o da soli, da qualsiasi server di questo tipo (Nextcloud, Baïkal, SOGo, Radicale e altri).
- **Privato e sicuro:** MailCraft comunica solo con i tuoi server, sempre tramite TLS. Le password restano nel portachiavi di sistema. Le immagini remote si caricano solo quando lo chiedi. S/MIME e OpenPGP firmano e cifrano, e il messaggio che stai scrivendo indica se tutti i destinatari possono riceverlo cifrato.
- **Ovunque:** Windows, macOS, Linux e il browser (solo account JMAP), in 19 lingue dell'interfaccia.
- **Programmabile:** ogni azione è un comando con un id. La barra multifunzione, le scorciatoie, la CLI e `--cmd` eseguono tutti gli stessi comandi.

## Installazione

Scarica un programma di installazione da [mailcraft.dev](https://mailcraft.dev/#download), che propone il file per il tuo sistema, oppure dalla pagina [Releases](https://github.com/ZIDAN44/mailcraft/releases):

- **Windows:** `.msi`, oppure uno zip portabile.
- **macOS:** `.dmg`.
- **Linux:** AppImage, `.deb`, `.rpm`, Flatpak o `.tar.gz`.
- **FreeBSD:** un archivio tar.

Per usare MailCraft in versione portabile, metti un file `portable.txt` accanto all'app. In quel caso i dati vengono conservati in una cartella `MailCraftData` accanto all'app. Le password non sono mai in quella cartella: una copia portabile le chiede a ogni avvio, a meno che non sia stata spuntata l'opzione **Ricorda su questo computer** quando sono state chieste, il che conserva quella password nel portachiavi di sistema di questo computer (un altro computer la chiede di nuovo).

## Disinstallazione

1. In MailCraft, rimuovi ogni account (**File** › **Informazioni** › **Rimuovi account**). Questo elimina anche le password che MailCraft conservava nel portachiavi di sistema.
2. Rimuovi l'app:
   - **Windows:** in **Impostazioni** › **App**, scegli MailCraft, poi **Disinstalla**. Per lo zip portabile, elimina la sua cartella.
   - **macOS:** trascina MailCraft da **Applicazioni** al Cestino.
   - **Linux:** con il gestore di pacchetti da cui proviene (`sudo apt remove mailcraft`, `sudo dnf remove mailcraft`, `flatpak uninstall --delete-data io.github.zidan44.MailCraft`), oppure elimina l'AppImage.
3. Per rimuovere anche la posta e le impostazioni, elimina queste due cartelle:
   - i file di dati: `MailCraft Files` nella cartella Documenti, a meno che tu non li abbia spostati altrove;
   - le impostazioni: `%APPDATA%\MailCraft` su Windows, `~/Library/Application Support/MailCraft` su macOS, `~/.local/share/mailcraft` su Linux.

   Una copia portabile conserva entrambe nella cartella `MailCraftData` accanto a sé.

## Compilazione ed esecuzione

```bash
cargo run --release -p mailcraft -- --sample   # casella di esempio locale; togli --sample per aggiungere un account
cargo run -p mailcraft-cli -- commands         # CLI: add, sync, list, read, search, send, run
cd apps/mailcraft-web && trunk serve           # browser: http://127.0.0.1:8774/?sample
```

- Il controllo ortografico in inglese usa i dizionari SCOWL di [storytold/craft-i18n](https://github.com/storytold/craft-i18n),
  un input di compilazione facoltativo come nelle altre app Craft. Per compilare con essi, scaricalo al
  commit indicato in `craft-i18n.rev` e imposta `CRAFT_I18N_DIR` su di esso (un percorso assoluto):
  `git clone https://github.com/storytold/craft-i18n ../craft-i18n`,
  `git -C ../craft-i18n checkout "$(cat craft-i18n.rev)"`, poi
  `CRAFT_I18N_DIR="$PWD/../craft-i18n" cargo run -p mailcraft -- --sample`. Senza di esso MailCraft
  si compila comunque e l'inglese usa un elenco di parole integrato più piccolo.
- La CLI legge la password da `MAILCRAFT_PASSWORD`, oppure la chiede. Non la memorizza mai.
- MailCraft conserva i suoi dati in `%APPDATA%\MailCraft` (Windows), `~/Library/Application Support/MailCraft` (macOS) o `~/.local/share/mailcraft` (Linux). Per usare un'altra cartella, passa `--data DIR` o imposta `MAILCRAFT_DATA`.
- Per fare un backup di MailCraft, copia due cartelle: quella appena indicata (l'elenco degli account e le impostazioni) e **MailCraft Files** in Documenti, dove la posta, i contatti e il calendario di ogni account si trovano in un file `.mailcraft` a sé. **File › Opzioni › File di dati** le mostra entrambe, con **Apri cartella** per ciascuna; una copia portabile ha tutto in `MailCraftData`. Copiale con MailCraft chiuso (**File › Esci**: chiudere la finestra può lasciarlo in esecuzione), oppure con un programma di backup che copia da un'istantanea del disco, come fa Time Machine: una copia fatta mentre MailCraft scrive potrebbe non aprirsi. Per ripristinare un backup, rimetti entrambe le cartelle dov'erano, sullo stesso computer o su un altro, prima che MailCraft si avvii; le password non sono incluse, quindi le chiederà di nuovo una per una. **File › Apri ed esporta › Esporta in file di dati di Outlook** salva inoltre un account come `.pst` apribile da altri programmi di posta. MailCraft non esegue backup automatici programmati.
- Un allegato aperto in un'altra app, un messaggio stampato tramite un visualizzatore PDF e un allegato video salvato per ricavarne l'anteprima vengono passati come file in una cartella temporanea tua, e così anche un file che Word, Excel o un altro programma Windows invia con MailCraft (`mailcraft-open`, `mailcraft-print`, `mailcraft-thumbs`, `mailcraft-frames` e `mailcraft-send` nella cartella temporanea su Windows e macOS; `mailcraft` in `$XDG_RUNTIME_DIR` o `~/.cache` su Linux). MailCraft li elimina alla chiusura, tranne quelli passati negli ultimi due minuti, che la relativa app potrebbe non aver ancora aperto, e su Windows un file che un'app tiene ancora aperto; ciò che resta viene eliminato a una chiusura successiva, o a un avvio quando ha più di un giorno. Una copia portabile, o una che tiene un account solo online, non lascia nulla lì.
- Per pubblicare la build web sul tuo sito, vedi [ospitare la build web](packaging/web/README.md).

## Documentazione

- [Configurare il tuo account di posta](https://mailcraft.dev/setup)
- [Passare da Outlook](https://mailcraft.dev/switch-from-outlook)
- [Scorciatoie da tastiera personalizzate](docs/keyboard.md)
- [Aprire un file `.pst` senza Outlook](https://mailcraft.dev/open-pst-without-outlook)
- [Eseguire MailCraft da una chiavetta USB](https://mailcraft.dev/portable)
- [Cosa ha aggiunto ogni versione](CHANGELOG.md)
- [Cosa arriverà](ROADMAP.md)
- [Cosa manca ancora](docs/gaps.md)
- [Come è costruito MailCraft](docs/architecture.md)
- [Come appare l'interfaccia](docs/interface.md)
- [Come funziona la sincronizzazione](docs/sync.md)
- [Come si aggiornano le build di prova](docs/updates.md)
- [Accesso con Microsoft e Google](docs/oauth.md)
- [Assistenti IA: il server MCP di MailCraft](docs/mcp.md)
- [MailCraft in un'organizzazione: il suo profilo](docs/organisations.md)
- [Ospitare la build web](packaging/web/README.md)

## Contribuire

- Inizia da [come è costruito MailCraft](docs/architecture.md).
- Segui le regole del progetto in [AGENTS.md](AGENTS.md): niente crash, nessuna risorsa Microsoft, clean room.
- Esegui `cargo xtask ci` prima di ogni commit.
- Per eseguire il fuzzing dei parser, vedi [fuzzing](fuzz/README.md).
- Gli script di installazione si trovano in [`packaging/`](packaging). Il workflow `Release` (`release.yml`) li esegue e pubblica una release.

## Sponsor

Grazie a [**gipSoft d.o.o.**](https://iplus-framework.com/) per il sostegno allo sviluppo di MailCraft.

## Licenza e riconoscimenti

MailCraft è distribuito con doppia licenza MIT OR Apache-2.0.

È costruito su [`mail-parser`](https://github.com/stalwartlabs/mail-parser), [`mail-builder`](https://github.com/stalwartlabs/mail-builder), [`imap-proto`](https://github.com/djc/tokio-imap), [`rustls`](https://github.com/rustls/rustls), [`html2text`](https://github.com/jugglerchris/rust-html2text), [`hayro`](https://github.com/LaurenzV/hayro) ed [`egui`](https://github.com/emilk/egui). I file `.pst` passano attraverso un crate proprio di MailCraft, scritto a partire dalla specifica pubblicata da Microsoft; il formato dei file `.ost` offline di Outlook 2013, che la specifica non copre, è stato ricavato dai byte dei file stessi, verificandolo con le note di libyal sul formato e con java-libpst.

Microsoft Outlook è un marchio di Microsoft. MailCraft non è affiliato a Microsoft e non usa alcun suo codice, icona o risorsa.
