# PiattaformaP — Le bollette di papà

App per tenere traccia di bollette e bollettini: cosa c'è da pagare, cosa è scaduto, quanto si è speso.
Gira su un solo PC Windows, senza login e senza installare niente: è un solo `Bollette.exe`.

Ispirata a Fatture, Movimenti e Ricorrenze di LifeCore, ma ridotta all'essenziale e pensata
per chi non è pratico di computer: caratteri grandi, pochi pulsanti, colori che dicono lo stato.

- **Guida per installarla sul PC di papà:** [docs/Installazione.md](docs/Installazione.md) (anche in [PDF](docs/Installazione.pdf))

## Cosa fa

| Pagina | Contenuto |
|--------|-----------|
| **Home** | Scadute (rosso), da pagare (giallo), pagate di recente (verde); pulsante "Ho pagato" |
| **Tutte le bollette** | Archivio con filtri per anno, tipo, stato e ricerca; esportazione CSV per Excel |
| **Bollette fisse** | Bollette che si ripetono (ogni 1, 2, 3, 4, 6 o 12 mesi, rate); creano la bolletta 30 giorni prima della scadenza |
| **Quanto ho speso** | Totale dell'anno, confronto con l'anno prima, mese per mese, per tipo di bolletta |
| **Impostazioni** | Stato delle copie, copia su chiavetta, copia automatica nel cloud (Google Drive / OneDrive), backup e ripristino, recupero da copia completa, tipi di bolletta |

Altre cose: promemoria con notifica di Windows per le bollette che scadono domani o oggi
(attività pianificata ogni mattina e all'accensione, che lancia `Bollette.exe --promemoria` per un secondo),
protezioni automatiche dei dati (controllo di integrità all'avvio e prima di ogni copia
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
mkdir -p /tmp/prova-bollette && cp ~/RiderProjects/PiattaformaP/publish/Bollette-linux-x64/Bollette /tmp/prova-bollette/ && cd /tmp/prova-bollette && ASPNETCORE_ENVIRONMENT=Production ./Bollette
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
