using Bunit;
using Microsoft.Extensions.DependencyInjection;
using PiattaformaP.Components.Pages;
using PiattaformaP.Dominio;
using PiattaformaP.Servizi;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

/// <summary>
/// La pagina Impostazioni quando qualcosa va storto: deve dire cosa è successo,
/// non bloccarsi con "Si è verificato un errore".
/// </summary>
public class ImpostazioniPaginaTests : IDisposable
{
    private readonly DbDiTest test = new();
    private readonly BunitContext ctx = new();

    public ImpostazioniPaginaTests()
    {
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLogging();
        ctx.Services.AddSingleton<TimeProvider>(test.Tempo);
        ctx.Services.AddSingleton(test.Cartelle);
        ctx.Services.AddSingleton(test.Impostazioni());
        ctx.Services.AddSingleton(test.Backup());
        ctx.Services.AddSingleton(test.Recupero());
        ctx.Services.AddSingleton(new CategorieService(test));
    }

    public void Dispose()
    {
        ctx.Dispose();
        test.Dispose();
    }

    [Fact]
    public async Task Ripristina_UnaCopiaRovinataDaUnMessaggio()
    {
        await test.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = 10m, Scadenza = DbDiTest.Oggi });
        await File.WriteAllBytesAsync(Path.Combine(test.Cartelle.Backup, "bollette_2026-10-24_090000_avvio.db"), new byte[8192]);

        var pagina = ctx.Render<Impostazioni>();
        pagina.FindAll("button").First(b => b.TextContent == "Ripristina").Click();
        pagina.FindAll("button").First(b => b.TextContent.Contains("Sì, torna a questa copia")).Click();

        pagina.WaitForAssertion(() => Assert.Contains("rovinata", pagina.Find(".avviso-errore").TextContent));
        Assert.Single(await test.Bollette().DaPagareAsync());
    }

    [Fact]
    public void FaiBackup_ConIlDatabaseRovinatoDaUnMessaggio()
    {
        var pagina = ctx.Render<Impostazioni>();
        test.RovinaDatabase();
        pagina.FindAll("button").First(b => b.TextContent.Contains("Fai un backup adesso")).Click();

        Assert.Contains("rovinato", pagina.Find(".avviso-errore").TextContent);
    }

    [Fact]
    public void CopiaNelCloud_ConIlDatabaseRovinatoDaUnMessaggio()
    {
        // Il file si rovina a pagina aperta (all'avvio l'app lo ripara da sola).
        // Senza chiavette vere, la cartella automatica fa la stessa copia completa.
        var cartella = Path.Combine(test.Cartelle.Radice, "cloud");
        var pagina = ctx.Render<Impostazioni>();
        test.RovinaDatabase();
        pagina.Find("input[placeholder^='Nessuna cartella']").Change(cartella);
        pagina.FindAll("button").First(b => b.TextContent.Contains("Salva e copia adesso")).Click();

        pagina.WaitForAssertion(() => Assert.Contains("rovinato", pagina.Find(".avviso-errore").TextContent));
    }
}
