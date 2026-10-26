using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PiattaformaP.Components.Condivisi;
using PiattaformaP.Dominio;
using PiattaformaP.Servizi;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

/// <summary>
/// I dialoghi della bolletta e del pagamento, provati come li usa papà: file scelti, Salva, errori.
/// </summary>
public class DialoghiTests : IDisposable
{
    private readonly DbDiTest test = new();
    private readonly BunitContext ctx = new();

    public DialoghiTests()
    {
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton<TimeProvider>(test.Tempo);
        ctx.Services.AddSingleton(test.Bollette());
        ctx.Services.AddSingleton(test.Allegati());
        ctx.Services.AddSingleton(new CategorieService(test));
    }

    public void Dispose()
    {
        ctx.Dispose();
        test.Dispose();
    }

    [Fact]
    public async Task NuovaBolletta_SalvaAspettaCheIlFileSiaCaricato()
    {
        var chiuso = false;
        var dialogo = ctx.Render<DialogoBolletta>(p => p.Add(d => d.OnChiuso, (bool _) => chiuso = true));
        CompilaLuce(dialogo, "50");

        var via = new TaskCompletionSource();
        var caricamento = ScegliFile(dialogo, new FileDiProva("bolletta.pdf", new byte[1000], via.Task));

        var salva = dialogo.Find(".dialogo-piede .btn-primary");
        Assert.True(salva.HasAttribute("disabled"));
        Assert.Contains("Attendi il file", salva.TextContent);

        via.SetResult();
        await caricamento;

        dialogo.WaitForAssertion(() => Assert.False(dialogo.Find(".dialogo-piede .btn-primary").HasAttribute("disabled")));
        dialogo.Find(".dialogo-piede .btn-primary").Click();

        dialogo.WaitForAssertion(() => Assert.True(chiuso));
        var bolletta = Assert.Single(await test.Bollette().CercaAsync(new FiltroBollette()));
        Assert.Single(bolletta.Allegati);
    }

    [Fact]
    public async Task NuovaBolletta_RiprovandoDopoUnAllegatoNonSalvatoNonNasceUnDoppione()
    {
        bool? esito = null;
        var dialogo = ctx.Render<DialogoBolletta>(p => p.Add(d => d.OnChiuso, (bool modificato) => esito = modificato));
        CompilaLuce(dialogo, "50");
        await ScegliFile(dialogo, new FileDiProva("bolletta.pdf", new byte[1000]));

        // La cartella degli allegati sparisce (chiavetta, disco, permessi): il file non si salva.
        Directory.Delete(test.Cartelle.Allegati, recursive: true);
        dialogo.Find(".dialogo-piede .btn-primary").Click();

        dialogo.WaitForAssertion(() => Assert.Contains("La bolletta è salvata", dialogo.Find(".avviso-errore").TextContent));

        Directory.CreateDirectory(test.Cartelle.Allegati);
        dialogo.Find(".dialogo-piede .btn-primary").Click();

        dialogo.WaitForAssertion(() => Assert.True(esito));
        var bolletta = Assert.Single(await test.Bollette().CercaAsync(new FiltroBollette()));
        Assert.Single(bolletta.Allegati);
    }

    [Fact]
    public async Task NuovaBolletta_AnnullandoDopoUnAllegatoNonSalvatoLaPaginaSiAggiorna()
    {
        bool? esito = null;
        var dialogo = ctx.Render<DialogoBolletta>(p => p.Add(d => d.OnChiuso, (bool modificato) => esito = modificato));
        CompilaLuce(dialogo, "50");
        await ScegliFile(dialogo, new FileDiProva("bolletta.pdf", new byte[1000]));

        Directory.Delete(test.Cartelle.Allegati, recursive: true);
        dialogo.Find(".dialogo-piede .btn-primary").Click();
        dialogo.WaitForAssertion(() => Assert.NotNull(dialogo.Find(".avviso-errore")));

        dialogo.Find(".dialogo-piede .btn-outline-secondary").Click();

        Assert.True(esito);
    }

    [Fact]
    public async Task SceltaFile_TroppiFileInsiemeDannoUnAvvisoNonUnErrore()
    {
        var dialogo = ctx.Render<DialogoBolletta>();
        dialogo.WaitForElement(".tessera");

        var file = Enumerable.Range(1, CaricaFile.MassimoFile + 1)
            .Select(i => (IBrowserFile)new FileDiProva($"foto{i}.jpg", new byte[10]))
            .ToList();

        await dialogo.InvokeAsync(() => dialogo.FindComponent<InputFile>().Instance.OnChange
            .InvokeAsync(new InputFileChangeEventArgs(file)));

        Assert.Contains($"al massimo {CaricaFile.MassimoFile} file", dialogo.Find(".avviso-errore").TextContent);
    }

    [Fact]
    public async Task HoPagato_ConfermaAspettaCheLaRicevutaSiaCaricata()
    {
        var bolletta = await test.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = 80m, Scadenza = DbDiTest.Oggi });
        bolletta = await test.Bollette().GetAsync(bolletta.Id);

        var chiuso = false;
        var dialogo = ctx.Render<DialogoPagamento>(p => p
            .Add(d => d.Bolletta, bolletta!)
            .Add(d => d.OnChiuso, (bool _) => chiuso = true));
        dialogo.FindAll(".metodo")[0].Click();

        var via = new TaskCompletionSource();
        var caricamento = ScegliFile(dialogo, new FileDiProva("ricevuta.pdf", new byte[1000], via.Task));

        Assert.True(dialogo.Find(".btn-pagato").HasAttribute("disabled"));

        via.SetResult();
        await caricamento;
        dialogo.WaitForAssertion(() => Assert.False(dialogo.Find(".btn-pagato").HasAttribute("disabled")));
        dialogo.Find(".btn-pagato").Click();

        dialogo.WaitForAssertion(() => Assert.True(chiuso));
        var pagata = await test.Bollette().GetAsync(bolletta!.Id);
        Assert.True(pagata!.Pagata);
        Assert.Single(pagata.Allegati);
    }

    private static void CompilaLuce(IRenderedComponent<DialogoBolletta> dialogo, string importo)
    {
        dialogo.WaitForElement(".tessera");
        dialogo.FindAll(".tessera").First(t => t.TextContent.Contains("Luce")).Click();
        dialogo.Find("#importo").Change(importo);
    }

    /// <summary>
    /// Sceglie i file come farebbe papà; il task finisce quando sono stati letti.
    /// </summary>
    private static Task ScegliFile(IRenderedComponent<Microsoft.AspNetCore.Components.IComponent> componente, params IBrowserFile[] file) =>
        componente.InvokeAsync(() => componente.FindComponent<InputFile>().Instance.OnChange
            .InvokeAsync(new InputFileChangeEventArgs(file)));
}
