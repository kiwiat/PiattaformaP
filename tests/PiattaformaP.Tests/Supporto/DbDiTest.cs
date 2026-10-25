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

    public DbDiTest(bool migra = true)
    {
        Cartelle = new CartelleDati(Path.Combine(Path.GetTempPath(), "bollette-test-" + Guid.NewGuid().ToString("N")));
        Cartelle.Crea();

        Tempo = new FakeTimeProvider(new DateTimeOffset(Oggi.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero));
        Tempo.SetLocalTimeZone(TimeZoneInfo.Utc);

        if (!migra)
            return;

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

    public BackupService Backup() => Backup(Tempo);

    /// <summary>
    /// Backup con un altro orologio (es. un PC che crede di essere nel 2009).
    /// </summary>
    public BackupService Backup(TimeProvider orologio) =>
        new(Cartelle, this, Impostazioni(), orologio, NullLogger<BackupService>.Instance);

    /// <summary>
    /// Recupero che cerca le copie solo nelle cartelle indicate (niente Google Drive vero né chiavette).
    /// </summary>
    public PreparazioneDatabase Preparazione() =>
        new(Cartelle, this, Backup(), Impostazioni(), Tempo, NullLogger<PreparazioneDatabase>.Instance);

    /// <summary>
    /// Rovina il file del database come farebbe un blackout a metà scrittura.
    /// </summary>
    public void RovinaDatabase()
    {
        SqliteConnection.ClearAllPools();

        // Il database è in modalità WAL: le modifiche recenti (anche la pagina con l'intestazione)
        // possono stare ancora in bollette.db-wal, e SQLite leggerebbe quelle invece del file rovinato.
        // Si riversa e si svuota il WAL prima di rovinare il file, così il "blackout" si vede sempre.
        using (var connessione = new SqliteConnection($"Data Source={Cartelle.Database};Pooling=False"))
        {
            connessione.Open();
            using var comando = connessione.CreateCommand();
            comando.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
            comando.ExecuteNonQuery();
        }

        using var file = File.Open(Cartelle.Database, FileMode.Open, FileAccess.ReadWrite);
        file.Position = 0;
        file.Write(new byte[100]); // l'intestazione: "file is not a database"
    }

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
