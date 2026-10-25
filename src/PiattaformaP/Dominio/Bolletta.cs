namespace PiattaformaP.Dominio;

/// <summary>
/// Una bolletta o un bollettino da pagare (o già pagato).
/// </summary>
/// <remarks>
/// È l'unica entità che compare nelle pagine: le bollette fisse si limitano
/// a crearne di nuove quando si avvicina la scadenza.
/// </remarks>
public class Bolletta
{
    public int Id { get; set; }

    public int CategoriaId { get; set; }

    public Categoria? Categoria { get; set; }

    /// <summary>
    /// Chi la manda (Enel, Comune, Condominio...); facoltativo.
    /// </summary>
    public string? Fornitore { get; set; }

    /// <summary>
    /// Periodo a cui si riferisce, scritto libero (es. "Settembre-Ottobre 2026").
    /// </summary>
    public string? Periodo { get; set; }

    public decimal Importo { get; set; }

    /// <summary>
    /// <see langword="true"/> se l'importo è quello stimato da una bolletta fissa
    /// e va controllato quando arriva la bolletta vera.
    /// </summary>
    public bool ImportoStimato { get; set; }

    public DateOnly Scadenza { get; set; }

    /// <summary>
    /// Giorno del pagamento; <see langword="null"/> finché è da pagare.
    /// </summary>
    public DateOnly? DataPagamento { get; set; }

    public MetodoPagamento? Metodo { get; set; }

    public string? Note { get; set; }

    /// <summary>
    /// Bolletta fissa che l'ha creata, se c'è.
    /// </summary>
    public int? BollettaFissaId { get; set; }

    public BollettaFissa? BollettaFissa { get; set; }

    /// <summary>
    /// Numero della scadenza della bolletta fissa (1 = prima).
    /// </summary>
    public int? Occorrenza { get; set; }

    public List<Allegato> Allegati { get; set; } = [];

    /// <summary>
    /// Quando è stata messa nel cestino; <see langword="null"/> se non è eliminata.
    /// Dal cestino si può rimettere per 30 giorni, poi viene cancellata davvero.
    /// </summary>
    public DateTime? EliminataIl { get; set; }

    public bool Pagata => DataPagamento.HasValue;

    /// <summary>
    /// Nome da mostrare: il fornitore se c'è, altrimenti la categoria.
    /// </summary>
    public string Titolo => string.IsNullOrWhiteSpace(Fornitore)
        ? Categoria?.Nome ?? string.Empty
        : Fornitore;

    public void SegnaPagata(DateOnly data, MetodoPagamento metodo)
    {
        DataPagamento = data;
        Metodo = metodo;
    }

    public void AnnullaPagamento()
    {
        DataPagamento = null;
        Metodo = null;
    }
}
