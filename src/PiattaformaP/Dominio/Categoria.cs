namespace PiattaformaP.Dominio;

/// <summary>
/// Tipo di spesa (Luce, Gas, Acqua...), con l'icona e il colore usati nelle pagine.
/// </summary>
public class Categoria
{
    public int Id { get; set; }

    public string Nome { get; set; } = string.Empty;

    /// <summary>
    /// Emoji mostrata accanto alla bolletta: si legge bene anche senza occhiali.
    /// </summary>
    public string Icona { get; set; } = "📄";

    /// <summary>
    /// Colore esadecimale (es. <c>#F59E0B</c>) per il bordo delle card e le barre del riepilogo.
    /// </summary>
    public string Colore { get; set; } = "#64748B";

    /// <summary>
    /// Posizione nell'elenco: le categorie più usate vengono prima.
    /// </summary>
    public int Ordine { get; set; }
}
