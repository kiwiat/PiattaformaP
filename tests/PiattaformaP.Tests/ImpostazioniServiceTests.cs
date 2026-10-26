using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class ImpostazioniServiceTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private string File_ => Path.Combine(test.Cartelle.Radice, "impostazioni.json");

    [Fact]
    public void Modifica_NonLasciaFileTemporanei()
    {
        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = "G:\\Il mio Drive\\Backup bollette");

        Assert.Equal("G:\\Il mio Drive\\Backup bollette", test.Impostazioni().Leggi().CartellaCopiaAutomatica);
        Assert.False(File.Exists(File_ + ".tmp"));
    }

    [Fact]
    public void Modifica_UnaScritturaNonRiuscitaLasciaIntereLeImpostazioniDiPrima()
    {
        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = "prima");

        // La scrittura si interrompe (qui: al posto del file temporaneo c'è una cartella),
        // come se andasse via la corrente: il file vero non deve restare scritto a metà.
        Directory.CreateDirectory(File_ + ".tmp");

        Assert.ThrowsAny<Exception>(() => test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = "dopo"));

        Assert.Equal("prima", test.Impostazioni().Leggi().CartellaCopiaAutomatica);
    }
}
