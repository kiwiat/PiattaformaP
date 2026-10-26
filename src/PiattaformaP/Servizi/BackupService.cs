using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;

namespace PiattaformaP.Servizi;

/// <param name="Nome">Nome del file nella cartella dei backup.</param>
/// <param name="Data">Quando è stato fatto.</param>
/// <param name="Dimensione">Dimensione in byte.</param>
/// <param name="Automatico">Fatto all'avvio (e quindi soggetto a pulizia).</param>
public record InfoBackup(string Nome, DateTime Data, long Dimensione, bool Automatico);

/// <param name="Nome">Come mostrarla, es. "E:\ (CHIAVETTA)".</param>
/// <param name="Radice">Percorso della radice dell'unità.</param>
/// <param name="SpazioLibero">Byte liberi.</param>
public record Unita(string Nome, string Radice, long SpazioLibero);

/// <param name="UltimoSulComputer">Ultimo backup in dati/backup.</param>
/// <param name="CartellaCloud">Cartella della copia automatica; <see langword="null"/> se spenta.</param>
/// <param name="UltimaCloud">Ultima copia nella cartella automatica.</param>
/// <param name="UltimaChiavetta">Ultima copia su chiavetta.</param>
public record StatoCopie(DateTime? UltimoSulComputer, string? CartellaCloud, DateTime? UltimaCloud, DateTime? UltimaChiavetta);

