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
