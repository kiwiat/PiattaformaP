# Installare "Le bollette" sul PC di papà

Guida passo passo per installare l'app, metterla al sicuro e recuperarla se il PC si rompe.
Serve circa mezz'ora, la prima volta.

---

## Cosa ti serve

- una **chiavetta USB** (ne bastano 100 MB)
- il PC di papà con **Windows 10 o 11 a 64 bit**
- l'**account Google di papà** (va bene quello del telefono Android): serve per la copia automatica su Google Drive

> **Controlla che Windows sia a 64 bit:** *Start → Impostazioni → Sistema → Informazioni su →
> Tipo sistema* deve dire "Sistema operativo a 64 bit". Se dice 32 bit, al passo 1 usa
> `scripts/pubblica.sh win-x86`.

---

## 1. Prepara la chiavetta (sul tuo PC)

Dalla cartella del progetto:

```bash
scripts/pubblica.sh
```

Crea la cartella `publish/Bollette-win-x64/` con dentro:

| File | Cos'è |
|------|-------|
| `Bollette.exe` | l'app completa (circa 50 MB, contiene già .NET: non va installato niente) |
| `LEGGIMI.txt` | istruzioni brevi per papà |

Copia **l'intera cartella** `Bollette-win-x64` sulla chiavetta.

---

## 2. Installa sul PC di papà

1. Copia la cartella dalla chiavetta in **`C:\Bollette`**.
   Non metterla in `C:\Programmi`: lì Windows non lascia scrivere i dati.
2. Fai doppio clic su `Bollette.exe`.
3. La prima volta Windows mostra **"Windows ha protetto il PC"**, perché l'exe non è firmato:
   clicca **Ulteriori informazioni → Esegui comunque**. Succede solo la prima volta.
   Se l'antivirus lo blocca, aggiungi `C:\Bollette` alle esclusioni.
4. Si apre una finestra di Edge senza barra degli indirizzi: è l'app.
   Al primo avvio viene creata la cartella `C:\Bollette\dati`.
5. Crea il collegamento sul desktop: clic destro su `Bollette.exe` →
   *Mostra altre opzioni → Invia a → Desktop (crea collegamento)*.
   Rinominalo in **Bollette**. L'icona è un foglio con la spunta verde.

### Il promemoria delle scadenze

Al primo avvio l'app registra da sola un'**attività pianificata di Windows** chiamata
"Le bollette - promemoria", senza permessi da amministratore. Ogni mattina alle **7:30**,
e un paio di minuti dopo l'accensione del PC, controlla le scadenze in un secondo e,
se una bolletta scade **domani** o **oggi** (o è già scaduta), mostra una **notifica di Windows**:

> **Una bolletta da pagare**
> 💡 Enel Energia scade domani: 92,37 €
> [ Apri le bollette ] [ Più tardi ]

- arriva **al massimo una volta al giorno**, anche se il PC viene acceso più volte;
- le bollette **pagate dalla banca** (domiciliate) non vengono ricordate;
- l'ora si cambia, e il promemoria si spegne, da **Impostazioni → Promemoria delle scadenze**.

Per far funzionare le notifiche l'app crea anche il collegamento **"Le bollette" nel menu Start**:
su Windows 10, senza quel collegamento, le notifiche dei programmi non installati dallo Store
vengono scartate in silenzio. In più, così tuo padre trova l'app cercando "bollette".

**Da fare all'installazione:** apri l'app una volta, chiudila, riaprila, poi in Impostazioni premi
**🔔 Prova la notifica** e controlla che compaia in basso a destra. Il collegamento nel menu Start
deve già esistere da qualche secondo, altrimenti Windows non lo riconosce ancora. Se non compare,
vedi la tabella "Se qualcosa non va".

### Come funziona dietro le quinte

- `Bollette.exe` avvia un piccolo server, raggiungibile **solo da quel PC** (`127.0.0.1:5180`),
  e apre Edge in modalità app.
