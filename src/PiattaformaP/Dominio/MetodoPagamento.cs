namespace PiattaformaP.Dominio;

/// <summary>
/// Come è stata pagata una bolletta.
/// </summary>
public enum MetodoPagamento
{
    BollettinoPostale = 1,
    PagoPA = 2,
    Domiciliazione = 3,
    Bonifico = 4,
    Carta = 5,
    Contanti = 6,
    Altro = 7
}

public static class MetodoPagamentoExtensions
{
    public static string Nome(this MetodoPagamento metodo) => metodo switch
    {
        MetodoPagamento.BollettinoPostale => "Bollettino postale",
        MetodoPagamento.PagoPA => "PagoPA",
        MetodoPagamento.Domiciliazione => "Addebito in banca",
        MetodoPagamento.Bonifico => "Bonifico",
        MetodoPagamento.Carta => "Carta",
        MetodoPagamento.Contanti => "Contanti",
        _ => "Altro"
    };

    public static string Icona(this MetodoPagamento metodo) => metodo switch
    {
        MetodoPagamento.BollettinoPostale => "📮",
        MetodoPagamento.PagoPA => "🧾",
        MetodoPagamento.Domiciliazione => "🏦",
        MetodoPagamento.Bonifico => "💸",
        MetodoPagamento.Carta => "💳",
        MetodoPagamento.Contanti => "💶",
        _ => "❔"
    };
}
