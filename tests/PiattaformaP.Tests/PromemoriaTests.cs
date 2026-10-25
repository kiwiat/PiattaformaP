using System.Xml.Linq;
using PiattaformaP.Desktop;
using PiattaformaP.Dominio;
using PiattaformaP.Servizi;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class PromemoriaTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private PromemoriaService Promemoria() => new(test, test.Impostazioni(), test.Tempo);

    private Task<Bolletta> BollettaAsync(int giorni, string fornitore = "Enel", decimal importo = 92.37m) =>
        test.Bollette().CreaAsync(new Bolletta
        {
            CategoriaId = 1,
            Fornitore = fornitore,
            Importo = importo,
            Scadenza = DbDiTest.Oggi.AddDays(giorni)
        });

    [Fact]
    public async Task AvvisaIlGiornoPrimaEIlGiornoStesso()
    {
        await BollettaAsync(1, "Enel");
        await BollettaAsync(0, "Acea");

        var p = await Promemoria().CalcolaAsync();

        Assert.NotNull(p);
        Assert.Equal(2, p.Bollette);
        Assert.Equal("2 bollette da pagare", p.Titolo);
        Assert.Equal(["💡 Acea scade oggi: 92,37 €", "💡 Enel scade domani: 92,37 €"], p.Righe);
    }

    [Fact]
    public async Task NonAvvisaPerDopodomani()
    {
        await BollettaAsync(2);

        Assert.Null(await Promemoria().CalcolaAsync());
    }

    [Fact]
    public async Task LeScaduteVengonoPrimaENelTitolo()
    {
        await BollettaAsync(1, "Enel");
        await BollettaAsync(-3, "Condominio", 95m);

        var p = await Promemoria().CalcolaAsync();

        Assert.Equal("C'è una bolletta scaduta", p!.Titolo);
        Assert.Equal("💡 Condominio è scaduta da 3 giorni: 95,00 €", p.Righe[0]);
    }

    [Fact]
    public async Task NonAvvisaPerPagateEDomiciliate()
    {
        var pagata = await BollettaAsync(0);
        await test.Bollette().PagaAsync(pagata.Id, 92.37m, DbDiTest.Oggi, MetodoPagamento.Contanti);

        await using (var db = test.CreateDbContext())
        {
            db.Bollette.Add(new Bolletta
            {
                CategoriaId = 4, Fornitore = "TIM", Importo = 29.90m, Scadenza = DbDiTest.Oggi,
                Metodo = MetodoPagamento.Domiciliazione
            });
            await db.SaveChangesAsync();
        }

        Assert.Null(await Promemoria().CalcolaAsync());
    }

    [Fact]
    public async Task ConTanteBolletteNeMostraTreEPoiIlResto()
    {
        for (var i = 0; i < 5; i++)
            await BollettaAsync(0, $"Fornitore {i}");

        var p = await Promemoria().CalcolaAsync();

        Assert.Equal(4, p!.Righe.Count);
        Assert.Equal("e altre 2", p.Righe[^1]);
    }

    [Fact]
    public void UnaSolaNotificaAlGiorno()
    {
        var promemoria = Promemoria();
        Assert.False(promemoria.GiaAvvisatoOggi());

        promemoria.SegnaAvvisato();
        Assert.True(promemoria.GiaAvvisatoOggi());

        test.Tempo.Advance(TimeSpan.FromDays(1));
        Assert.False(Promemoria().GiaAvvisatoOggi());
    }

    [Fact]
    public void Notifica_XmlValidoAncheConCaratteriSpeciali()
    {
        var p = new Promemoria("Bollette & <tasse>", ["💡 L'Enel scade oggi: 92,37 €", "🔥 Gas \"casa\" scade domani", "🗑️ TARI", "e altre 2"], 5);

        var xml = XDocument.Parse(Notifiche.XmlNotifica(p));

        var testi = xml.Descendants("text").Select(t => t.Value).ToList();
        Assert.Equal(3, testi.Count); // Windows ne mostra al massimo tre
        Assert.Equal("Bollette & <tasse>", testi[0]);
        Assert.Contains("e altre 2", testi[2]);
        Assert.Equal("bollette:apri", xml.Root!.Attribute("launch")!.Value);
    }

    [Fact]
    public void Notifica_GliApostrofiNonRomponoLoScript()
    {
        var p = new Promemoria("Prova", ["L'Enel scade oggi"], 1);

        var script = Notifiche.ScriptPowerShell(p);

        // Nell'XML l'apostrofo diventa &apos;: la stringa PowerShell tra apici resta chiusa.
        Assert.Contains("L&apos;Enel", script);
        var xml = script.Split("LoadXml('")[1].Split("')")[0];
        Assert.DoesNotContain("'", xml.Replace("''", ""));
        Assert.Contains($"CreateToastNotifier('{Notifiche.IdApp}')", script);
    }

    [Fact]
    public void AttivitaPianificata_OgniMattinaEAllAccensione()
    {
        var xml = XDocument.Parse(AttivitaPianificata.Xml(@"C:\Bollette & co\Bollette.exe", new TimeOnly(7, 30)));
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal("2026-01-01T07:30:00", xml.Descendants(ns + "StartBoundary").Single().Value);
        Assert.Single(xml.Descendants(ns + "LogonTrigger"));
        Assert.Equal("true", xml.Descendants(ns + "StartWhenAvailable").Single().Value);
        Assert.Equal(@"C:\Bollette & co\Bollette.exe", xml.Descendants(ns + "Command").Single().Value);
        Assert.Equal("--promemoria", xml.Descendants(ns + "Arguments").Single().Value);
    }
}
