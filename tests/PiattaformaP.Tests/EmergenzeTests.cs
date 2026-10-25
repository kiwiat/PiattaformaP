using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Time.Testing;
using PiattaformaP.Dominio;
using PiattaformaP.Servizi;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

/// <summary>
/// Gli scenari di emergenza: database rovinato, aggiornamento, Google Drive scollegato, data del PC sbagliata.
/// </summary>
public class EmergenzeTests : IDisposable
{
    private readonly DbDiTest test = new();

    public void Dispose() => test.Dispose();

    private Task<Bolletta> BollettaAsync(decimal importo) =>
        test.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = importo, Scadenza = DbDiTest.Oggi });

    [Fact]
    public async Task DatabaseRovinato_TornaDaSoloAllUltimoBackupBuono()
    {
        await BollettaAsync(10m);
        test.Backup().Esegui();
        await BollettaAsync(20m);

        test.RovinaDatabase();
        Assert.False(BackupService.DatabaseIntegro(test.Cartelle.Database));

        test.Tempo.Advance(TimeSpan.FromMinutes(5));
        await test.Preparazione().PreparaAsync();

        Assert.True(BackupService.DatabaseIntegro(test.Cartelle.Database));
        Assert.Equal(10m, Assert.Single(await test.Bollette().DaPagareAsync()).Importo);
        Assert.Contains("si era rovinato", test.Impostazioni().Leggi().AvvisoDatabase);
        Assert.Single(Directory.GetFiles(test.Cartelle.Radice, "bollette_rovinato_*.db"));
    }

    [Fact]
    public async Task DatabaseRovinato_SenzaBackupBuoniProponeIlRecupero()
    {
        await BollettaAsync(10m);
        test.Impostazioni().Modifica(i => i.SceltaRecuperoFatta = true);
        test.RovinaDatabase();

        await test.Preparazione().PreparaAsync();

        Assert.True(await test.Recupero().DaProporreAsync());
        Assert.Contains("Google Drive", test.Impostazioni().Leggi().AvvisoDatabase);
    }

    [Fact]
    public async Task DatabaseRovinato_NonFinisceMaiNelCloud()
    {
        await BollettaAsync(10m);
        var cloud = Path.Combine(test.Cartelle.Radice, "Drive");
        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = cloud);
        await test.Backup().CopiaAutomaticaAsync();
        var buona = Assert.Single(Directory.GetFiles(cloud));

        test.RovinaDatabase();
        test.Tempo.Advance(TimeSpan.FromDays(1));

        await Assert.ThrowsAnyAsync<Exception>(() => test.Backup().CopiaAutomaticaAsync());
        Assert.Equal(buona, Assert.Single(Directory.GetFiles(cloud)));
        Assert.NotNull(test.Impostazioni().Leggi().CopiaCloudInErroreDa);
    }

    [Fact]
    public async Task Aggiornamento_FaSempreUnBackupPrimaDelleMigration()
    {
        // Un database fermo alla prima versione, con il backup di oggi già fatto.
        using var vecchio = new DbDiTest(migra: false);
        await using (var db = vecchio.CreateDbContext())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261025154038_Iniziale");
        }

        vecchio.Backup().BackupAvvio();
        vecchio.Tempo.Advance(TimeSpan.FromHours(4));

        await vecchio.Preparazione().PreparaAsync();

        Assert.Contains(vecchio.Backup().Elenco(), b => b.Nome.Contains("prima-aggiornamento"));
        await using var aggiornato = vecchio.CreateDbContext();
        Assert.Empty(await aggiornato.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task SenzaAggiornamenti_NessunBackupInPiu()
    {
        await test.Preparazione().PreparaAsync();

        Assert.DoesNotContain(test.Backup().Elenco(), b => b.Nome.Contains("prima-aggiornamento"));
    }

    [Fact]
    public async Task GoogleDriveScollegato_ContaIGiorniEPoiSiAzzera()
    {
        await BollettaAsync(10m);

        // Una "cartella" dentro un file: come G:\ che non esiste più.
        var finto = Path.Combine(test.Cartelle.Radice, "non-una-cartella");
        await File.WriteAllTextAsync(finto, "");
        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = Path.Combine(finto, "Backup bollette"));

        await Assert.ThrowsAnyAsync<IOException>(() => test.Backup().CopiaAutomaticaAsync());
        Assert.Equal(0, test.Backup().GiorniCopiaCloudInErrore());

        test.Tempo.Advance(TimeSpan.FromDays(4));
        await Assert.ThrowsAnyAsync<IOException>(() => test.Backup().CopiaAutomaticaAsync());
        Assert.Equal(4, test.Backup().GiorniCopiaCloudInErrore());

        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = Path.Combine(test.Cartelle.Radice, "Drive"));
        await test.Backup().CopiaAutomaticaAsync();
        Assert.Null(test.Backup().GiorniCopiaCloudInErrore());
    }

    [Fact]
    public void OrologioIndietro_ESospetto()
    {
        test.Backup().RegistraDataVista();
        Assert.False(test.Backup().OrologioSospetto());

        // Batteria della scheda madre scarica: il PC riparte anni indietro.
        Assert.True(test.Backup(Nel2009()).OrologioSospetto());

        // Data corretta: tutto torna normale.
        test.Tempo.Advance(TimeSpan.FromHours(2));
        Assert.False(test.Backup().OrologioSospetto());
    }

    [Fact]
    public async Task OrologioIndietro_NonCancellaLeCopieBuone()
    {
        await BollettaAsync(10m);
        var cloud = Path.Combine(test.Cartelle.Radice, "Drive");
        test.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = cloud);

        for (var giorno = 0; giorno < BackupService.CopieAutomaticheDaTenere; giorno++)
        {
            test.Backup().RegistraDataVista();
            await test.Backup().CopiaAutomaticaAsync(forza: true);
            test.Tempo.Advance(TimeSpan.FromDays(1));
        }

        test.Backup().RegistraDataVista();
        await test.Backup(Nel2009()).CopiaAutomaticaAsync(forza: true);

        Assert.Equal(BackupService.CopieAutomaticheDaTenere + 1, Directory.GetFiles(cloud).Length);
    }

    private static FakeTimeProvider Nel2009()
    {
        var orologio = new FakeTimeProvider(new DateTimeOffset(2009, 1, 1, 10, 0, 0, TimeSpan.Zero));
        orologio.SetLocalTimeZone(TimeZoneInfo.Utc);
        return orologio;
    }
}
