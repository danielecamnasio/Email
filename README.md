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

> **Stato:** in sviluppo. Questa è la prima versione dell'interfaccia WinUI: legge la posta, ma
> non permette ancora di aggiungere un account né di scrivere messaggi (vedi [Tappe](#tappe)).

## Cosa fa oggi

- Finestra a tre riquadri: **cartelle**, **elenco dei messaggi** e **riquadro di lettura**
- Messaggi non letti evidenziati, con contrassegno e indicatore degli allegati
- **Ricerca** dalla barra del titolo (`from:`, `subject:`, `has:attachment`, `is:unread` e altri)
- Comandi: **Elimina**, **Archivia**, **Letto / non letto**, **Contrassegna**, **Annulla**, **Invia/ricevi**
- Scorciatoie: `Canc` elimina, `Ctrl+Q` letto/non letto, `Ctrl+Z` annulla
- **Casella di esempio** per provare l'app senza un account vero

## Scaricare e avviare

1. Apri la scheda **[Actions](../../actions)** del repository e scegli l'ultima esecuzione
   riuscita di **WinUI app**.
2. In fondo alla pagina scarica **Email-win-x64** ed estrai lo zip in una cartella.
3. Avvia **`Email.exe`**.

Non serve installare niente: la cartella contiene tutto. Per partire direttamente con la casella
di esempio, avvia `Email.exe --sample`.

La posta e le impostazioni sono salvate in `%LOCALAPPDATA%\Email`.

**Requisiti:** Windows 10 versione 1809 o successiva, oppure Windows 11, a 64 bit (x64).

## Compilare da sorgente

Servono [Rust](https://rustup.rs) (stabile) e il [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0),
su Windows.

```powershell
# 1. Il motore
cargo build --release -p mailcraft-host

# 2. L'interfaccia (prende il motore da target\release e lo mette accanto a Email.exe)
dotnet publish winui\Email.WinUI.csproj -c Release -r win-x64 -p:Platform=x64 -o out\Email

# 3. Avvio
out\Email\Email.exe --sample
```

Lo stesso processo gira in automatico su GitHub Actions a ogni modifica
(`.github/workflows/winui.yml`).

## Come è fatto

| Parte | Cartella | Linguaggio | Compito |
|---|---|---|---|
| Interfaccia | `winui/` | C#, XAML (WinUI 3) | Finestra, riquadri, comandi |
| Ponte | `apps/mailcraft-host/` | Rust | Tiene aperto il motore e dialoga con l'interfaccia |
| Motore | `crates/` | Rust | Account, sincronizzazione IMAP/SMTP/JMAP/Exchange, cache, ricerca, sicurezza |

L'interfaccia avvia il ponte come processo separato e gli parla in JSON, un oggetto per riga,
sull'input e l'output standard. Ogni azione è un **comando** con un identificativo (`mail.delete`,
`folder.open`…). Dopo ogni modifica, l'interfaccia rilegge lo stato e aggiorna i riquadri.
Avere due processi separati evita codice `unsafe` tra Rust e C#, e un errore del motore non chiude
la finestra.

## Tappe

| | Tappa | Contenuto |
|---|---|---|
| ✅ | 1. Basi | Ponte verso il motore, progetto WinUI, eseguibile da GitHub Actions |
| 🔄 | 2. Lettura | Finestra Fluent a tre riquadri con la casella di esempio |
| ⬜ | 3. Posta reale | Aggiungere un account, password nel Gestore credenziali, scrivere, rispondere, inoltrare, spostare |
| ⬜ | 4. Uso quotidiano | Barra dei comandi completa, categorie, filtri, impostazioni |
| ⬜ | 5. Il resto | Calendario, attività, contatti, regole, firme, S/MIME e OpenPGP, stampa, file PST |

## Licenza

Distribuito sotto licenza **MIT** oppure **Apache 2.0**, a scelta: vedi [LICENSE-MIT](LICENSE-MIT)
e [LICENSE-APACHE](LICENSE-APACHE).
