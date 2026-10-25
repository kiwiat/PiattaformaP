using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PiattaformaP.Dati;
using PiattaformaP.Servizi;

namespace PiattaformaP.Tests.Supporto;

/// <summary>
/// Database SQLite vero, su file in una cartella temporanea (serve anche ai test dei backup),
/// con le migration applicate e un orologio finto fermo al 25 ottobre 2026.
/// </summary>
public sealed class DbDiTest : IDbContextFactory<AppDbContext>, IDisposable
{
    public static readonly DateOnly Oggi = new(2026, 10, 25);

    public DbDiTest()
    {
        Cartelle = new CartelleDati(Path.Combine(Path.GetTempPath(), "bollette-test-" + Guid.NewGuid().ToString("N")));
        Cartelle.Crea();

        Tempo = new FakeTimeProvider(new DateTimeOffset(Oggi.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero));
        Tempo.SetLocalTimeZone(TimeZoneInfo.Utc);

        using var db = CreateDbContext();
        db.Database.Migrate();
    }

    public CartelleDati Cartelle { get; }

    public FakeTimeProvider Tempo { get; }

    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(Cartelle.ConnectionString).Options);

    public void VaiA(DateOnly data) =>
        Tempo.SetUtcNow(new DateTimeOffset(data.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero));

    public GeneratoreBollette Generatore() => new(this, Tempo);

    public AllegatiService Allegati() => new(this, Cartelle, Tempo, NullLogger<AllegatiService>.Instance);

    public BolletteService Bollette() => new(this, Allegati(), Tempo);

    public BolletteFisseService Fisse() => new(this, Generatore(), Tempo);

    public RiepilogoService Riepilogo() => new(this, Tempo);

    public ImpostazioniService Impostazioni() => new(Cartelle, NullLogger<ImpostazioniService>.Instance);

    public BackupService Backup() => new(Cartelle, this, Impostazioni(), Tempo, NullLogger<BackupService>.Instance);

    /// <summary>
    /// Recupero che cerca le copie solo nelle cartelle indicate (niente Google Drive vero né chiavette).
    /// </summary>
    public RecuperoService Recupero(params CartellaCopie[] cartelle) =>
        new(Cartelle, this, Impostazioni(), Backup(), NullLogger<RecuperoService>.Instance, () => cartelle);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        try
        {
            Directory.Delete(Cartelle.Radice, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