- Se papà fa doppio clic mentre è già aperta, si riapre la stessa finestra e non parte una seconda copia.
- Quando papà chiude la finestra, l'app si spegne da sola dopo circa 10 secondi.
  Non resta niente acceso in background.

---

## 3. Metti al sicuro i dati (importante!)

Tutto sta in **`C:\Bollette\dati`**:

```
C:\Bollette\
├── Bollette.exe
└── dati\
    ├── bollette.db        ← tutte le bollette (database SQLite)
    ├── allegati\          ← PDF e foto delle bollette
    ├── backup\            ← copie automatiche giornaliere (ultime 30)
    ├── impostazioni.json
    └── log.txt            ← da guardare se qualcosa non va
```

Le protezioni sono tre, dalla più automatica alla più manuale.

### a) Backup giornaliero sul PC (automatico, già attivo)

Ogni giorno, alla prima apertura, l'app salva una copia del database in `dati\backup`
e tiene le ultime 30. Protegge dagli errori, per esempio una bolletta cancellata per sbaglio:
da *Impostazioni → Backup sul computer → Ripristina* si torna a un giorno precedente.

⚠️ **Non protegge dalla rottura del PC**, perché è sullo stesso disco.

### b) Copia automatica nel cloud con Google Drive (da attivare: fallo subito)

1. Sul PC di papà installa **Google Drive per desktop**
   (da google.com/drive/download) ed entra con il suo account Google.
   Compare una nuova unità in *Questo PC*, di solito **`G:`**, con dentro **`Il mio Drive`**.