/// <summary>
/// Backup del database: automatico all'avvio, a mano da Impostazioni,
/// e copie complete (database e allegati) su chiavetta e nel cloud.
/// </summary>
/// <remarks>
/// Le copie usano la backup API di SQLite, che funziona anche mentre l'app è aperta.
/// Le connessioni dei backup non usano il pool, così su Windows i file non restano bloccati.
/// </remarks>
public class BackupService(
    CartelleDati cartelle,
    IDbContextFactory<AppDbContext> dbFactory,
    ImpostazioniService impostazioni,
    TimeProvider timeProvider,
    ILogger<BackupService> logger)
{
    /// <summary>
    /// Backup automatici da tenere; i più vecchi vengono cancellati.
    /// </summary>
    public const int BackupAutomaticiDaTenere = 30;

    /// <summary>
    /// Copie complete da tenere nella cartella automatica (es. OneDrive).
    /// </summary>
    public const int CopieAutomaticheDaTenere = 15;

    /// <summary>
    /// Dopo quanti giorni senza una copia fuori dal PC la Home lo ricorda.
    /// </summary>
    public const int GiorniPromemoria = 30;

    private const string PrefissoCompleto = "bollette_completo_";

    private const string Prefisso = "bollette_";
    private const string SuffissoAutomatico = "_avvio";
    private const string FormatoData = "yyyy-MM-dd_HHmmss";

    /// <summary>
    /// Backup di inizio giornata: una volta al giorno, prima delle migration,
    /// così un aggiornamento andato male si può sempre annullare.
    /// </summary>
    public void BackupAvvio()
    {
        if (!File.Exists(cartelle.Database))
            return;

        var oggi = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (Elenco().Any(b => b.Automatico && b.Nome.StartsWith(Prefisso + oggi, StringComparison.Ordinal)))
            return;

        if (!DatabaseIntegro(cartelle.Database))
        {
            logger.LogError("Backup di avvio saltato: il database non passa il controllo di integrità");
            return;
        }

        Copia(cartelle.Database, NuovoPercorso(SuffissoAutomatico));

        if (!OrologioSospetto())
            PulisciAutomatici();
    }

    /// <summary>
    /// Ricorda la data più avanti mai vista: serve a capire se l'orologio del PC torna indietro.
    /// </summary>
    public void RegistraDataVista()
    {
        var adesso = timeProvider.GetLocalNow().DateTime;

        if (impostazioni.Leggi().UltimaDataVista is not { } ultima || adesso > ultima)
            impostazioni.Modifica(i => i.UltimaDataVista = adesso);
    }

    /// <summary>
    /// <see langword="true"/> se la data del PC è di oltre un giorno prima di una già vista
    /// (tipico dei PC vecchi con la batteria della scheda madre scarica: ripartono dal 2009).
    /// Finché è così, nessuna copia viene cancellata: le nuove sembrerebbero le più vecchie.
    /// </summary>
    public bool OrologioSospetto() =>
        impostazioni.Leggi().UltimaDataVista is { } ultima
        && ultima - timeProvider.GetLocalNow().DateTime > TimeSpan.FromDays(1);

    /// <summary>
    /// Da quanti giorni la copia nel cloud non riesce; <see langword="null"/> se funziona.
    /// </summary>
    public int? GiorniCopiaCloudInErrore() =>
        impostazioni.Leggi().CopiaCloudInErroreDa is { } da
            ? (int)(timeProvider.GetLocalNow().DateTime - da).TotalDays
            : null;

    /// <summary>
    /// Backup fatto a mano dalla pagina Impostazioni.
    /// </summary>
    public InfoBackup Esegui(string? motivo = null)
    {
        if (!DatabaseIntegro(cartelle.Database))
            throw new ErroreValidazione("Il file delle bollette sembra rovinato: chiudi e riapri l'app.");

        var percorso = NuovoPercorso(motivo is null ? "" : "_" + motivo);
        Copia(cartelle.Database, percorso);

        return Info(new FileInfo(percorso));
    }

    public List<InfoBackup> Elenco()
    {
        if (!Directory.Exists(cartelle.Backup))
            return [];

        return new DirectoryInfo(cartelle.Backup)
            .GetFiles(Prefisso + "*.db")
            .Select(Info)
            .OrderByDescending(b => b.Data)
            .ToList();
    }

    /// <summary>
    /// Rimette il database com'era nel backup indicato.
    /// Prima salva lo stato attuale, così anche il ripristino si può annullare.
    /// </summary>
    public async Task RipristinaAsync(string nome)
    {
        var percorso = PercorsoBackup(nome);

        // Un backup rovinato non deve prendere il posto delle bollette buone.
        if (!DatabaseIntegro(percorso))
            throw new ErroreValidazione("Questa copia è rovinata e non si può usare: scegline un'altra.");

        Esegui("prima-del-ripristino");

        SqliteConnection.ClearAllPools();
        Copia(percorso, cartelle.Database);
        SqliteConnection.ClearAllPools();

        // Un backup di una versione vecchia dell'app va aggiornato.
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Database.MigrateAsync();

        logger.LogInformation("Database ripristinato dal backup {Backup}", nome);
    }

    public void Elimina(string nome) => File.Delete(PercorsoBackup(nome));

    /// <summary>
    /// Chiavette e dischi esterni collegati.
    /// </summary>
    public static List<Unita> UnitaRimovibili()
    {
        var unita = new List<Unita>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                    continue;

                // Su Linux (sviluppo) DriveType non è affidabile (anche /boot risulta rimovibile):
                // le chiavette si riconoscono dal punto di mount.
                var rimovibile = OperatingSystem.IsWindows()
                    ? drive.DriveType == DriveType.Removable
                    : drive.RootDirectory.FullName.StartsWith("/run/media/", StringComparison.Ordinal)
                      || drive.RootDirectory.FullName.StartsWith("/media/", StringComparison.Ordinal);

                if (!rimovibile)
                    continue;

                var etichetta = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Chiavetta" : drive.VolumeLabel;
                unita.Add(new Unita($"{drive.Name} ({etichetta})", drive.RootDirectory.FullName, drive.AvailableFreeSpace));
            }
            catch (IOException)
            {
                // Unità sparita mentre la leggevamo (chiavetta staccata): si salta.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return unita;
    }

    /// <summary>
    /// Copia completa su chiavetta: uno zip con il database e tutti gli allegati,
    /// nella cartella "Backup bollette" dell'unità.
    /// </summary>
    /// <returns>Il percorso dello zip creato.</returns>
    public async Task<string> CopiaSuUnitaAsync(string radice) =>
        (await CopiaCompletaAsync(Path.Combine(radice, CartellaSuUnita), cloud: false, saltaSeUguale: false))!;

    /// <summary>
    /// Nome della cartella delle copie complete (sulla chiavetta e nel cloud).
    /// </summary>
    public const string CartellaSuUnita = "Backup bollette";

    /// <summary>
    /// Copia completa nella cartella automatica (es. Google Drive): una al giorno, sempre aggiornata.
    /// Se le bollette sono cambiate rispetto all'ultima copia, quella di oggi viene sostituita;
    /// se non è cambiato niente non riscrive (Drive non deve ricaricare file uguali).
    /// Tiene le copie degli ultimi <see cref="CopieAutomaticheDaTenere"/> giorni.
    /// </summary>
    /// <remarks>
    /// Protezioni per il caso "PC nuovo": con il database vuoto non scrive niente
    /// (riempirebbe la cartella di copie vuote), e non cancella mai una copia
    /// che contiene più bollette di quante ce ne sono adesso.
    /// Se la cartella non è scelta, usa da sola Google Drive o OneDrive se li trova,
    /// salvo che l'utente l'abbia spenta.
    /// </remarks>
    /// <param name="forza">Copia anche se non è cambiato niente (pulsante "Salva e copia adesso").</param>
    /// <returns>Lo zip creato, o <see langword="null"/> se non serviva o non è configurata.</returns>
    public async Task<string?> CopiaAutomaticaAsync(bool forza = false)
    {
        try
        {
            var zip = await CopiaAutomaticaSenzaControlliAsync(forza);
            impostazioni.Modifica(i => i.CopiaCloudInErroreDa = null);
            return zip;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ErroreValidazione or SqliteException)
        {
            // Drive scollegato, cartella sparita, disco pieno, database rovinato:
            // se dura qualche giorno la Home lo dice.
            var adesso = timeProvider.GetLocalNow().DateTime;
            impostazioni.Modifica(i => i.CopiaCloudInErroreDa ??= adesso);
            throw;
        }
    }

    private async Task<string?> CopiaAutomaticaSenzaControlliAsync(bool forza)
    {
        var cartella = CartellaAutomatica();

        if (cartella is null)
            return null;

        var bollette = await ContaBolletteAsync();

        if (bollette == 0)
            return null;

        var oggi = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var copieDiOggi = Directory.Exists(cartella)
            ? new DirectoryInfo(cartella).GetFiles($"{PrefissoCompleto}{oggi}_*.zip")
            : [];

        var zip = await CopiaCompletaAsync(cartella, cloud: true, saltaSeUguale: !forza && copieDiOggi.Length > 0);

        if (zip is null)
            return null;

        if (OrologioSospetto())
        {
            logger.LogWarning("Data del computer sospetta: nessuna copia vecchia viene cancellata");
            return zip;
        }

        // Quella appena fatta sostituisce le altre di oggi; poi si tolgono i giorni più vecchi.
        var daTogliere = copieDiOggi
            .Where(f => f.FullName != zip)
            .Concat(new DirectoryInfo(cartella).GetFiles(PrefissoCompleto + "*.zip")
                .OrderByDescending(f => f.Name)
                .Skip(CopieAutomaticheDaTenere));

        foreach (var vecchio in daTogliere.DistinctBy(f => f.FullName))
        {
            if (ContaBolletteNelloZip(vecchio.FullName) > bollette)
            {
                logger.LogWarning("Copia {Copia} tenuta: ha più bollette del database attuale", vecchio.Name);
                continue;
            }

            try
            {
                vecchio.Delete();
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Impossibile eliminare la copia {Copia}", vecchio.Name);
            }
        }

        return zip;
    }

    /// <summary>
    /// Cartella della copia automatica: quella scelta, oppure Google Drive / OneDrive
    /// trovati sul PC (e da quel momento salvati come scelta).
    /// </summary>
    private string? CartellaAutomatica()
    {
        var attuali = impostazioni.Leggi();

        if (!string.IsNullOrWhiteSpace(attuali.CartellaCopiaAutomatica))
            return attuali.CartellaCopiaAutomatica;

        if (attuali.CopiaAutomaticaSpenta)
            return null;

        var trovata = ImpostazioniService.CartellaGoogleDrive() ?? ImpostazioniService.CartellaOneDrive();

        if (trovata is not null)
        {
            impostazioni.Modifica(i => i.CartellaCopiaAutomatica = trovata);
            logger.LogInformation("Copia automatica attivata da sola in {Cartella}", trovata);
        }

        return trovata;
    }

    /// <summary>
    /// Giorni dall'ultima copia fuori dal PC; <see langword="null"/> se non ne è mai stata fatta una.
    /// </summary>
    public int? GiorniDallUltimaCopiaEsterna()
    {
        var i = impostazioni.Leggi();
        DateTime?[] date = [i.UltimaCopiaEsterna, i.UltimaCopiaCloud, i.UltimaCopiaChiavetta];
        var ultima = date.Max();

        return ultima is null
            ? null
            : (int)(timeProvider.GetLocalNow().DateTime - ultima.Value).TotalDays;
    }

    /// <summary>
    /// Quando è stata fatta l'ultima copia in ciascun posto, per il riquadro in Impostazioni.
    /// </summary>
    public StatoCopie Stato()
    {
        var i = impostazioni.Leggi();
        var cartella = string.IsNullOrWhiteSpace(i.CartellaCopiaAutomatica) ? null : i.CartellaCopiaAutomatica;

        // Per il cloud conta lo zip più recente davvero presente nella cartella.
        var ultimaCloud = i.UltimaCopiaCloud;
        try
        {
            if (cartella is not null && Directory.Exists(cartella))
            {
                var ultimoZip = new DirectoryInfo(cartella).GetFiles(PrefissoCompleto + "*.zip")
                    .OrderByDescending(f => f.Name)
                    .FirstOrDefault();

                if (ultimoZip is not null)
                    ultimaCloud = DataDalNome(ultimoZip);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return new StatoCopie(
            Elenco().FirstOrDefault()?.Data,
            cartella,
            ultimaCloud,
            i.UltimaCopiaChiavetta);
    }

    /// <summary>
    /// Data di una copia completa letta dal nome (bollette_completo_AAAA-MM-GG_HHmmss.zip).
    /// </summary>
    public static DateTime DataDalNome(FileInfo zip) =>
        DateTime.TryParseExact(Path.GetFileNameWithoutExtension(zip.Name)[PrefissoCompleto.Length..], FormatoData,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
            ? data
            : zip.LastWriteTime;

    /// <summary>
    /// Quante bollette ci sono in una copia completa; <see langword="null"/> se lo zip non è valido.
    /// </summary>
    public static int? ContaBolletteNelloZip(string zip)
    {
        var temporaneo = Path.Combine(Path.GetTempPath(), $"bollette_{Guid.NewGuid():N}.db");

        try
        {
            using (var archivio = ZipFile.OpenRead(zip))
            {
                var voce = archivio.GetEntry("bollette.db");

                if (voce is null)
                    return null;

                voce.ExtractToFile(temporaneo);
            }

            return ContaBollette(temporaneo);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or SqliteException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            File.Delete(temporaneo);
        }
    }

    /// <summary>
    /// Controllo di integrità di SQLite (quick_check): <see langword="false"/> se il file è rovinato
    /// o non è un database. Pochi millisecondi anche su un PC lento.
    /// </summary>
    public static bool DatabaseIntegro(string database)
    {
        if (!File.Exists(database))
            return false;

        try
        {
            using var connessione = new SqliteConnection($"Data Source={database};Mode=ReadOnly;Pooling=False;Default Timeout=5");
            connessione.Open();
            using var comando = connessione.CreateCommand();
            comando.CommandText = "PRAGMA quick_check";
            return comando.ExecuteScalar() as string == "ok";
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <summary>
    /// Bollette in un file di database; <see langword="null"/> se non è un database dell'app.
    /// </summary>
    internal static int? ContaBollette(string database)
    {
        try
        {
            using var connessione = new SqliteConnection($"Data Source={database};Mode=ReadOnly;Pooling=False;Default Timeout=5");
            connessione.Open();
            using var comando = connessione.CreateCommand();

            // Senza quelle nel cestino; le copie fatte prima della 1.3 non hanno la colonna.
            try
            {
                comando.CommandText = "SELECT COUNT(*) FROM Bollette WHERE EliminataIl IS NULL";
                return Convert.ToInt32(comando.ExecuteScalar());
            }
            catch (SqliteException)
            {
                comando.CommandText = "SELECT COUNT(*) FROM Bollette";
                return Convert.ToInt32(comando.ExecuteScalar());
            }
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    public async Task<int> ContaBolletteAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Bollette.CountAsync();
    }

    /// <summary>
    /// Zip con il database (copiato in modo sicuro anche ad app aperta) e tutti gli allegati.
    /// Basta scompattarlo nella cartella "dati" per riavere tutto.
    /// </summary>
    /// <param name="saltaSeUguale">
    /// Non fa la copia se il database è identico a quello dell'ultima copia nel cloud.
    /// </param>
    /// <returns>Lo zip creato, o <see langword="null"/> se è stato saltato.</returns>
    private async Task<string?> CopiaCompletaAsync(string cartella, bool cloud, bool saltaSeUguale)
    {
        Directory.CreateDirectory(cartella);

        var data = timeProvider.GetLocalNow().ToString(FormatoData, CultureInfo.InvariantCulture);
        var zip = Path.Combine(cartella, $"{PrefissoCompleto}{data}.zip");
        var temporaneo = Path.Combine(Path.GetTempPath(), $"bollette_{Guid.NewGuid():N}.db");

        try
        {
            Copia(cartelle.Database, temporaneo);

            // Un database rovinato non deve finire nelle copie (e prendere il posto di quelle buone).
            if (!DatabaseIntegro(temporaneo))
                throw new ErroreValidazione("Il file delle bollette sembra rovinato: copia non fatta.");

            // Impronta della copia: se è uguale all'ultima finita nel cloud, non è cambiato niente.
            var impronta = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(temporaneo)));

            if (saltaSeUguale && impronta == impostazioni.Leggi().ImprontaUltimaCopiaCloud)
                return null;

            // Due copie nello stesso secondo (doppio clic): la seconda sostituisce la prima.
            File.Delete(zip);

            await Task.Run(() =>
            {
                using var archivio = ZipFile.Open(zip, ZipArchiveMode.Create);
                archivio.CreateEntryFromFile(temporaneo, "bollette.db", CompressionLevel.Optimal);

                foreach (var file in Directory.EnumerateFiles(cartelle.Allegati))
                    archivio.CreateEntryFromFile(file, "allegati/" + Path.GetFileName(file), CompressionLevel.Fastest);
            });

            var adesso = timeProvider.GetLocalNow().DateTime;
            impostazioni.Modifica(i =>
            {
                if (cloud)
                {
                    i.UltimaCopiaCloud = adesso;
                    i.ImprontaUltimaCopiaCloud = impronta;
                }
                else
                {
                    i.UltimaCopiaChiavetta = adesso;
                }
            });
        }
        catch
        {
            File.Delete(zip);
            throw;
        }
        finally
        {
            File.Delete(temporaneo);
        }

        logger.LogInformation("Copia completa salvata in {Zip}", zip);

        return zip;
    }

    /// <summary>
    /// Copia un database con la backup API di SQLite.
    /// </summary>
    /// <remarks>
    /// In modalità WAL, se un'altra connessione si sta chiudendo proprio in quel momento,
    /// SQLite risponde "database is locked" per un istante: si riprova qualche volta.
    /// </remarks>
    internal static void Copia(string sorgente, string destinazione)
    {
        const int tentativi = 5;

        for (var tentativo = 1; ; tentativo++)
        {
            try
            {
                using var da = new SqliteConnection($"Data Source={sorgente};Mode=ReadOnly;Pooling=False");
                using var a = new SqliteConnection($"Data Source={destinazione};Pooling=False");
                da.Open();
                a.Open();
                da.BackupDatabase(a);
                return;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6 && tentativo < tentativi)
            {
                // 5 = SQLITE_BUSY, 6 = SQLITE_LOCKED
                Thread.Sleep(200 * tentativo);
            }
        }
    }

    private string NuovoPercorso(string suffisso)
    {
        var data = timeProvider.GetLocalNow().ToString(FormatoData, CultureInfo.InvariantCulture);
        return Path.Combine(cartelle.Backup, $"{Prefisso}{data}{suffisso}.db");
    }

    /// <summary>
    /// Percorso di un backup per nome, senza permettere di uscire dalla cartella.
    /// </summary>
    private string PercorsoBackup(string nome)
    {
        var percorso = Path.Combine(cartelle.Backup, Path.GetFileName(nome));

        if (!File.Exists(percorso))
            throw new ErroreValidazione("Il backup non esiste più.");

        return percorso;
    }

    private void PulisciAutomatici()
    {
        foreach (var vecchio in Elenco().Where(b => b.Automatico).Skip(BackupAutomaticiDaTenere))
        {
            try
            {
                File.Delete(Path.Combine(cartelle.Backup, vecchio.Nome));
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Impossibile eliminare il backup {Backup}", vecchio.Nome);
            }
        }
    }

    private static InfoBackup Info(FileInfo file)
    {
        var parteData = file.Name[Prefisso.Length..].Split('_', 3);
        var data = parteData.Length >= 2
                   && DateTime.TryParseExact($"{parteData[0]}_{parteData[1]}", FormatoData,
                       CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : file.LastWriteTime;

        return new InfoBackup(
            file.Name,
            data,
            file.Length,
            file.Name.EndsWith(SuffissoAutomatico + ".db", StringComparison.Ordinal));
    }
}
