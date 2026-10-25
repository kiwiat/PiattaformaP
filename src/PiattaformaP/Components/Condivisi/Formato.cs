using System.Globalization;

namespace PiattaformaP.Components.Condivisi;

/// <summary>
/// Formattazione di importi e date, sempre in italiano.
/// </summary>
public static class Formato
{
    private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");

    public static string Euro(decimal importo) => importo.ToString("C2", Italiano);

    /// <summary>
    /// Importo senza centesimi, per i totali grandi del riepilogo.
    /// </summary>
    public static string EuroTondo(decimal importo) => importo.ToString("C0", Italiano);

    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", Italiano);

    public static string Data(DateOnly? data) => data.HasValue ? Data(data.Value) : "";

    /// <summary>
    /// "giovedì 30 ottobre" (con l'anno solo se non è quello in corso).
    /// </summary>
    public static string DataLunga(DateOnly data, DateOnly oggi) =>
        data.ToString(data.Year == oggi.Year ? "dddd d MMMM" : "dddd d MMMM yyyy", Italiano);

    public static string NomeMese(int mese) =>
        Italiano.DateTimeFormat.GetMonthName(mese) is var nome ? char.ToUpper(nome[0]) + nome[1..] : "";

    public static string MeseBreve(int mese) =>
        Italiano.DateTimeFormat.GetAbbreviatedMonthName(mese) is var nome ? char.ToUpper(nome[0]) + nome[1..] : "";

    /// <summary>
    /// Quando scade, a parole: "oggi", "domani", "tra 5 giorni", "scaduta da 3 giorni".
    /// </summary>
    public static string QuandoScade(DateOnly scadenza, DateOnly oggi)
    {
        var giorni = scadenza.DayNumber - oggi.DayNumber;

        return giorni switch
        {
            0 => "scade oggi",
            1 => "scade domani",
            -1 => "scaduta ieri",
            > 1 => $"scade tra {giorni} giorni",
            _ => $"scaduta da {-giorni} giorni"
        };
    }

    public static string Dimensione(long byte_) => byte_ switch
    {
        < 1024 => $"{byte_} byte",
        < 1024 * 1024 => $"{byte_ / 1024.0:0} KB",
        _ => $"{byte_ / 1024.0 / 1024.0:0.0} MB"
    };

    /// <summary>
    /// Saluto in base all'ora del giorno.
    /// </summary>
    public static string Saluto(int ora) => ora switch
    {
        < 13 => "Buongiorno",
        < 18 => "Buon pomeriggio",
        _ => "Buonasera"
    };
}
