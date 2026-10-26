using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dominio;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class GeneratoreBolletteTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private async Task<BollettaFissa> AggiungiFissaAsync(BollettaFissa fissa)
    {
        await using var db = test.CreateDbContext();
        fissa.CategoriaId = fissa.CategoriaId == 0 ? 1 : fissa.CategoriaId;
        db.BolletteFisse.Add(fissa);
        await db.SaveChangesAsync();
        return fissa;
    }

    private async Task<List<Bolletta>> BolletteAsync()
    {
        await using var db = test.CreateDbContext();
        return await db.Bollette.OrderBy(b => b.Scadenza).ToListAsync();
    }

    [Fact]
    public async Task CreaLaBollettaSoloQuandoMancanoMenoDi30Giorni()
    {
        await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 80m,
            Frequenza = Frequenza.Bimestrale,
            PrimaScadenza = DbDiTest.Oggi.AddDays(31)
        });

        var esito = await test.Generatore().GeneraAsync();
        Assert.Equal(0, esito.Create);

        test.VaiA(DbDiTest.Oggi.AddDays(1));
        esito = await test.Generatore().GeneraAsync();

        Assert.Equal(1, esito.Create);
        var bolletta = Assert.Single(await BolletteAsync());
        Assert.Equal(80m, bolletta.Importo);
        Assert.True(bolletta.ImportoStimato);
        Assert.False(bolletta.Pagata);
        Assert.Equal(1, bolletta.Occorrenza);
    }

    [Fact]
    public async Task NonCreaDoppioniSeGiraPiuVolte()
    {
        await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 30m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = DbDiTest.Oggi.AddDays(5)
        });

        await test.Generatore().GeneraAsync();
        await test.Generatore().GeneraAsync();
        await test.Generatore().GeneraAsync();

        Assert.Single(await BolletteAsync());
    }

    [Fact]
    public async Task RecuperaLeScadenzeQuandoIlPcEraSpento()
    {
        await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 30m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = new DateOnly(2026, 6, 10)
        });

        await test.Generatore().GeneraAsync();

        // giugno, luglio, agosto, settembre, ottobre, e novembre (entro 30 giorni)
        var bollette = await BolletteAsync();
        Assert.Equal(6, bollette.Count);
        Assert.Equal(new DateOnly(2026, 11, 10), bollette[^1].Scadenza);
    }

    [Fact]
    public async Task UnaBollettaEliminataNonVieneRicreata()
    {
        await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 30m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = DbDiTest.Oggi.AddDays(5)
        });

        await test.Generatore().GeneraAsync();
        var bolletta = Assert.Single(await BolletteAsync());

        await test.Bollette().EliminaAsync(bolletta.Id);
        await test.Generatore().GeneraAsync();

        Assert.Empty(await BolletteAsync());
    }

    [Fact]
    public async Task LeRateRiportanoIlNumeroEPoiSiFermano()
    {
        var fissa = await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 50m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = new DateOnly(2026, 9, 1),
            NumeroScadenze = 2
        });

        await test.Generatore().GeneraAsync();

        var bollette = await BolletteAsync();
        Assert.Equal(["Rata 1 di 2", "Rata 2 di 2"], bollette.Select(b => b.Periodo));

        await using var db = test.CreateDbContext();
        Assert.False((await db.BolletteFisse.FindAsync(fissa.Id))!.Attiva);
    }

    [Fact]
    public async Task LaDomiciliataVienePagataAllaScadenza()
    {
        await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 29.90m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = DbDiTest.Oggi.AddDays(3),
            Domiciliata = true
        });

        await test.Generatore().GeneraAsync();
        var bolletta = Assert.Single(await BolletteAsync());
        Assert.False(bolletta.Pagata);
        Assert.Equal(MetodoPagamento.Domiciliazione, bolletta.Metodo);

        test.VaiA(DbDiTest.Oggi.AddDays(3));
        var esito = await test.Generatore().GeneraAsync();

        Assert.Equal(1, esito.PagateInAutomatico);
        bolletta = (await BolletteAsync())[0];
        Assert.Equal(DbDiTest.Oggi.AddDays(3), bolletta.DataPagamento);
        Assert.True(bolletta.ImportoStimato);
    }

    [Fact]
    public async Task LaDomiciliataGiaScadutaVienePagataSubito()
    {
        await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 29.90m,
            Frequenza = Frequenza.Mensile,
            PrimaScadenza = DbDiTest.Oggi.AddDays(-2),
            Domiciliata = true
        });

        await test.Generatore().GeneraAsync();

        var bollette = await BolletteAsync();
        Assert.True(bollette[0].Pagata);
        Assert.False(bollette[1].Pagata);
    }

    [Fact]
    public async Task UnaDomiciliataRimessaDaPagareNonVieneRipagata()
    {
        await AggiungiFissaAsync(new BollettaFissa
        {
            ImportoStimato = 29.90m,
            Frequenza = Frequenza.Annuale,
            PrimaScadenza = DbDiTest.Oggi.AddDays(-2),
            Domiciliata = true
        });

        await test.Generatore().GeneraAsync();
        var bolletta = Assert.Single(await BolletteAsync());
        Assert.True(bolletta.Pagata);

        await test.Bollette().AnnullaPagamentoAsync(bolletta.Id);
        await test.Generatore().GeneraAsync();

        Assert.False(Assert.Single(await BolletteAsync()).Pagata);
    }

    [Fact]
    public async Task DueGenerazioniInsiemeNonVannoInErrore()
    {
        // Il giro orario e il salvataggio di una bolletta fissa usano lo stesso generatore.
        for (var i = 0; i < 20; i++)
            await AggiungiFissaAsync(new BollettaFissa
            {
                ImportoStimato = 10m,
                Frequenza = Frequenza.Mensile,
                PrimaScadenza = DbDiTest.Oggi.AddDays(-25)
            });

        var generatore = test.Generatore();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => generatore.GeneraAsync())));

        Assert.Equal(40, (await BolletteAsync()).Count);
    }
}
