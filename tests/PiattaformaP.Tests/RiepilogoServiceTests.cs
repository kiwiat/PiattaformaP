using PiattaformaP.Dominio;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class RiepilogoServiceTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private async Task PagataAsync(int categoria, decimal importo, DateOnly pagataIl)
    {
        var bolletta = await test.Bollette().CreaAsync(new Bolletta
        {
            CategoriaId = categoria,
            Importo = importo,
            Scadenza = pagataIl
        });

        await test.Bollette().PagaAsync(bolletta.Id, importo, pagataIl, MetodoPagamento.PagoPA);
    }

    [Fact]
    public async Task ContaLaDataDiPagamentoEConfrontaConLoStessoPeriodo()
    {
        await PagataAsync(1, 100m, new DateOnly(2026, 2, 10));
        await PagataAsync(1, 50m, new DateOnly(2026, 2, 20));
        await PagataAsync(2, 200m, new DateOnly(2026, 10, 1));
        await PagataAsync(1, 80m, new DateOnly(2025, 3, 1));
        await PagataAsync(1, 300m, new DateOnly(2025, 12, 1)); // dopo il 25 ottobre: fuori dallo stesso periodo

        var r = await test.Riepilogo().CalcolaAsync(2026);

        Assert.Equal(350m, r.Totale);
        Assert.Equal(380m, r.TotaleAnnoPrima);
        Assert.Equal(80m, r.TotaleAnnoPrimaStessoPeriodo);
        Assert.Equal(150m, r.PerMese[1]);
        Assert.Equal(200m, r.PerMese[9]);
        Assert.Equal(35m, r.MediaMensile(DbDiTest.Oggi));

        Assert.Equal([2, 1], r.PerCategoria.Select(c => c.Categoria.Id));
        var luce = r.PerCategoria.Single(c => c.Categoria.Id == 1);
        Assert.Equal(150m, luce.Totale);
        Assert.Equal(380m, luce.TotaleAnnoPrima);
        Assert.Equal(2, luce.Numero);
    }

    [Fact]
    public async Task LeBolletteDaPagareNonContano()
    {
        await test.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = 99m, Scadenza = DbDiTest.Oggi });

        var r = await test.Riepilogo().CalcolaAsync(2026);

        Assert.Equal(0m, r.Totale);
        Assert.Empty(r.PerCategoria);
    }
}
