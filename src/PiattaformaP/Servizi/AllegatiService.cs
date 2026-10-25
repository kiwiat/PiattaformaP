using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;
using PiattaformaP.Dominio;

namespace PiattaformaP.Servizi;

/// <summary>
/// File scelto nella pagina e già letto in memoria, pronto da salvare.
/// </summary>
public record FileScelto(string Nome, string ContentType, byte[] Dati);

/// <summary>
/// File allegati alle bollette: PDF e foto, salvati nella cartella degli allegati.
/// </summary>
public class AllegatiService(
    IDbContextFactory<AppDbContext> dbFactory,
    CartelleDati cartelle,
    TimeProvider timeProvider,
    ILogger<AllegatiService> logger)
{
    public const long DimensioneMassima = 25 * 1024 * 1024;

    /// <summary>
    /// Tipi accettati dal selettore dei file.
    /// </summary>
    public const string TipiAccettati = ".pdf,.jpg,.jpeg,.png,.webp,.heic,image/*,application/pdf";

    public async Task<Allegato> SalvaAsync(int bollettaId, FileScelto file)
    {
        if (file.Dati.Length > DimensioneMassima)
            throw new ErroreValidazione($"Il file \"{file.Nome}\" è troppo grande (massimo 25 MB).");

        var estensione = Path.GetExtension(file.Nome).ToLowerInvariant();
        var nomeFile = $"{bollettaId}_{Guid.NewGuid():N}{estensione}";
        var percorso = Path.Combine(cartelle.Allegati, nomeFile);

        await File.WriteAllBytesAsync(percorso, file.Dati);

        var allegato = new Allegato
        {
            BollettaId = bollettaId,
            NomeOriginale = Path.GetFileName(file.Nome),
            NomeFile = nomeFile,
            ContentType = string.IsNullOrWhiteSpace(file.ContentType) ? TipoDaEstensione(estensione) : file.ContentType,
            Dimensione = file.Dati.Length,
            CaricatoIl = timeProvider.GetLocalNow().DateTime
        };

        try
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            db.Allegati.Add(allegato);
            await db.SaveChangesAsync();
        }
        catch
        {
            File.Delete(percorso);
            throw;
        }

        return allegato;
    }

    public async Task<Allegato?> GetAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await db.Allegati.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task EliminaAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var allegato = await db.Allegati.FindAsync(id);

        if (allegato is null)
            return;

        db.Allegati.Remove(allegato);
        await db.SaveChangesAsync();

        EliminaFile(allegato);
    }

    public string Percorso(Allegato allegato) => Path.Combine(cartelle.Allegati, allegato.NomeFile);

    /// <summary>
    /// Cancella il file dal disco; se non ci riesce lo segnala nel log e va avanti.
    /// </summary>
    public void EliminaFile(Allegato allegato)
    {
        try
        {
            File.Delete(Percorso(allegato));
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Impossibile eliminare l'allegato {File}", allegato.NomeFile);
        }
    }

    private static string TipoDaEstensione(string estensione) => estensione switch
    {
        ".pdf" => "application/pdf",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".heic" => "image/heic",
        _ => "application/octet-stream"
    };
}
