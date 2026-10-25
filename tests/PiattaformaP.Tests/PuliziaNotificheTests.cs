using Microsoft.Extensions.Logging.Abstractions;
using PiattaformaP.Desktop;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class PuliziaNotificheTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    [Fact]
    public void TogleIResti_UnaVoltaSola()
    {
        var icona = Path.Combine(test.Cartelle.Radice, "icona.png");
        File.WriteAllBytes(icona, [1, 2, 3]);

        PuliziaNotifiche.Esegui(test.Impostazioni(), NullLogger.Instance);

        Assert.False(File.Exists(icona));
        Assert.True(test.Impostazioni().Leggi().PuliziaNotificheFatta);

        // Già fatta: un'icona ricomparsa non viene più toccata (non si rifà a ogni avvio).
        File.WriteAllBytes(icona, [1]);
        PuliziaNotifiche.Esegui(test.Impostazioni(), NullLogger.Instance);
        Assert.True(File.Exists(icona));
    }

    [Fact]
    public void LeVecchieImpostazioniDeiPromemoriaVengonoIgnorate()
    {
        File.WriteAllText(Path.Combine(test.Cartelle.Radice, "impostazioni.json"),
            """{ "PromemoriaAttivo": true, "OraPromemoria": "07:30:00", "CartellaCopiaAutomatica": "G:\\Il mio Drive" }""");

        Assert.Equal(@"G:\Il mio Drive", test.Impostazioni().Leggi().CartellaCopiaAutomatica);
    }
}
