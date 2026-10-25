namespace PiattaformaP.Servizi;

/// <summary>
/// Dati non validi: il messaggio è scritto per essere mostrato così com'è.
/// </summary>
public class ErroreValidazione(string messaggio) : Exception(messaggio);

public static class TimeProviderExtensions
{
    public static DateOnly Oggi(this TimeProvider timeProvider) =>
        DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
}
