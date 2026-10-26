using System.IO.Compression;
using PiattaformaP.Dominio;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

public class BackupServiceTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private Task<Bolletta> CreaAsync(decimal importo) =>
        test.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = importo, Scadenza = DbDiTest.Oggi });

    [Fact]
    public async Task Ripristina_TornaAlloStatoDelBackup()
    {
        await CreaAsync(10m);
        var backup = test.Backup().Esegui();

        await CreaAsync(20m);
        Assert.Equal(2, (await test.Bollette().DaPagareAsync()).Count);

        await test.Backup().RipristinaAsync(backup.Nome);

        Assert.Equal(10m, Assert.Single(await test.Bollette().DaPagareAsync()).Importo);
        // Prima del ripristino viene salvato lo stato attuale.
        Assert.Contains(test.Backup().Elenco(), b => b.Nome.Contains("prima-del-ripristino"));
    }

    [Fact]
    public void BackupAvvio_UnoAlGiorno()
    {
        test.Backup().BackupAvvio();
        test.Tempo.Advance(TimeSpan.FromHours(3));
        test.Backup().BackupAvvio();

        Assert.Single(test.Backup().Elenco(), b => b.Automatico);

        test.Tempo.Advance(TimeSpan.FromDays(1));
        test.Backup().BackupAvvio();

        Assert.Equal(2, test.Backup().Elenco().Count(b => b.Automatico));
    }

    [Fact]
    public void BackupAvvio_TieneSoloGliUltimi30()
    {
        for (var i = 0; i < 35; i++)
        {
            test.Backup().BackupAvvio();
            test.Tempo.Advance(TimeSpan.FromDays(1));
        }

        var automatici = test.Backup().Elenco().Where(b => b.Automatico).ToList();
        Assert.Equal(30, automatici.Count);
        Assert.Equal(DbDiTest.Oggi.AddDays(34), DateOnly.FromDateTime(automatici[0].Data));
    }

    [Fact]
    public async Task CopiaSuUnita_ContieneDatabaseEAllegati()
    {
        var bolletta = await CreaAsync(10m);
        await test.Allegati().SalvaAsync(bolletta.Id, new PiattaformaP.Servizi.FileScelto("ricevuta.jpg", "image/jpeg", [1, 2, 3]));
        var chiavetta = Path.Combine(test.Cartelle.Radice, "chiavetta");
        Directory.CreateDirectory(chiavetta);

        var zip = await test.Backup().CopiaSuUnitaAsync(chiavetta);

        using var archivio = ZipFile.OpenRead(zip);
        Assert.Contains(archivio.Entries, e => e.FullName == "bollette.db");
        Assert.Contains(archivio.Entries, e => e.FullName.StartsWith("allegati/") && e.FullName.EndsWith(".jpg"));
    }

    [Fact]
    public async Task Ripristina_UnaCopiaRovinataNonSostituisceLeBollette()
    {
        await CreaAsync(10m);
        var rovinato = Path.Combine(test.Cartelle.Backup, "bollette_2026-10-24_090000_avvio.db");
        await File.WriteAllBytesAsync(rovinato, new byte[8192]);

        var errore = await Assert.ThrowsAsync<PiattaformaP.Servizi.ErroreValidazione>(() =>
            test.Backup().RipristinaAsync(Path.GetFileName(rovinato)));

        Assert.Contains("rovinata", errore.Message);
        Assert.Equal(10m, Assert.Single(await test.Bollette().DaPagareAsync()).Importo);
    }

    [Fact]
    public async Task Ripristina_NonEsceDallaCartellaDeiBackup()
    {
        await Assert.ThrowsAsync<PiattaformaP.Servizi.ErroreValidazione>(() =>
            test.Backup().RipristinaAsync("../bollette.db"));
    }
}

