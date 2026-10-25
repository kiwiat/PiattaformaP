using PiattaformaP.Dominio;
using PiattaformaP.Servizi;
using PiattaformaP.Tests.Supporto;

namespace PiattaformaP.Tests;

/// <summary>
/// La catastrofe simulata: il PC di papà si rompe, sul PC nuovo si reinstallano
/// Google Drive e l'app, e le bollette devono tornare tutte.
/// </summary>
public class RecuperoTests : IDisposable
{
    private readonly DbDiTest vecchioPc = new();
    private readonly DbDiTest nuovoPc = new();
    private readonly string googleDrive;

    public RecuperoTests()
    {
        // Il "cloud" è una cartella fuori da tutti e due i PC.
        googleDrive = Path.Combine(Path.GetTempPath(), "bollette-drive-" + Guid.NewGuid().ToString("N"), "Backup bollette");
    }

    public void Dispose()
    {
        vecchioPc.Dispose();
        nuovoPc.Dispose();

        try
        {
            Directory.Delete(Path.GetDirectoryName(googleDrive)!, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private CartellaCopie Drive => new(googleDrive, "Google Drive", true);

    private static async Task<Bolletta> BollettaAsync(DbDiTest pc, decimal importo) =>
        await pc.Bollette().CreaAsync(new Bolletta { CategoriaId = 1, Importo = importo, Scadenza = DbDiTest.Oggi });

    /// <summary>
    /// Il vecchio PC ha 3 bollette (una pagata, una con allegato) e fa la copia su Google Drive.
    /// </summary>
    private async Task VecchioPcConCopiaSuDriveAsync()
    {
        var pagata = await BollettaAsync(vecchioPc, 80m);
        await vecchioPc.Bollette().PagaAsync(pagata.Id, 82.50m, DbDiTest.Oggi, MetodoPagamento.PagoPA);
        var conAllegato = await BollettaAsync(vecchioPc, 60m);
        await vecchioPc.Allegati().SalvaAsync(conAllegato.Id, new FileScelto("bolletta.pdf", "application/pdf", [1, 2, 3, 4]));
        await BollettaAsync(vecchioPc, 40m);

        vecchioPc.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = googleDrive);
        Assert.NotNull(await vecchioPc.Backup().CopiaAutomaticaAsync());
    }

    [Fact]
    public async Task Catastrofe_IlPcNuovoRecuperaTuttoDaGoogleDrive()
    {
        await VecchioPcConCopiaSuDriveAsync();

        // PC nuovo: app appena installata, nessuna impostazione.
        var recupero = nuovoPc.Recupero(Drive);
        Assert.True(await recupero.DaProporreAsync());

        var copia = await recupero.MiglioreAsync();
        Assert.NotNull(copia);
        Assert.Equal(3, copia.Bollette);
        Assert.Equal("Google Drive", copia.Origine);

        await recupero.RecuperaAsync(copia);

        var bollette = await nuovoPc.Bollette().CercaAsync(new FiltroBollette());
        Assert.Equal(3, bollette.Count);
        Assert.Equal(82.50m, bollette.Single(b => b.Pagata).Importo);

        var allegato = Assert.Single(bollette.SelectMany(b => b.Allegati));
        Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(nuovoPc.Allegati().Percorso(allegato)));

        // Fatto il recupero, la Home non lo propone più e la copia automatica riparte sullo stesso Drive.
        Assert.False(await recupero.DaProporreAsync());
        Assert.Equal(googleDrive, nuovoPc.Impostazioni().Leggi().CartellaCopiaAutomatica);
    }

    [Fact]
    public async Task PcNuovoVuoto_NonScriveCopieVuoteSuDrive()
    {
        await VecchioPcConCopiaSuDriveAsync();
        nuovoPc.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = googleDrive);

        Assert.Null(await nuovoPc.Backup().CopiaAutomaticaAsync());
        Assert.Single(Directory.GetFiles(googleDrive, "*.zip"));
    }

    [Fact]
    public async Task LaPuliziaNonCancellaMaiLaCopiaConPiuBollette()
    {
        await VecchioPcConCopiaSuDriveAsync();
        var copiaBuona = Assert.Single(Directory.GetFiles(googleDrive, "*.zip"));

        // Sul PC nuovo papà ignora il recupero, inserisce una bolletta e usa l'app per settimane.
        nuovoPc.Impostazioni().Modifica(i => i.CartellaCopiaAutomatica = googleDrive);
        await BollettaAsync(nuovoPc, 10m);

        for (var giorno = 0; giorno < 20; giorno++)
        {
            nuovoPc.Tempo.Advance(TimeSpan.FromDays(1));
            await nuovoPc.Backup().CopiaAutomaticaAsync();
        }

        Assert.True(File.Exists(copiaBuona));
        Assert.Equal(BackupService.CopieAutomaticheDaTenere + 1, Directory.GetFiles(googleDrive, "*.zip").Length);
    }

    [Fact]
    public async Task InizioDaZero_NonLoPropone()
    {
        var recupero = nuovoPc.Recupero(Drive);
        Assert.True(await recupero.DaProporreAsync());

        recupero.InizioDaZero();

        Assert.False(await recupero.DaProporreAsync());
    }

    [Fact]
    public async Task SenzaCopie_NonTrovaNiente()
    {
        Assert.Null(await nuovoPc.Recupero(Drive).MiglioreAsync());
    }

    [Fact]
    public async Task UnoZipRovinatoVieneIgnorato()
    {
        Directory.CreateDirectory(googleDrive);
        await File.WriteAllTextAsync(Path.Combine(googleDrive, "bollette_completo_2026-10-24_100000.zip"), "non sono uno zip");

        Assert.Empty(await nuovoPc.Recupero(Drive).CercaAsync());
    }

    [Fact]
    public async Task Recupero_SalvaPrimaLeBolletteDiAdesso()
    {
        await VecchioPcConCopiaSuDriveAsync();
        await BollettaAsync(nuovoPc, 5m);
        var recupero = nuovoPc.Recupero(Drive);

        await recupero.RecuperaAsync((await recupero.MiglioreAsync())!);

        var backup = Assert.Single(nuovoPc.Backup().Elenco(), b => b.Nome.Contains("prima-del-recupero"));
        Assert.Equal(1, BackupService.ContaBollette(Path.Combine(nuovoPc.Cartelle.Backup, backup.Nome)));
    }

    [Fact]
    public async Task StatoCopie_DistingueCloudEChiavetta()
    {
        await VecchioPcConCopiaSuDriveAsync();

        var stato = vecchioPc.Backup().Stato();

        Assert.Equal(googleDrive, stato.CartellaCloud);
        Assert.NotNull(stato.UltimaCloud);
        Assert.Null(stato.UltimaChiavetta);
    }
}
