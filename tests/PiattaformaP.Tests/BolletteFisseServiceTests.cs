using PiattaformaP.Dominio;
using PiattaformaP.Servizi;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class BolletteFisseServiceTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private Task<BollettaFissa> CreaAsync(decimal importo = 80m, int giorni = 10) =>
        test.Fisse().CreaAsync(new BollettaFissa
        {
            CategoriaId = 1,
            ImportoStimato = importo,
            Frequenza = Frequenza.Bimestrale,
            PrimaScadenza = DbDiTest.Oggi.AddDays(giorni)
        });

    [Fact]
    public async Task Crea_LaBollettaVicinaCompareSubito()
    {
        await CreaAsync();

        var daPagare = Assert.Single(await test.Bollette().DaPagareAsync());
        Assert.Equal(DbDiTest.Oggi.AddDays(10), daPagare.Scadenza);
    }

    [Fact]
    public async Task Crea_NonAccettaUnaPrimaScadenzaLontanaNelPassato()
    {
        await Assert.ThrowsAsync<ErroreValidazione>(() => CreaAsync(giorni: -60));
    }

    [Fact]
    public async Task Modifica_AggiornaLeBolletteNonAncoraControllate()
    {
        var fissa = await CreaAsync(80m);

        fissa.ImportoStimato = 95m;
        await test.Fisse().ModificaAsync(fissa);

        Assert.Equal(95m, Assert.Single(await test.Bollette().DaPagareAsync()).Importo);
    }

    [Fact]
    public async Task Modifica_CambiandoLeRateSiAggiornaLaScrittaDellaRata()
    {
        var fissa = await test.Fisse().CreaAsync(new BollettaFissa
        {
            CategoriaId = 1,
            ImportoStimato = 50m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = DbDiTest.Oggi.AddDays(-20),
            NumeroScadenze = 3
        });
        var bollette = (await test.Bollette().DaPagareAsync()).OrderBy(b => b.Scadenza).ToList();
        Assert.Equal(["Rata 1 di 3", "Rata 2 di 3"], bollette.Select(b => b.Periodo));

        // La prima è pagata, sulla seconda papà ha scritto il periodo a mano.
        await test.Bollette().PagaAsync(bollette[0].Id, 50m, DbDiTest.Oggi, MetodoPagamento.Bonifico);
        bollette[1].Periodo = "Ottobre";
        await test.Bollette().ModificaAsync(bollette[1]);

        fissa.NumeroScadenze = 5;
        await test.Fisse().ModificaAsync(fissa);

        Assert.Equal("Rata 1 di 5", (await test.Bollette().GetAsync(bollette[0].Id))!.Periodo);
        Assert.Equal("Ottobre", (await test.Bollette().GetAsync(bollette[1].Id))!.Periodo);
    }

    [Fact]
    public async Task Modifica_TogliendoLAddebitoInBancaNessunaBollettaSiPagaDaSola()
    {
        var fissa = await test.Fisse().CreaAsync(new BollettaFissa
        {
            CategoriaId = 1,
            ImportoStimato = 80m,
            Frequenza = Frequenza.Bimestrale,
            PrimaScadenza = DbDiTest.Oggi.AddDays(10),
            Domiciliata = true
        });

        // Papà corregge l'importo: la bolletta è controllata ma ancora "la paga la banca".
        var bolletta = Assert.Single(await test.Bollette().DaPagareAsync());
        bolletta.Importo = 83.40m;
        await test.Bollette().ModificaAsync(bolletta);

        fissa.Domiciliata = false;
        await test.Fisse().ModificaAsync(fissa);

        test.VaiA(DbDiTest.Oggi.AddDays(15));
        await test.Generatore().GeneraAsync();

        var dopo = (await test.Bollette().GetAsync(bolletta.Id))!;
        Assert.False(dopo.Pagata);
        Assert.Null(dopo.Metodo);
        Assert.Equal(83.40m, dopo.Importo);
    }

    [Fact]
    public async Task Modifica_MettendoLAddebitoInBancaAncheLaBollettaControllataSiPagaDaSola()
    {
        var fissa = await CreaAsync(80m);
        var bolletta = Assert.Single(await test.Bollette().DaPagareAsync());
        bolletta.Importo = 83.40m;
        await test.Bollette().ModificaAsync(bolletta);

        fissa.Domiciliata = true;
        await test.Fisse().ModificaAsync(fissa);

        test.VaiA(DbDiTest.Oggi.AddDays(15));
        await test.Generatore().GeneraAsync();

        var dopo = (await test.Bollette().GetAsync(bolletta.Id))!;
        Assert.True(dopo.Pagata);
        Assert.Equal(83.40m, dopo.Importo);
    }

    [Fact]
    public async Task Elimina_TieneLePagateETogliLeNonToccate()
    {
        var fissa = await test.Fisse().CreaAsync(new BollettaFissa
        {
            CategoriaId = 1,
            ImportoStimato = 30m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = DbDiTest.Oggi.AddDays(-20)
        });

        var bollette = await test.Bollette().DaPagareAsync();
        Assert.Equal(2, bollette.Count);
        await test.Bollette().PagaAsync(bollette[0].Id, 31m, DbDiTest.Oggi, MetodoPagamento.Carta);

        await test.Fisse().EliminaAsync(fissa.Id);

        Assert.Empty(await test.Bollette().DaPagareAsync());
        var rimasta = Assert.Single(await test.Bollette().CercaAsync(new FiltroBollette()));
        Assert.Null(rimasta.BollettaFissaId);
    }

    [Fact]
    public async Task Elenco_MostraComeProssimaLaBollettaGiaCreataDaPagare()
    {
        await CreaAsync(giorni: 10);

        var voce = Assert.Single(await test.Fisse().ElencoAsync());

        Assert.Equal(DbDiTest.Oggi.AddDays(10), voce.Prossima);
    }
}
