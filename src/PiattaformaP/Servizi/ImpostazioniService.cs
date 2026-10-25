using System.Text.Json;
using PiattaformaP.Dati;

namespace PiattaformaP.Servizi;

/// <summary>
/// Impostazioni scelte dalla pagina Impostazioni, salvate in <c>dati/impostazioni.json</c>
/// (così viaggiano insieme ai dati e finiscono nei backup completi).
/// </summary>
public class ImpostazioniApp
{
    /// <summary>
    /// Cartella in cui fare ogni giorno una copia completa, ad esempio dentro OneDrive:
    /// se il PC si rompe, le bollette sono già al sicuro nel cloud.
    /// </summary>
    public string? CartellaCopiaAutomatica { get; set; }

    /// <summary>
    /// <see langword="true"/> se l'utente ha spento la copia automatica:
    /// l'app non la riattiva da sola anche se trova Google Drive.
    /// </summary>
    public bool CopiaAutomaticaSpenta { get; set; }

    /// <summary>
    /// Ultima copia completa fuori dal PC, scritta dalla versione 1.0.0
    /// (che non distingueva chiavetta e cloud). Resta per i file già esistenti.
    /// </summary>
    public DateTime? UltimaCopiaEsterna { get; set; }

    public DateTime? UltimaCopiaCloud { get; set; }

    /// <summary>
    /// Impronta (SHA-256) del database nell'ultima copia nel cloud: se non cambia, non si ricopia.
    /// </summary>
    public string? ImprontaUltimaCopiaCloud { get; set; }

    public DateTime? UltimaCopiaChiavetta { get; set; }

    /// <summary>
    /// <see langword="true"/> quando, a database vuoto, si è già scelto se recuperare
    /// una copia o iniziare da zero: la Home non lo chiede più.
    /// </summary>
    public bool SceltaRecuperoFatta { get; set; }

    /// <summary>
    /// Notifica di Windows per le bollette che scadono domani o oggi.
    /// </summary>
    public bool PromemoriaAttivo { get; set; } = true;

    /// <summary>
    /// Ora del controllo giornaliero (in più c'è sempre quello all'accensione del PC).
    /// </summary>
    public TimeOnly OraPromemoria { get; set; } = new(7, 30);

    /// <summary>
    /// Giorno dell'ultima notifica mostrata: al massimo una al giorno.
    /// </summary>
    public DateOnly? UltimoPromemoria { get; set; }

    /// <summary>
    /// Com'è registrata l'attività pianificata ("percorso exe|ora"), per non rifarla a ogni avvio.
    /// </summary>
    public string? AttivitaPianificataRegistrata { get; set; }

    /// <summary>
    /// Avviso importante da mostrare in Home finché non viene chiuso (es. database rovinato e ripristinato).
    /// </summary>
    public string? AvvisoDatabase { get; set; }

    /// <summary>
    /// Da quando la copia nel cloud non riesce; <see langword="null"/> se l'ultima è andata bene.
    /// </summary>
    public DateTime? CopiaCloudInErroreDa { get; set; }

    /// <summary>
    /// La data più avanti mai vista dall'app: se l'orologio del PC torna indietro, è sbagliato.
    /// </summary>
    public DateTime? UltimaDataVista { get; set; }
}

public class ImpostazioniService(CartelleDati cartelle, ILogger<ImpostazioniService> logger)
{
    private static readonly JsonSerializerOptions Opzioni = new() { WriteIndented = true };
    private readonly Lock blocco = new();

    private string Percorso => Path.Combine(cartelle.Radice, "impostazioni.json");

    public string CartellaDati => cartelle.Radice;

    public ImpostazioniApp Leggi()
    {
        lock (blocco)
        {
            try
            {
                return File.Exists(Percorso)
                    ? JsonSerializer.Deserialize<ImpostazioniApp>(File.ReadAllText(Percorso)) ?? new()
                    : new();
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning(ex, "Impostazioni illeggibili: uso quelle predefinite");
                return new();
            }
        }
    }

    public void Modifica(Action<ImpostazioniApp> modifica)
    {
        lock (blocco)
        {
            var impostazioni = Leggi();
            modifica(impostazioni);
            File.WriteAllText(Percorso, JsonSerializer.Serialize(impostazioni, Opzioni));
        }
    }

    /// <summary>
    /// La cartella di Google Drive per desktop, se è installato.
    /// Su Windows Drive crea un'unità virtuale (di solito G:) con dentro "Il mio Drive"
    /// (o "My Drive" se Windows è in inglese): quello che si scrive lì finisce nel cloud.
    /// </summary>
    public static string? CartellaGoogleDrive()
    {
        string[] nomi = ["Il mio Drive", "My Drive"];

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                    continue;

                foreach (var nome in nomi)
                {
                    var cartella = Path.Combine(drive.RootDirectory.FullName, nome);

                    if (Directory.Exists(cartella))
                        return Path.Combine(cartella, "Backup bollette");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return null;
    }

    /// <summary>
    /// La cartella di OneDrive dell'utente, se c'è (su Windows 10 di solito sì).
    /// </summary>
    public static string? CartellaOneDrive()
    {
        var oneDrive = Environment.GetEnvironmentVariable("OneDrive")
                       ?? Environment.GetEnvironmentVariable("OneDriveConsumer");

        return !string.IsNullOrWhiteSpace(oneDrive) && Directory.Exists(oneDrive)
            ? Path.Combine(oneDrive, "Backup bollette")
            : null;
    }
}
