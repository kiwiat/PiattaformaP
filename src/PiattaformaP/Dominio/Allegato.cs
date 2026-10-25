namespace PiattaformaP.Dominio;

/// <summary>
/// File allegato a una bolletta: il PDF, la foto della bolletta o della ricevuta.
/// Il file sta nella cartella degli allegati, il database tiene solo i dati.
/// </summary>
public class Allegato
{
    public int Id { get; set; }

    public int BollettaId { get; set; }

    public Bolletta? Bolletta { get; set; }

    /// <summary>
    /// Nome del file come l'ha scelto l'utente (mostrato nelle pagine).
    /// </summary>
    public string NomeOriginale { get; set; } = string.Empty;

    /// <summary>
    /// Nome del file su disco, univoco, relativo alla cartella degli allegati.
    /// </summary>
    public string NomeFile { get; set; } = string.Empty;

    public string ContentType { get; set; } = "application/octet-stream";

    public long Dimensione { get; set; }

    public DateTime CaricatoIl { get; set; }

    public bool IsImmagine => ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
}
