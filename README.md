# PiattaformaP — Le bollette di papà

[![CI](https://github.com/kiwiat/PiattaformaP/actions/workflows/ci.yml/badge.svg)](https://github.com/kiwiat/PiattaformaP/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/kiwiat/PiattaformaP)](https://github.com/kiwiat/PiattaformaP/releases/latest)

**🇬🇧 [English summary below](#english)**

App per tenere traccia di bollette e bollettini: cosa c'è da pagare, cosa è scaduto, quanto si è speso.
Gira su un solo PC Windows, senza login e senza installare niente: è un solo `Bollette.exe`.

L'ho fatta per mio padre, che la usa davvero. È ispirata a Fatture, Movimenti e Ricorrenze di
[LifeCore](https://github.com/kiwiat/LifeCore-showcase), ma ridotta all'essenziale e pensata
per chi non è pratico di computer: caratteri grandi, pochi pulsanti, colori che dicono lo stato.
La parte difficile non è l'interfaccia: è fare in modo che i dati non si perdano mai, su un PC che
nessuno manutiene.

- **Guida per installarla sul PC di papà:** [docs/Installazione.md](docs/Installazione.md) (anche in [PDF](docs/Installazione.pdf))
- **Scaricare l'ultima versione:** [Releases](https://github.com/kiwiat/PiattaformaP/releases/latest)

## Cosa fa

| Pagina | Contenuto |
|--------|-----------|
| **Home** | Scadute (rosso), da pagare (giallo), pagate di recente (verde); pulsante "Ho pagato" |
| **Tutte le bollette** | Archivio con filtri per anno, tipo, stato e ricerca; esportazione CSV per Excel |
| **Bollette fisse** | Bollette che si ripetono (ogni 1, 2, 3, 4, 6 o 12 mesi, rate); creano la bolletta 30 giorni prima della scadenza |
| **Quanto ho speso** | Totale dell'anno, confronto con l'anno prima, mese per mese, per tipo di bolletta |
| **Impostazioni** | Stato delle copie, copia su chiavetta, copia automatica nel cloud (Google Drive / OneDrive), backup e ripristino, recupero da copia completa, tipi di bolletta |

Altre cose: protezioni automatiche dei dati (controllo di integrità all'avvio e prima di ogni copia
con ripristino automatico, backup prima degli aggiornamenti, avviso se il cloud non funziona o la data del PC è sbagliata),
cestino delle bollette per 30 giorni, tema chiaro/scuro (sole e luna accanto all'ingranaggio) e, su un PC nuovo con il database vuoto,
la Home propone di recuperare le bollette dall'ultima copia trovata su Google Drive, OneDrive o chiavetta.

## Tecnologia

- .NET 10, Blazor Server (interactive server), Bootstrap senza JavaScript
- EF Core + SQLite: il database è il file `dati/bollette.db`; gli importi sono salvati in centesimi
- Pubblicato come **singolo exe self-contained** (`PublishSingleFile` + `IncludeAllContentForSelfExtract`):
  al primo avvio i file vengono estratti in `%USERPROFILE%\.net\Bollette\…`
- All'avvio: backup giornaliero → migration → apertura di Edge in modalità `--app`
- Una sola istanza (mutex): un secondo doppio clic riapre solo la finestra
- Si spegne da sola circa 10 secondi dopo la chiusura dell'ultima finestra (conta le connessioni, non i circuiti di Blazor)

```
src/PiattaformaP/
├── Dominio/        Bolletta, BollettaFissa, Categoria, Allegato, MetodoPagamento
├── Dati/           AppDbContext, migration, categorie iniziali, dati di prova (solo sviluppo)
├── Servizi/        logica: bollette, fisse, generatore, allegati, riepilogo, backup, impostazioni
├── Desktop/        avvio come app: finestra Edge, chiusura automatica, log su file
└── Components/     pagine e componenti Blazor
tests/PiattaformaP.Tests/   test xUnit su SQLite vero
```

## Provarla su Linux

### In sviluppo (con i dati di prova)

```bash
dotnet run --project src/PiattaformaP --launch-profile http
```

Apri <http://localhost:5017>. Al primo avvio il database `src/PiattaformaP/dati-sviluppo/` viene riempito
con due anni di bollette finte (`Dati:Prova` in `appsettings.Development.json`).
Per ripartire da zero cancella la cartella `dati-sviluppo`. Da Rider basta il profilo **http**.

### Come la vedrà papà (exe finale)

Prima si crea l'exe per Linux (dalla cartella del progetto):

```bash
scripts/pubblica.sh linux-x64
```

Poi lo si avvia da una cartella vuota, come sarà sul PC di papà (funziona da qualsiasi cartella):

```bash
mkdir -p /tmp/prova-bollette && cp publish/Bollette-linux-x64/Bollette /tmp/prova-bollette/ && cd /tmp/prova-bollette && ASPNETCORE_ENVIRONMENT=Production ./Bollette
```

Per chiuderla: Ctrl+C nel terminale, oppure si chiude la scheda e l'app si spegne da sola dopo circa 10 secondi.

Si apre il browser predefinito su <http://127.0.0.1:5180> e i dati finiscono in `/tmp/prova-bollette/dati`.
`ASPNETCORE_ENVIRONMENT=Production` serve se nel tuo profilo shell è impostato `Development`.

### Test

```bash
dotnet test
```

## Pubblicare per Windows

```bash
scripts/pubblica.sh            # Windows 64 bit -> publish/Bollette-win-x64/
scripts/pubblica.sh win-x86    # Windows 32 bit
```

### Release automatica su GitHub

Ogni push su `main` esegue i test (`.github/workflows/ci.yml`). Per pubblicare una versione:

```bash
git tag v1.0.0
git push origin v1.0.0
```

La Action esegue i test, compila `Bollette.exe` con la versione del tag e crea una release su GitHub con allegati
`Bollette.exe`, lo zip della cartella da mettere sulla chiavetta e la guida PDF.

Note sul csproj, perché il file unico funzioni davvero:

- `OutputType` resta `Exe`: con `WinExe` l'SDK non pubblica `blazor.web.js`.
  La console su Windows viene nascosta dal target `NascondiConsoleSuWindows`.
- Il target `IncludiTuttoNellExe` mette dentro l'exe anche `wwwroot`, `appsettings.json`
  e il manifest degli asset statici, che il Web SDK lascerebbe fuori.
- `CompressionEnabled=false`: le varianti `.br` non finivano nel bundle e il browser riceveva file vuoti.

## Aggiungere una migration

```bash
dotnet tool restore
dotnet ef migrations add NomeMigration -p src/PiattaformaP -o Dati/Migrations
```

Le migration si applicano da sole all'avvio, dopo il backup giornaliero.

## Come è stata sviluppata

Il progetto è sviluppato con l'aiuto di **Claude Code**, l'assistente di programmazione di Anthropic.
Requisiti, architettura, scelte tecniche e revisione sono miei; l'assistente scrive e modifica il codice
sotto la mia guida. La rete di sicurezza sono i test su un database SQLite vero, compresi gli scenari
di emergenza (blackout durante una scrittura, database danneggiato, cloud scollegato), e la CI che
li esegue a ogni push prima di pubblicare una release.

---

<a id="english"></a>

## English

**PiattaformaP** ("Dad's bills") is a bill tracker I built for my father, who uses it every day.
It runs on a single Windows PC as **one self-contained `Bollette.exe`**: no installer, no login,
no admin rights. The UI and docs are in Italian.

**Stack:** .NET 10 · Blazor Server · EF Core + SQLite · xUnit · GitHub Actions.

**Highlights**

- **Designed for a non-technical user:** large text, few buttons, colour-coded status (overdue, due, paid).
- **Desktop app out of a web stack:** opens Edge in `--app` mode, single instance via mutex,
  shuts itself down ~10 s after the last window closes (counting connections, not Blazor circuits).
- **Single-file publishing that actually works:** custom MSBuild targets bundle `wwwroot`, `appsettings.json`
  and the static-asset manifest into the exe; compression disabled because `.br` variants were bundled empty.
- **Data that survives an unattended PC:** daily backup before migrations, integrity check at startup and
  before every copy with automatic restore, cloud backup to Google Drive / OneDrive or a USB stick,
  warnings when the cloud copy stalls or the system clock is wrong, 30-day trash, one-click recovery on a new PC.
- **Money stored in cents**, recurring bills generated 30 days before they are due.
- **100 tests** on a real SQLite database, including emergency scenarios such as a power cut mid-write.
- **Releases from tags:** pushing `v*` runs the tests, builds the Windows exe and publishes a GitHub release
  with the exe, the USB-stick zip and the PDF install guide.

**How it is built:** developed with **Claude Code** (Anthropic's AI coding assistant). I own the requirements,
architecture, technical decisions and review; the assistant writes code under my direction, kept honest by
tests and CI.

**Run it:** `dotnet run --project src/PiattaformaP --launch-profile http`, then open <http://localhost:5017>
(development mode seeds two years of fake bills).

## License

[MIT](LICENSE)
