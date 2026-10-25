namespace PiattaformaP.Dati;

/// <summary>
/// Dove l'applicazione tiene database, allegati e backup.
/// </summary>
/// <remarks>
/// Di default è la cartella <c>dati</c> accanto all'exe: copiando la cartella
/// dell'applicazione si porta via tutto, e il backup è un file da copiare.
/// In sviluppo si sceglie con <c>Dati:Cartella</c> in appsettings.
/// </remarks>
public class CartelleDati
{
    public CartelleDati(string radice)
    {
        Radice = Path.GetFullPath(radice);
        Allegati = Path.Combine(Radice, "allegati");
        Backup = Path.Combine(Radice, "backup");
        Database = Path.Combine(Radice, "bollette.db");
    }

    public string Radice { get; }

    public string Database { get; }

    public string Allegati { get; }

    public string Backup { get; }

    public string ConnectionString => $"Data Source={Database};Foreign Keys=True";

    public void Crea()
    {
        Directory.CreateDirectory(Radice);
        Directory.CreateDirectory(Allegati);
        Directory.CreateDirectory(Backup);
    }

    /// <summary>
    /// Cartella dei dati: quella configurata (relativa alla cartella corrente, cioè quella del progetto con dotnet run)
    /// oppure <c>dati</c> accanto all'eseguibile.
    /// </summary>
    public static CartelleDati DaConfigurazione(IConfiguration configurazione, string cartellaCorrente)
    {
        var configurata = configurazione["Dati:Cartella"];

        if (!string.IsNullOrWhiteSpace(configurata))
            return new CartelleDati(Path.Combine(cartellaCorrente, configurata));

        // Environment.ProcessPath e non AppContext.BaseDirectory: l'exe pubblicato
        // si estrae in una cartella temporanea e i dati non devono finire lì.
        var cartellaExe = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

        return new CartelleDati(Path.Combine(cartellaExe, "dati"));
    }
}
