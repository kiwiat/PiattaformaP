namespace PiattaformaP.Dominio;

/// <summary>
/// Ogni quanti mesi arriva una bolletta fissa.
/// Il valore è il numero di mesi, così il calcolo delle date è una moltiplicazione.
/// </summary>
public enum Frequenza
{
    Mensile = 1,
    Bimestrale = 2,
    Trimestrale = 3,
    Quadrimestrale = 4,
    Semestrale = 6,
    Annuale = 12
}

public static class FrequenzaExtensions
{
    public static string Descrizione(this Frequenza frequenza) => frequenza switch
    {
        Frequenza.Mensile => "ogni mese",
        Frequenza.Annuale => "ogni anno",
        _ => $"ogni {(int)frequenza} mesi"
    };
}

/// <summary>
/// Bolletta che arriva a intervalli regolari (luce ogni 2 mesi, TARI ogni anno, rate...).
/// Il generatore crea la <see cref="Bolletta"/> qualche settimana prima di ogni scadenza.
/// </summary>
/// <remarks>
/// La logica delle date viene da LifeCore (Ricorrenza): ogni scadenza si calcola
/// sempre dalla prima, quindi una bolletta del 31 cade il 28/29 a febbraio
/// e torna al 31 nei mesi lunghi.
/// </remarks>
public class BollettaFissa
{
    /// <summary>
    /// Quanti giorni prima della scadenza compare la bolletta da pagare.
    /// </summary>
    public const int GiorniAnticipo = 30;

    public int Id { get; set; }

    public int CategoriaId { get; set; }

    public Categoria? Categoria { get; set; }

    public string? Fornitore { get; set; }

    /// <summary>
    /// Importo indicativo: ogni bolletta creata va poi controllata.
    /// </summary>
    public decimal ImportoStimato { get; set; }

    public Frequenza Frequenza { get; set; } = Frequenza.Bimestrale;

    public DateOnly PrimaScadenza { get; set; }

    /// <summary>
    /// Numero totale di scadenze (es. 10 rate); <see langword="null"/> se non finisce.
    /// </summary>
    public int? NumeroScadenze { get; set; }

    /// <summary>
    /// Ultima data utile; <see langword="null"/> se non finisce.
    /// </summary>
    public DateOnly? DataFine { get; set; }

    /// <summary>
    /// <see langword="true"/>: la paga la banca (domiciliazione), quindi alla scadenza
    /// la bolletta viene segnata pagata da sola.
    /// </summary>
    public bool Domiciliata { get; set; }

    public string? Note { get; set; }

    /// <summary>
    /// Scadenze per cui è già stata creata la bolletta.
    /// Non torna mai indietro: una bolletta creata e poi eliminata non viene ricreata.
    /// </summary>
    public int OccorrenzeGenerate { get; set; }

    /// <summary>
    /// <see langword="false"/> quando tutte le scadenze sono state create.
    /// </summary>
    public bool Attiva { get; set; } = true;

    public string Titolo => string.IsNullOrWhiteSpace(Fornitore)
        ? Categoria?.Nome ?? string.Empty
        : Fornitore;

    /// <summary>
    /// Data della scadenza numero <paramref name="indice"/> (0 = prima).
    /// </summary>
    public DateOnly DataOccorrenza(int indice) =>
        PrimaScadenza.AddMonths(indice * (int)Frequenza);

    /// <summary>
    /// Data della prossima scadenza da creare, o <see langword="null"/> se è conclusa.
    /// </summary>
    public DateOnly? ProssimaData()
    {
        if (NumeroScadenze.HasValue && OccorrenzeGenerate >= NumeroScadenze.Value)
            return null;

        var data = DataOccorrenza(OccorrenzeGenerate);

        return DataFine.HasValue && data > DataFine.Value ? null : data;
    }

    /// <summary>
    /// Quanto costa in media in un anno (per le bollette senza fine).
    /// </summary>
    public decimal CostoAnnuo => ImportoStimato * (12 / (int)Frequenza);
}
