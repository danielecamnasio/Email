// I contenuti della guida "Le tappe di Email". A ogni tappa si aggiornano qui (stati, cosa è
// stato fatto, registro), poi si rigenera il Word con `python3 docs/email/genera.py`.
//
// Blocchi: ["p", testo] paragrafo · ["h2", testo] sottotitolo · ["ul", [voci]] elenco puntato ·
// ["ol", [voci]] elenco numerato · ["table", [intestazioni], [[celle]...], [larghezze %]] ·
// ["box", "suggerimento"|"nota", etichetta, [paragrafi]] · ["code", linguaggio, [righe]] ·
// ["stato", "completata"|"in corso"|"da fare"]. Nel testo, **grassetto** e `codice`.

module.exports = {
  titolo: "Email con WinUI 3",
  sottotitolo: "Le tappe del progetto e cosa è stato fatto in ognuna",
  testata: "Tappe di Email",
  piede: "email · le tappe",
  aggiornato: "11 dicembre 2026",

  intro: [
    "Questa guida segue il passaggio di **Email**, il tuo fork di un client di posta open source scritto in Rust, a un'interfaccia nativa **WinUI 3** con il **Fluent Design** di Windows 11.",
    "Per ogni tappa trovi cosa contiene, cosa è stato fatto, i problemi incontrati e come provarla. La guida si aggiorna ogni volta che si aggiunge qualcosa: l'ultima modifica è del {aggiornato}.",
  ],

  sezioni: [
    {
      titolo: "Il progetto",
      blocchi: [
        ["p", "Email nasce da un client di posta completo: il **motore** (account, sincronizzazione, cache, ricerca, sicurezza) è in Rust e resta quello originale. Cambia l'**interfaccia**: al posto di quella disegnata in Rust con egui, una vera app WinUI 3 in C# e XAML, con l'aspetto di Windows 11."],
        ["p", "Il lavoro sta sul ramo `main` del tuo repository, quello che GitHub mostra nella pagina principale. Fino all'11 dicembre 2026 è stato fatto sul ramo `winui`, poi unito in `main` e cancellato. Gli aggiornamenti dell'autore originale si possono ancora prendere dal suo repository, unendoli a mano."],
        ["table", ["Cosa", "Dove"], [
          ["Repository", "`github.com/danielecamnasio/deskloft-win`"],
          ["Rami", "`main` (stabile) e `beta` (per le prove); tutti e due producono lo zip"],
          ["Build automatiche", "Scheda **Actions** del repository, flusso **WinUI app**"],
          ["Eseguibile", "Zip **Email-win-x64** in fondo a ogni build riuscita"],
          ["Posta e impostazioni", "`%LOCALAPPDATA%\\Email` sul tuo PC"],
        ], [30, 70]],
      ],
    },
    {
      titolo: "Come è fatta l'app",
      blocchi: [
        ["p", "L'app è divisa in tre parti, ognuna con un compito preciso."],
        ["table", ["Parte", "Cartella", "Linguaggio", "Compito"], [
          ["Interfaccia", "`winui/`", "C#, XAML", "La finestra: cartelle, elenco, lettura, comandi"],
          ["Ponte", "`apps/mailcraft-host/`", "Rust", "Tiene aperto il motore e parla con l'interfaccia"],
          ["Motore", "`crates/`", "Rust", "Account, IMAP, SMTP, Exchange, cache, ricerca"],
        ], [18, 26, 16, 40]],
        ["p", "L'interfaccia avvia il ponte come programma separato e gli scrive in **JSON**, un messaggio per riga. Ogni azione è un **comando** con un nome (`mail.delete`, `folder.open`…). Dopo ogni modifica l'interfaccia chiede lo stato aggiornato e ridisegna i riquadri."],
        ["code", "JSON", [
          '// l\'interfaccia chiede di eliminare i messaggi selezionati',
          '{"id": 4, "method": "run", "command": "mail.delete"}',
          '// il motore risponde e avvisa che lo stato è cambiato',
          '{"id": 4, "ok": {"moved": 1}}',
          '{"event": "changed", "revision": 3}',
        ]],
        ["box", "suggerimento", "Perché due programmi separati", [
          "Così non serve codice `unsafe` per far parlare Rust e C#, e se il motore va in errore la finestra resta aperta e può riavviarlo. Il costo, qualche millisecondo per messaggio, in un client di posta non si nota.",
        ]],
      ],
    },
    {
      titolo: "Le tappe in sintesi",
      blocchi: [
        ["p", "Le stime sono in **sessioni di lavoro** e sono indicative: ogni verifica passa da una build su Windows, che richiede 10-20 minuti."],
        ["table", ["Tappa", "Contenuto", "Stato", "Stima"], [
          ["1. Basi", "Ponte verso il motore, progetto WinUI, build automatica con l'eseguibile", "Completata", "1"],
          ["2. Lettura", "Finestra Fluent a tre riquadri con la casella di esempio", "Completata", "1-2"],
          ["3. Posta reale", "Account, password, scrivere, rispondere, inoltrare, allegati, spostare, notifiche", "In corso", "2-3"],
          ["4. Uso quotidiano", "Comandi completi, HTML formattato, categorie, filtri, conversazioni, impostazioni, firme, scorciatoie", "Completata", "3-5"],
          ["5. Il resto", "Calendario, attività, contatti, regole, sicurezza, stampa, PST", "Completata", "10+"],
        ], [18, 52, 15, 15]],
      ],
    },
    {
      titolo: "Tappa 1 · Basi",
      blocchi: [
        ["stato", "completata"],
        ["h2", "Cosa è stato fatto"],
        ["ul", [
          "Studiato il motore: come si apre una sessione, come girano i comandi e come arrivano gli eventi dalla rete.",
          "Scritto il **ponte** `mailcraft-host` in Rust: apre la posta, esegue i comandi, legge lo stato e avvisa l'interfaccia quando qualcosa cambia.",
          "Scritti due **test automatici** del ponte: uno manda richieste sbagliate e controlla che non vada mai in crash, l'altro apre la casella di esempio, legge un messaggio e lo apre.",
          "Creato il progetto **WinUI 3** in `winui/`: un'app che gira dalla sua cartella, senza installazione (Windows App SDK incluso).",
          "Creato il flusso **GitHub Actions** `winui.yml`: a ogni modifica compila motore e app su Windows e pubblica lo zip con `Email.exe`.",
          "Inserite le tue **icone**: la principale per l'eseguibile, la barra delle applicazioni e Start; la secondaria nella barra del titolo.",
          "Scritto il **README** in italiano.",
        ]],
        ["h2", "File principali"],
        ["table", ["File", "Cosa contiene"], [
          ["`apps/mailcraft-host/src/main.rs`", "Avvio del motore e ciclo che smista richieste ed eventi"],
          ["`apps/mailcraft-host/src/protocol.rs`", "Le richieste che il ponte capisce e i suoi test"],
          ["`apps/mailcraft-host/src/state.rs`", "Lo stato della finestra in JSON"],
          ["`winui/Engine/HostClient.cs`", "Il lato C# del ponte: avvio, richieste, eventi"],
          ["`winui/MainWindow.xaml`", "L'aspetto della finestra"],
          ["`winui/MainWindow.xaml.cs`", "Il comportamento della finestra"],
          ["`.github/workflows/winui.yml`", "La build automatica su Windows"],
        ], [45, 55]],
        ["h2", "Problemi incontrati e soluzioni"],
        ["table", ["Problema", "Causa", "Soluzione"], [
          ["Progetto non caricato", "Un commento nel file `.csproj` conteneva `--`, vietato in XML", "Riscritto il commento"],
          ["`DispatcherQueue` ambiguo", "Esiste sia in WinUI sia in Windows.System", "Indicato quello di WinUI con un alias"],
          ["Errori nel codice generato", "Il codice che WinUI genera per `x:Bind` non sa gestire le proprietà `init` e `required`", "Proprietà assegnate dal costruttore"],
          ["Risorse `.pri` non create", "Il comando `dotnet` non ha gli strumenti di Visual Studio che creano le risorse dell'app", "Compilazione con l'MSBuild di Visual Studio"],
          ["`Email.exe` si chiudeva subito", "Nello zip mancavano le risorse con la finestra compilata: per un'app senza installazione vanno attivate con `EnableMsixTooling`", "Impostazione attivata; la build ora si ferma se le risorse mancano"],
          ["Icona piccola in Start", "Il disegno è più largo che alto e lasciava margine trasparente intorno", "Variante compatta del disegno, ritagliata a filo (`winui/Assets/icone.py`)"],
          ["Icona piccola nel titolo", "Margine dell'SVG e misura di 16 px", "Ritagliata a filo e mostrata a 20 px"],
        ], [24, 40, 36]],
      ],
    },
    {
      titolo: "Tappa 2 · Lettura",
      blocchi: [
        ["stato", "completata"],
        ["h2", "Cosa è pronto"],
        ["ul", [
          "Finestra con sfondo **Mica**, barra del titolo integrata e casella di ricerca dentro; si apre **a schermo intero**.",
          "**Riquadro cartelle** con le icone per tipo (Posta in arrivo, Inviata, Bozze, Eliminata…) e il numero dei non letti.",
          "**Elenco dei messaggi**: mittente, oggetto, anteprima, data; i non letti in grassetto con la barra colorata, contrassegno e graffetta degli allegati.",
          "**Riquadro di lettura**: oggetto, foto con le iniziali del mittente, destinatari, data, allegati e testo.",
          "Comandi **Elimina**, **Archivia**, **Letto / non letto**, **Contrassegna**, **Annulla**, **Invia/ricevi**, con le scorciatoie Canc, Ctrl+Q e Ctrl+Z.",
          "**Ricerca** con la stessa sintassi del motore (`from:`, `subject:`, `is:unread`…).",
          "**Casella di esempio** per provare tutto senza un account vero.",
        ]],
        ["box", "suggerimento", "Build pronta", [
          "Dall'11 dicembre 2026 lo zip **Email-win-x64** contiene `Email.exe`, il motore `mailcraft-host.exe` e le risorse dell'app (`resources.pri`). Se l'avvio non riesce, l'app mostra l'errore e lo salva in `%LOCALAPPDATA%\\Email\\errori.log`.",
        ]],
        ["h2", "Come si è chiusa"],
        ["ul", [
          "Provata sul tuo PC: l'app parte, il tema scuro va bene, i riquadri restano a posto ridimensionando la finestra.",
          "Unica richiesta: aprirsi a schermo intero, fatto.",
        ]],
        ["h2", "Come provarla"],
        ["ol", [
          "Apri il repository su GitHub, scheda **Actions**, flusso **WinUI app**.",
          "Apri l'ultima esecuzione con la spunta verde e scarica **Email-win-x64** dalla sezione **Artifacts**.",
          "Estrai lo zip in una cartella e avvia `Email.exe`.",
          "Nella finestra vuota premi **Apri la casella di esempio**, oppure avvia `Email.exe --sample`.",
        ]],
        ["box", "nota", "Avviso di Windows", [
          "L'eseguibile non è firmato, quindi Windows SmartScreen lo blocca al primo avvio: scegli **Ulteriori informazioni**, poi **Esegui comunque**. Per toglierlo serve un certificato di firma del codice, a pagamento.",
        ]],
        ["box", "nota", "Nota", [
          "In questa tappa non si può ancora aggiungere un tuo account né scrivere messaggi. I nomi delle cartelle della casella di esempio arrivano dal motore e per ora sono in inglese.",
        ]],
      ],
    },
    {
      titolo: "Tappa 3 · Posta reale",
      blocchi: [
        ["stato", "in corso"],
        ["p", "La tappa che rende l'app usabile ogni giorno con la tua posta. È fatta in tre parti, caricate una dopo l'altra."],
        ["h2", "Account e password"],
        ["ul", [
          "Finestra **Aggiungi account**: nome, indirizzo e password. I server vengono **cercati da soli** dall'indirizzo; se non si trovano, si scrivono nella sezione **Impostazioni server**.",
          "**Gmail**, **Libero Mail**, **Yahoo Mail** e **iCloud Mail** sono riconosciuti subito, senza ricerca in rete: IMAP `imap.gmail.com`, `imapmail.libero.it`, `imap.mail.yahoo.com` e `imap.mail.me.com` (993, SSL/TLS), SMTP `smtp.gmail.com`, `smtp.libero.it` e `smtp.mail.yahoo.com` (465, SSL/TLS) e `smtp.mail.me.com` (587, STARTTLS).",
          "Prima di salvare, l'app **prova ad accedere** a ogni server: se qualcosa non va, l'errore compare sotto il campo da correggere.",
          "La password va nel **Gestore credenziali** di Windows, sotto il nome `Email`, mai nei file dell'app.",
          "Se il server rifiuta la password salvata, compare un avviso con **Accedi di nuovo**.",
          "Sotto il nome di ogni account c'è lo **stato del collegamento** (Collegato, Offline, Errore…); se il collegamento fallisce, un avviso dice **il motivo** e offre **Riprova**. Finché l'account non è collegato, i messaggi inviati restano in Posta in uscita.",
          "Se aggiungi un account mentre sei nella casella di esempio, l'app passa prima alla tua posta.",
        ]],
        ["h2", "Scrivere"],
        ["ul", [
          "**Nuovo messaggio**, **Rispondi**, **Rispondi a tutti** e **Inoltra** (Ctrl+N, Ctrl+R, Ctrl+F) aprono il riquadro di scrittura al posto di quello di lettura.",
          "Campi A, Cc, Ccn e Oggetto, testo con il controllo ortografico; quello che scrivi arriva al motore mentre scrivi.",
          "**Invia** (anche Ctrl+Invio), **Allega**, **Salva bozza** e **Scarta**.",
          "Prima di inviare l'app chiede conferma se manca l'oggetto, se un indirizzo **somiglia** a uno che conosci senza esserlo, se il testo cita un allegato che non c'è o se molti destinatari vedono gli indirizzi degli altri.",
          "Gli allegati dei messaggi ricevuti si **aprono** con un clic e si **salvano** con il tasto destro.",
        ]],
        ["h2", "Spostare, notifiche, link"],
        ["ul", [
          "**Sposta in** nella barra multifunzione (scheda Home), oppure trascina i messaggi su una cartella.",
          "**Notifiche** di Windows per la posta nuova: cliccandone una si apre il messaggio.",
          "Indirizzi web e email nel testo diventano **link**, aperti solo se li clicchi.",
        ]],
        ["p", "I messaggi del motore (avvisi, errori, stato degli account, nomi delle cartelle speciali) arrivano all'interfaccia **in italiano**: il ponte li traduce con il catalogo italiano del progetto originale (`crates/ui-egui/src/i18n/it.tsv`), circa 2.500 frasi, riconoscendo anche quelle con parti variabili. Restano in originale solo le parole dei server."],
        ["box", "nota", "Accesso con Microsoft e Google", [
          "L'accesso con il browser (OAuth) richiede un'app registrata presso Microsoft e Google, con un suo codice. Il progetto originale ha i suoi codici, che non sono nel repository. Finché non registri i tuoi, si entra con la password: per Gmail serve una **password per le app**, mentre Outlook.com e Microsoft 365 accettano solo l'accesso con Microsoft.",
        ]],
        ["h2", "Cosa manca per chiuderla"],
        ["ul", [
          "Prima prova con un account vero: **Gmail si collega** (con la password per le app) e scarica cartelle e messaggi. Libero invece non si collega: il server chiude la connessione (\"interrotta dall'host remoto\"); se ne sta cercando il motivo (i server di Libero rispondono normalmente: la causa è sul PC o sulla rete). Per rimuovere un account: clic destro sul suo nome, \"Rimuovi account\".",
          "I messaggi in HTML si vedono come testo, con i link cliccabili. La vista formattata (con le immagini esterne caricate solo se lo chiedi) passa alla Tappa 4.",
        ]],
      ],
    },
    {
      titolo: "Tappa 4 · Uso quotidiano",
      blocchi: [
        ["stato", "completata"],
        ["p", "**Parte 1 (fatta):** schede **Cartella** (nuova cartella, rinomina, elimina, segna tutti come letti, pulisci) e **Visualizza** (ordina per, filtro, Posta evidenziata con le linguette Evidenziata e Altra); in Home **Categorizza**, **Fissa in alto**, **Posticipa** e **Ignora**; il **menu del tasto destro** su messaggi, cartelle e nome dell'account. Nell'elenco si vedono la puntina dei messaggi fissati e le categorie con il loro colore. La barra multifunzione può essere **estesa** (pulsanti grandi con il nome del gruppo) o **compatta** (una riga sola): si sceglie con il pulsante in alto a destra e l'app ricorda la scelta."],
        ["p", "**Parte 2 (fatta):** i messaggi scritti in **HTML** si vedono formattati, con colori, tabelle, titoli e immagini. La pagina non è quella del mittente: l'app la ricostruisce dal testo già letto dal motore, con solo i tag che sceglie lei, senza script e senza nessun collegamento alla rete. Le immagini da Internet non vengono scaricate finché non premi **Mostra immagini** (o scegli di mostrarle sempre per quel mittente); i link si aprono nel browser."],
        ["p", "**Parte 3 (fatta):** nell'elenco i **titoli** (Oggi, Ieri, La settimana scorsa…) e, se scegli **Conversazioni**, un messaggio per ogni scambio con il numero dei messaggi; sopra quello aperto si vedono gli altri della conversazione. Le **Impostazioni** (in alto a destra) hanno quattro pagine: **Aspetto** (tema chiaro, scuro o come Windows, colore di accento, barra estesa o compatta), **Elenco** (compatto, anteprima, gruppi, conversazioni, Posta evidenziata), **Account** (aggiungi e rimuovi) e **Firme** (scritte per ogni account, con quella per i messaggi nuovi e quella per le risposte). Le **scorciatoie da tastiera** funzionano in tutta la finestra; **F1** le elenca."],
        ["ul", [
          "Ctrl+N nuovo messaggio · Ctrl+R rispondi · Ctrl+Maiusc+R rispondi a tutti · Ctrl+F inoltra",
          "Canc elimina · Backspace archivia · Ctrl+Maiusc+V sposta · Ins contrassegna",
          "Ctrl+Q letto · Ctrl+U da leggere · Ctrl+Z annulla · Ctrl+. e Ctrl+, messaggio successivo e precedente",
          "Ctrl+E cerca · Ctrl+Maiusc+I Posta in arrivo · Ctrl+Maiusc+E nuova cartella · F9 invia/ricevi",
        ]],

      ],
    },
    {
      titolo: "Tappa 5 · Il resto",
      blocchi: [
        ["stato", "completata"],
        ["p", "Tutto quello che il motore sapeva già fare oltre alla posta è ora nell'interfaccia. Una **barra a sinistra** passa tra Posta, Calendario, Persone e Attività."],
        ["h2", "Cosa è stato fatto"],
        ["ul", [
          "**Calendario**: vista giorno, settimana lavorativa, settimana e mese; gli eventi che si sovrappongono stanno affiancati. Doppio clic su un giorno o su un'ora per un **nuovo evento** (titolo, inizio e fine, tutto il giorno, luogo, ripetizione, invitati, note). Clic su un evento per modificarlo, eliminarlo (solo quello o tutta la serie) o **rispondere a un invito** (Accetta, Forse, Rifiuta). Stampa in PDF.",
          "**Persone**: elenco con ricerca, scheda con indirizzi e telefoni, **Scrivi un messaggio**, nuovo contatto, modifica, elimina, stampa. Dal menu del tasto destro di un messaggio: **Aggiungi il mittente alle persone**.",
          "**Attività**: viste Da fare, Prossimi 7 giorni, Scadute, Completate e Tutte, sotto i titoli per scadenza; spunta per completarle; nuova attività con inizio, scadenza, priorità, stato, percentuale e note; stampa.",
          "**Regole** (Home › Strumenti, o Impostazioni › Regole): «se il mittente, il destinatario, l'oggetto o il testo contengono…, se ha allegati o è una newsletter» allora sposta in una cartella, segna come letto, contrassegna, fissa, assegna una categoria o elimina; **Applica ora** sulla posta già arrivata.",
          "**Stampa**: messaggio, calendario, persone e attività diventano un **PDF** che si apre da solo, pronto da stampare.",
          "**File PST e OST** (Impostazioni › File PST): importa un file di Outlook come account su questo computer, senza mai scrivere nell'originale; esporta un account in un file .pst.",
          "**Note** (quinto modulo della barra a sinistra): foglietti colorati, cerca, nuova nota, modifica, elimina.",
          "**Passaggi rapidi** (Home › Strumenti): più azioni insieme sui messaggi selezionati, per esempio segna come letto e archivia; si creano in Impostazioni › Passaggi rapidi.",
          "**Risposte automatiche** (Impostazioni): il server risponde da solo quando sei via, con oggetto, testo e date; funzionano con i server che lo permettono.",
          "**Altri calendari** (Calendario): il calendario di un'altra persona (libero/occupato) e i calendari Internet (iCal, webcal://).",
          "**Sicurezza** (Impostazioni › Sicurezza): importa il certificato **S/MIME** (.p12, .pfx), firma tutti i messaggi, cifra quando i destinatari possono; importa la tua chiave **OpenPGP** e le chiavi pubbliche degli altri.",
        ]],
        ["p", "**Avvio diretto**: `Email.exe --calendario`, `--persone`, `--attivita` o `--nuovo` aprono Email sul modulo giusto. Se Email è già aperta, la richiesta passa alla finestra aperta invece di aprirne un'altra. Con il clic destro sull'icona di Email nella barra delle applicazioni (la **jump list**) ci sono Nuovo messaggio, Calendario e Persone, ognuno con la sua icona. Le icone di Calendario e Persone sono anche nella barra dei moduli."],
        ["h2", "Cosa resta per dopo"],
        ["ul", [
          "Programma di **installazione** per Windows (oggi l'app si scompatta da uno zip), con tre collegamenti nel menu Start: Email, Calendario e Persone.",
          "Accesso con Google e Microsoft (OAuth), dopo la registrazione dell'app presso di loro.",
        ]],
      ],
    },
    {
      titolo: "Registro delle modifiche",
      blocchi: [
        ["p", "Ogni modifica caricata sul repository, dalla più recente."],
        ["table", ["Data", "Tappa", "Cosa è cambiato"], [
          ["11/12/2026", "5", "Note, passaggi rapidi, risposte automatiche, calendari condivisi e calendari Internet"],
          ["11/12/2026", "5", "Infomaniak riconosciuto subito; Impostazioni › Account › Calendario e contatti per server e accesso propri"],
          ["11/12/2026", "5", "Gmail, iCloud e Yahoo portano anche calendario e contatti; barra dei moduli: Posta, Persone, Calendario, Attività"],
          ["11/12/2026", "5", "Barra dei moduli a sinistra con le icone colorate; messaggi \"non disponibile\" in italiano"],
          ["11/12/2026", "5", "Icone di Calendario e Persone; avvio con --calendario, --persone, --nuovo; una sola finestra; jump list"],
          ["11/12/2026", "5", "Regole, stampa in PDF, file PST e OST, S/MIME e OpenPGP"],
          ["11/12/2026", "5", "Barra dei moduli: Calendario, Persone e Attività"],
          ["11/12/2026", "4", "Conversazioni e titoli nell'elenco; Impostazioni (aspetto, elenco, account, firme); scorciatoie da tastiera (F1)"],
          ["11/12/2026", "4", "Messaggi HTML formattati; immagini da Internet solo se lo chiedi"],
          ["11/12/2026", "4", "iCloud Mail riconosciuto subito (icloud.com, me.com, mac.com)"],
          ["11/12/2026", "4", "Barra multifunzione estesa o compatta, a scelta (pulsante in alto a destra)"],
          ["11/12/2026", "4", "Schede Cartella e Visualizza; categorie, fissa in alto, posticipa, ignora; menu del tasto destro su messaggi, cartelle e account"],
          ["11/12/2026", "3", "Barra multifunzione con schede (Home, Invia/ricevi, Account) e gruppi di comandi"],
          ["11/12/2026", "3", "Clic destro sul nome di un account: Invia/ricevi e Rimuovi account"],
          ["11/12/2026", "3", "Il riquadro di scrittura non si sovrappone più al messaggio aperto; date in italiano"],
          ["11/12/2026", "3", "Prima prova con un account vero: Gmail si collega"],
          ["11/12/2026", "3", "Gmail riconosciuto subito, come Libero e Yahoo"],
          ["11/12/2026", "3", "Messaggi, errori, stati e nomi delle cartelle speciali in italiano (catalogo italiano del progetto)"],
          ["11/12/2026", "3", "Stato del collegamento di ogni account e motivo dell'errore, con Riprova"],
          ["11/12/2026", "3", "Libero Mail e Yahoo Mail riconosciuti subito, senza ricerca in rete"],
          ["11/12/2026", "—", "Icone di Email con le stesse proporzioni di Calendario e Persone (disegno al 94% del riquadro)"],
          ["11/12/2026", "3", "Icona dell'app: il quadrato con la E più piccolo, tra il centro e il bordo basso"],
          ["11/12/2026", "—", "Guida in stile Word semplice, anche in PDF"],
          ["11/12/2026", "—", "Superati i controlli del progetto originale: clippy, attribuzione delle icone, strati del codice"],
          ["11/12/2026", "—", "Nuovo ramo `beta`, con la sua build dello zip"],
          ["11/12/2026", "—", "Ramo `winui` unito in `main` e cancellato: si lavora su `main`"],
          ["11/12/2026", "3", "README aggiornato: funzioni, account supportati, scorciatoie, compilazione con MSBuild"],
          ["11/12/2026", "3", "Icona della barra del titolo: i due francobolli, senza il quadrato e la E"],
          ["11/12/2026", "3", "Notifiche della posta nuova, Sposta in, trascinamento sulle cartelle, link nel testo"],
          ["11/12/2026", "3", "Scrivere, rispondere, inoltrare, allegati, bozze; conferme prima di inviare"],
          ["11/12/2026", "3", "Aggiungi account con verifica dei server; password nel Gestore credenziali; Accedi di nuovo"],
          ["11/12/2026", "2", "Finestra aperta a schermo intero; Tappa 2 completata"],
          ["11/12/2026", "2", "Icona compatta, che riempie il quadrato in Start; icona della barra del titolo a 20 px"],
          ["11/12/2026", "2", "Prima prova sul PC: l'app parte"],
          ["11/12/2026", "2", "Icona dell'app ritagliata sul disegno, più grande in Start"],
          ["11/12/2026", "2", "Risorse dell'app incluse nello zip; errori di avvio mostrati e salvati in un file"],
          ["11/12/2026", "—", "La guida delle tappe e lo script che la rigenera"],
          ["11/12/2026", "1", "Prima build completa riuscita: zip con `Email.exe` pronto"],
          ["11/12/2026", "1", "Build con l'MSBuild di Visual Studio, che crea le risorse dell'app"],
          ["11/12/2026", "1", "Proprietà degli elementi degli elenchi assegnate dal costruttore"],
          ["10/12/2026", "1", "Corretto il riferimento ambiguo a `DispatcherQueue`"],
          ["10/12/2026", "1", "README in italiano"],
          ["10/12/2026", "1", "Icona della barra del titolo"],
          ["10/12/2026", "1", "Icona dell'app (eseguibile, barra delle applicazioni, Start)"],
          ["10/12/2026", "1", "Corretto un commento nel file di progetto"],
          ["10/12/2026", "1", "Ponte verso il motore, finestra WinUI e build su Windows"],
        ], [17, 11, 72]],
      ],
    },
  ],
};
