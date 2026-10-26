using PiattaformaP.Dominio;
using PiattaformaP.Servizi;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class BolletteServiceTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private Task<Bolletta> CreaAsync(int categoria, decimal importo, DateOnly scadenza, string? fornitore = null) =>
        test.Bollette().CreaAsync(new Bolletta
        {
            CategoriaId = categoria,
            Importo = importo,
            Scadenza = scadenza,
            Fornitore = fornitore
        });

    [Fact]
    public async Task HoPagato_RegistraPagamentoEImportoVero()
    {
        var bolletta = await CreaAsync(1, 80m, DbDiTest.Oggi.AddDays(5));

        await test.Bollette().PagaAsync(bolletta.Id, 83.45m, DbDiTest.Oggi, MetodoPagamento.BollettinoPostale);

        var pagata = await test.Bollette().GetAsync(bolletta.Id);
        Assert.True(pagata!.Pagata);
        Assert.Equal(83.45m, pagata.Importo);
        Assert.Equal(MetodoPagamento.BollettinoPostale, pagata.Metodo);
        Assert.Empty(await test.Bollette().DaPagareAsync());
        Assert.Single(await test.Bollette().PagateDiRecenteAsync());
    }

    [Fact]
    public async Task HoPagato_NonAccettaDateFuture()
    {
        var bolletta = await CreaAsync(1, 80m, DbDiTest.Oggi.AddDays(5));

        await Assert.ThrowsAsync<ErroreValidazione>(() =>
            test.Bollette().PagaAsync(bolletta.Id, 80m, DbDiTest.Oggi.AddDays(1), MetodoPagamento.Contanti));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1_000_000)]
    public async Task Crea_RifiutaImportiSbagliati(decimal importo)
    {
        await Assert.ThrowsAsync<ErroreValidazione>(() => CreaAsync(1, importo, DbDiTest.Oggi));
    }

    [Fact]
    public async Task Crea_RifiutaCategoriaInesistente()
    {
        await Assert.ThrowsAsync<ErroreValidazione>(() => CreaAsync(999, 10m, DbDiTest.Oggi));
    }

    [Theory]
    [InlineData(1990, 1, 1)]
    [InlineData(1999, 6, 15)]
    [InlineData(2100, 12, 31)]
    public async Task Crea_AccettaScadenzeDal1990Al2100(int anno, int mese, int giorno)
    {
        var bolletta = await CreaAsync(1, 43.90m, new DateOnly(anno, mese, giorno));

        Assert.Equal(new DateOnly(anno, mese, giorno), (await test.Bollette().GetAsync(bolletta.Id))!.Scadenza);
    }

    [Theory]
    [InlineData(26, 10, 1)]
    [InlineData(1989, 12, 31)]
    [InlineData(2101, 1, 1)]
    public async Task Crea_RifiutaScadenzeFuoriLimite(int anno, int mese, int giorno)
    {
        await Assert.ThrowsAsync<ErroreValidazione>(() => CreaAsync(1, 10m, new DateOnly(anno, mese, giorno)));
    }

    [Fact]
    public async Task GliImportiRestanoEsattiAlCentesimo()
    {
        var bolletta = await CreaAsync(1, 0.10m + 0.20m, DbDiTest.Oggi);

        Assert.Equal(0.30m, (await test.Bollette().GetAsync(bolletta.Id))!.Importo);
    }

    [Fact]
    public async Task Cerca_FiltraPerAnnoStatoETestoSenzaAccenti()
    {
        var luce = await CreaAsync(1, 80m, new DateOnly(2026, 3, 1), "Società Elettrica");
        await CreaAsync(2, 60m, new DateOnly(2026, 4, 1), "Gas Spa");
        await CreaAsync(1, 70m, new DateOnly(2025, 3, 1), "Società Elettrica");
        await test.Bollette().PagaAsync(luce.Id, 80m, DbDiTest.Oggi, MetodoPagamento.PagoPA);

        Assert.Equal(2, (await test.Bollette().CercaAsync(new FiltroBollette(Anno: 2026))).Count);
        Assert.Single(await test.Bollette().CercaAsync(new FiltroBollette(Anno: 2026, Pagate: true)));
        Assert.Equal(2, (await test.Bollette().CercaAsync(new FiltroBollette(Testo: "societa elettrica"))).Count);
        Assert.Single(await test.Bollette().CercaAsync(new FiltroBollette(Testo: "luce", Anno: 2025)));
    }

    [Fact]
    public async Task Elimina_VaNelCestinoEPoiSiPuoRimettere()
    {
        var bolletta = await CreaAsync(1, 80m, DbDiTest.Oggi);
        var allegato = await test.Allegati().SalvaAsync(bolletta.Id, new FileScelto("bolletta.pdf", "application/pdf", [1, 2, 3]));

        await test.Bollette().EliminaAsync(bolletta.Id);

        // Sparisce dappertutto, ma il file resta (si può ancora rimettere).
        Assert.Null(await test.Bollette().GetAsync(bolletta.Id));
        Assert.Empty(await test.Bollette().DaPagareAsync());
        Assert.Empty(await test.Bollette().CercaAsync(new FiltroBollette()));
        Assert.True(File.Exists(test.Allegati().Percorso(allegato)));
        Assert.Equal(1, await test.Bollette().ContaCestinoAsync());

        await test.Bollette().RimettiAsync(bolletta.Id);

        var rimessa = await test.Bollette().GetAsync(bolletta.Id);
        Assert.NotNull(rimessa);
        Assert.Single(rimessa.Allegati);
        Assert.Equal(0, await test.Bollette().ContaCestinoAsync());
    }

    [Fact]
    public async Task Cestino_DopoTrentaGiorniVieneSvuotatoConIFile()
    {
        var bolletta = await CreaAsync(1, 80m, DbDiTest.Oggi);
        var allegato = await test.Allegati().SalvaAsync(bolletta.Id, new FileScelto("foto.jpg", "image/jpeg", [1]));
        await test.Bollette().EliminaAsync(bolletta.Id);

        test.Tempo.Advance(TimeSpan.FromDays(29));
        Assert.Equal(0, await test.Bollette().SvuotaCestinoVecchioAsync());

        test.Tempo.Advance(TimeSpan.FromDays(2));
        Assert.Equal(1, await test.Bollette().SvuotaCestinoVecchioAsync());

        Assert.Empty(await test.Bollette().CestinoAsync());
        Assert.False(File.Exists(test.Allegati().Percorso(allegato)));
    }

    [Fact]
    public async Task Cestino_EliminaPerSempre()
    {
        var bolletta = await CreaAsync(1, 80m, DbDiTest.Oggi);
        await test.Bollette().EliminaAsync(bolletta.Id);

        await test.Bollette().EliminaPerSempreAsync(bolletta.Id);

        Assert.Empty(await test.Bollette().CestinoAsync());
    }

    [Fact]
    public async Task Cestino_LeBolletteEliminateNonContanoNelRiepilogo()
    {
        var bolletta = await CreaAsync(1, 80m, DbDiTest.Oggi);
        await test.Bollette().PagaAsync(bolletta.Id, 80m, DbDiTest.Oggi, MetodoPagamento.Contanti);

        await test.Bollette().EliminaAsync(bolletta.Id);

        Assert.Equal(0m, (await test.Riepilogo().CalcolaAsync(2026)).Totale);
    }

    [Fact]
    public async Task Cestino_LaCategoriaUsataNelCestinoNonSiCancella()
    {
        var categoria = await new CategorieService(test).CreaAsync("Veterinario", "🐶");
        var bolletta = await CreaAsync(categoria.Id, 50m, DbDiTest.Oggi);
        await test.Bollette().EliminaAsync(bolletta.Id);

        await Assert.ThrowsAsync<ErroreValidazione>(() => new CategorieService(test).EliminaAsync(categoria.Id));
    }

    [Fact]
    public async Task Anni_ComprendeSempreQuelloInCorso()
    {
        await CreaAsync(1, 80m, new DateOnly(2024, 5, 1));

        Assert.Equal([2026, 2024], await test.Bollette().AnniAsync());
    }
}