public class CopiaAutomaticaTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    [Fact]
    public async Task SenzaCartellaNonFaNiente()
    {
        Assert.Null(await test.Backup().CopiaAutomaticaAsync());
        Assert.Null(test.Backup().GiorniDallUltimaCopiaEsterna());
    }

    [Fact]
    public async Task UnaAlGiornoETieneLeUltime15()
    {
        var cloud = Path.Combine(test.Cartelle.Radice, "OneDrive", "Backup bollette");
        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = cloud);
        await test.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = 10m, Scadenza = DbDiTest.Oggi });

        Assert.NotNull(await test.Backup().CopiaAutomaticaAsync());
        Assert.Null(await test.Backup().CopiaAutomaticaAsync());
        Assert.Equal(0, test.Backup().GiorniDallUltimaCopiaEsterna());

        for (var i = 0; i < 20; i++)
        {
            test.Tempo.Advance(TimeSpan.FromDays(1));
            await test.Backup().CopiaAutomaticaAsync();
        }

        Assert.Equal(PiattaformaP.Servizi.BackupService.CopieAutomaticheDaTenere, Directory.GetFiles(cloud, "*.zip").Length);
    }

    [Fact]
    public async Task LaCopiaSuChiavettaAzzeraIlPromemoria()
    {
        var chiavetta = Path.Combine(test.Cartelle.Radice, "chiavetta");
        Directory.CreateDirectory(chiavetta);
        await test.Backup().CopiaSuUnitaAsync(chiavetta);

        test.Tempo.Advance(TimeSpan.FromDays(40));

        Assert.Equal(40, test.Backup().GiorniDallUltimaCopiaEsterna());
    }

    private async Task<string> CloudConUnaBollettaAsync()
    {
        var cloud = Path.Combine(test.Cartelle.Radice, "Drive", "Backup bollette");
        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = cloud);
        await test.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = 10m, Scadenza = DbDiTest.Oggi });
        Assert.NotNull(await test.Backup().CopiaAutomaticaAsync());
        return cloud;
    }

    [Fact]
    public async Task StessoGiorno_SenzaModificheNonRiscrive()
    {
        var cloud = await CloudConUnaBollettaAsync();
        var prima = Assert.Single(Directory.GetFiles(cloud));

        test.Tempo.Advance(TimeSpan.FromHours(3));

        Assert.Null(await test.Backup().CopiaAutomaticaAsync());
        Assert.Equal(prima, Assert.Single(Directory.GetFiles(cloud)));
    }

    [Fact]
    public async Task StessoGiorno_SeCambianoLeBolletteAggiornaLaCopiaDiOggi()
    {
        var cloud = await CloudConUnaBollettaAsync();
        var prima = Assert.Single(Directory.GetFiles(cloud));

        test.Tempo.Advance(TimeSpan.FromHours(3));
        await test.Bollette().CreaAsync(new Bolletta { CategoriaId = 2, Importo = 20m, Scadenza = DbDiTest.Oggi });
        var nuova = await test.Backup().CopiaAutomaticaAsync();

        Assert.NotNull(nuova);
        Assert.Equal(nuova, Assert.Single(Directory.GetFiles(cloud)));
        Assert.NotEqual(prima, nuova);
        Assert.Equal(2, PiattaformaP.Servizi.BackupService.ContaBolletteNelloZip(nuova));
    }

    [Fact]
    public async Task CopiaAMano_SostituisceQuellaDiOggiAncheSenzaModifiche()
    {
        var cloud = await CloudConUnaBollettaAsync();
        var prima = Assert.Single(Directory.GetFiles(cloud));

        test.Tempo.Advance(TimeSpan.FromMinutes(5));
        var nuova = await test.Backup().CopiaAutomaticaAsync(forza: true);

        Assert.NotNull(nuova);
        Assert.NotEqual(prima, nuova);
        Assert.Equal(nuova, Assert.Single(Directory.GetFiles(cloud)));
        Assert.Equal(DbDiTest.Oggi.ToDateTime(new TimeOnly(10, 5)), test.Backup().Stato().UltimaCloud);
    }

    [Fact]
    public async Task CopiaAMano_DueVolteNelloStessoSecondo()
    {
        var cloud = await CloudConUnaBollettaAsync();

        await test.Backup().CopiaAutomaticaAsync(forza: true);

        Assert.Single(Directory.GetFiles(cloud));
    }
}