2. Riapri l'app: **se trova Google Drive, attiva la copia da sola** (circa un minuto dopo l'apertura).
   Per farla subito: **Impostazioni** (l'ingranaggio in alto a destra) → **Copia automatica nel cloud** →
   **Usa Google Drive** → **Salva e copia adesso**. Il percorso è `G:\Il mio Drive\Backup bollette`.
3. In Impostazioni, il riquadro **Stato delle copie** deve mostrare "☁️ Nel cloud" in verde.
4. Controlla dal telefono o da drive.google.com che in *Il mio Drive* sia comparsa
   la cartella **Backup bollette** con dentro uno zip.

Da quel momento su Drive c'è **uno zip al giorno con database e allegati**, sempre aggiornato.
Tiene gli ultimi 15 giorni e Google Drive li carica da soli. Lo zip di oggi viene rifatto:
- un minuto dopo l'apertura, e poi ogni 6 ore, **se le bollette sono cambiate**;
- **alla chiusura della finestra**, se papà ha inserito o modificato qualcosa;
- quando premi **Salva e copia adesso** in Impostazioni, anche se non è cambiato niente.

Se non è cambiato niente, non riscrive: Drive non ricarica file uguali.
Lo spazio è poco: pochi MB per zip, anche con molte foto. I 15 GB gratuiti bastano per anni.

> **Alternative:** se un giorno papà avrà OneDrive, compare il pulsante **Usa OneDrive**.
> Va bene anche un disco esterno sempre collegato: basta scrivere il percorso a mano.
>
> Google Drive per desktop resta acceso in background e consuma un po' di risorse.
> Su un PC molto lento puoi impostare *Preferenze → Google Drive → Streaming dei file*,
> la modalità più leggera, e disattivare il backup delle cartelle (Foto, Documenti…):
> a noi serve solo l'unità G:.

### c) Copia su chiavetta (manuale, ogni tanto)

*Impostazioni → Copia di sicurezza su chiavetta*: si infila la chiavetta e si preme un pulsante.
Se non c'è una copia fuori dal PC da più di 30 giorni, la Home lo ricorda con un riquadro giallo.
Con la copia automatica attiva il promemoria non compare, perché conta come copia esterna.

---

### d) Le protezioni automatiche (non devi fare niente)

| Cosa può succedere | Cosa fa l'app da sola |
|---|---|
| **Blackout o PC spento di colpo**: il file delle bollette si rovina | All'avvio controlla il file. Se è rovinato lo mette da parte (`dati\bollette_rovinato_….db`), rimette l'ultimo backup buono e mostra in Home un riquadro rosso. Un file rovinato **non viene mai copiato** nei backup né su Drive |
| **Aggiornamento dell'app** | Prima di aggiornare il database fa sempre un backup (`…_prima-aggiornamento.db`) |
| **Google Drive scollegato** (password cambiata, sincronizzazione in pausa, spazio pieno) | Se la copia nel cloud non riesce da 3 giorni, in Home compare *"La copia su Google Drive non funziona da N giorni"* |
| **Data del PC sbagliata** (batteria della scheda madre scarica: il PC riparte dal 2009) | In Home compare *"La data del computer sembra sbagliata"*; finché non viene corretta nessuna copia viene cancellata e i promemoria sono sospesi |
| **Bolletta eliminata per sbaglio** | Va nel **cestino** (*Tutte le bollette → 🗑️ Cestino*): per 30 giorni si rimette con un clic |

### e) Se un virus cifra i file (ransomware)

Un virus di questo tipo cifra anche la cartella di Google Drive, che poi carica online i file cifrati. Le difese sono due:

1. **Le versioni precedenti su Google Drive.** Da drive.google.com apri la cartella *Backup bollette*,
   clic destro su uno zip → **Gestisci versioni** (o *Informazioni sul file → Versioni*): Drive tiene le
   versioni precedenti per 30 giorni. Scarica quella con la data prima dell'attacco.
   Anche il **Cestino** di Drive tiene i file eliminati per 30 giorni.
2. **La chiavetta staccata.** Una chiavetta non collegata non può essere toccata da nessun virus.
   Per questo la chiavetta va **staccata subito dopo la copia** e non lasciata nel PC.

Poi si recupera come al punto 4, su un PC ripulito o reinstallato.

---

## 4. Se il PC si rompe: recuperare tutto

### Il protocollo (lo può fare anche papà)

1. Sul PC nuovo installa **Google Drive per desktop** ed entra con lo stesso account Google.
   Aspetta che compaia l'unità `G:` con `Il mio Drive`. La prima volta può volerci qualche minuto.
2. Installa l'app come al punto 2 e aprila.
3. La Home trova da sola la copia e mostra:

   > 🛟 **Ho trovato una copia delle tue bollette**: del *giorno e ora*, con *N* bollette. Trovata su: Google Drive

4. Premi **Recupera le mie bollette**. Tornano bollette, allegati e bollette fisse,
   e la copia automatica su Google Drive riparte da sola.

Se invece della copia su Drive c'è una chiavetta, infilala prima di aprire l'app:
l'app cerca anche nella cartella `Backup bollette` delle chiavette.

### Se la Home non trova niente

- Compare il riquadro "👋 Benvenuto!" con **Cerca di nuovo**: aspetta che Google Drive finisca
  di sincronizzarsi, o infila la chiavetta, e premilo.
- Da **Impostazioni → Recupera da una copia completa → Cerca le copie** vedi tutte le copie trovate
  (data, posto, numero di bollette) e puoi scegliere quale recuperare.
  Il recupero salva prima le bollette di adesso, quindi si può sempre annullare.

### Le protezioni

- Finché il PC nuovo è vuoto, l'app **non scrive niente su Google Drive**: non c'è il rischio
  che copie vuote prendano il posto di quelle buone.
- La pulizia delle copie vecchie **non cancella mai una copia con più bollette** di quelle che ci sono adesso.

### Recupero a mano (se l'app non si apre proprio)

1. Da drive.google.com scarica l'ultimo `bollette_completo_AAAA-MM-GG_….zip` (la data è nel nome).
2. Con l'app chiusa, scompattalo in `C:\Bollette\dati`, in modo che risulti `C:\Bollette\dati\bollette.db`.
3. Apri l'app.

---

## 5. Aggiornare l'app

1. Sul tuo PC: `scripts/pubblica.sh` e copia il nuovo `Bollette.exe` sulla chiavetta.
2. Sul PC di papà chiudi la finestra e aspetta 10 secondi: l'app si spegne da sola.
3. Sostituisci **solo** `C:\Bollette\Bollette.exe`. **Non toccare la cartella `dati`.**
4. Al primo avvio l'app fa un backup e aggiorna da sola il database se serve.

---

## 6. Se qualcosa non va

| Problema | Cosa fare |
|----------|-----------|
| Doppio clic e non succede niente | Aspetta 10-20 secondi: il primo avvio su un PC lento è più lungo. Poi apri Edge su `http://127.0.0.1:5180` |
| "Riconnessione in corso…" che non finisce | L'app si era spenta: chiudi la finestra e riaprila dal collegamento |
| Papà ha cancellato una bolletta per sbaglio | *Tutte le bollette → 🗑️ Cestino → Rimetti* (entro 30 giorni). Oltre, *Impostazioni → Backup sul computer → Ripristina* |
| Riquadro rosso "il file delle bollette si era rovinato" | L'app ha già rimesso l'ultimo backup buono: controlla che ci siano le ultime bollette e premi *Ho capito*. Il file rovinato resta in `dati\` per sicurezza |
| Riquadro "la data del computer sembra sbagliata" | Correggi data e ora di Windows (e, se si ripete a ogni accensione, fai cambiare la batteria della scheda madre) |
| Non riesco a cancellare o sostituire `Bollette.exe` | L'app è ancora accesa: chiudi la finestra e aspetta 10 secondi (o termina `Bollette.exe` da Gestione attività) |
| L'antivirus cancella o blocca l'exe | Aggiungi `C:\Bollette` alle esclusioni e ricopia l'exe |
| "Prova la notifica" mostra un errore di PowerShell | Mandami il testo dell'errore (è anche in `dati\log.txt`) |
| La notifica del promemoria non compare | *Start → Impostazioni → Sistema → Notifiche e azioni*: le notifiche devono essere attive, e anche quelle di "Le bollette" (compare dopo la prima prova). Controlla anche che "Assistente notifiche" / "Non disturbare" sia spento |
| Controllare l'attività del promemoria | Apri *Utilità di pianificazione* (cercala dal menu Start): c'è "Le bollette - promemoria". Il log del promemoria è in `dati\log.txt` |
| Errore strano | Guarda `C:\Bollette\dati\log.txt` (in fondo ci sono gli ultimi messaggi) |
| Porta 5180 occupata da un altro programma | Crea `C:\Bollette\appsettings.json` con `{ "Avvio": { "Porta": 5181 } }` |

---

## 7. Da spiegare a papà (5 minuti)

1. **Arriva una bolletta** → *Aggiungi una bolletta*: si sceglie il tipo, l'importo e la scadenza.
   Se vuole, allega la foto o il PDF.
2. **Ha pagato** → *Ho pagato* sulla bolletta, sceglie come ha pagato e conferma.
3. **Le bollette che arrivano sempre** (luce, gas, TARI) → *Bollette fisse*: compaiono da sole
   in Home un mese prima della scadenza, con l'importo stimato da correggere.
4. In Home: **rosso** = scaduta, **giallo** = da pagare, **verde** = pagata.
5. Se compare il **riquadro giallo della chiavetta**, infila la chiavetta e premi il pulsante.
6. **Ha eliminato una bolletta per sbaglio?** *Tutte le bollette → 🗑️ Cestino → Rimetti*.
7. Se in Home compare un **riquadro rosso o giallo** che dice di chiamarti, chiamati 🙂
8. La **notifica in basso a destra** ricorda le bollette che scadono domani o oggi:
   un clic su *Apri le bollette* e poi **Ho pagato**.
