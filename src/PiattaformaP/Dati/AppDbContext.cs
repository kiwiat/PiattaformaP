using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PiattaformaP.Dominio;

namespace PiattaformaP.Dati;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Categoria> Categorie => Set<Categoria>();

    public DbSet<Bolletta> Bollette => Set<Bolletta>();

    public DbSet<BollettaFissa> BolletteFisse => Set<BollettaFissa>();

    public DbSet<Allegato> Allegati => Set<Allegato>();

    /// <summary>
    /// Gli importi sono salvati in centesimi: SQLite non ha un tipo decimale
    /// e così i conti tornano sempre al centesimo.
    /// </summary>
    private static readonly ValueConverter<decimal, long> Centesimi = new(
        v => (long)Math.Round(v * 100, MidpointRounding.AwayFromZero),
        v => v / 100m);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Categoria>(e =>
        {
            e.ToTable("Categorie");
            e.Property(c => c.Nome).HasMaxLength(50).IsRequired();
            e.Property(c => c.Icona).HasMaxLength(16).IsRequired();
            e.Property(c => c.Colore).HasMaxLength(9).IsRequired();
            e.HasIndex(c => c.Nome).IsUnique();
            e.HasData(CategorieIniziali.Tutte);
        });

        modelBuilder.Entity<Bolletta>(e =>
        {
            e.ToTable("Bollette");
            e.Property(b => b.Fornitore).HasMaxLength(100);
            e.Property(b => b.Periodo).HasMaxLength(100);
            e.Property(b => b.Note).HasMaxLength(1000);
            e.Property(b => b.Importo).HasConversion(Centesimi);
            e.Ignore(b => b.Pagata);
            e.Ignore(b => b.Titolo);

            // Una categoria usata non si può eliminare: le bollette resterebbero orfane.
            e.HasOne(b => b.Categoria).WithMany().HasForeignKey(b => b.CategoriaId)
                .OnDelete(DeleteBehavior.Restrict);

            // Eliminando una bolletta fissa le bollette già create restano.
            e.HasOne(b => b.BollettaFissa).WithMany().HasForeignKey(b => b.BollettaFissaId)
                .OnDelete(DeleteBehavior.SetNull);

            // Niente doppioni: una sola bolletta per ogni scadenza di una bolletta fissa.
            e.HasIndex(b => new { b.BollettaFissaId, b.Occorrenza }).IsUnique();
            e.HasIndex(b => b.Scadenza);
            e.HasIndex(b => b.DataPagamento);

            // Le bollette nel cestino non esistono per il resto dell'app (pagine, riepilogo, promemoria).
            // Per vederle si usa IgnoreQueryFilters().
            e.HasQueryFilter(b => b.EliminataIl == null);
        });

        modelBuilder.Entity<BollettaFissa>(e =>
        {
            e.ToTable("BolletteFisse");
            e.Property(f => f.Fornitore).HasMaxLength(100);
            e.Property(f => f.Note).HasMaxLength(1000);
            e.Property(f => f.ImportoStimato).HasConversion(Centesimi);
            e.Ignore(f => f.Titolo);
            e.Ignore(f => f.CostoAnnuo);

            e.HasOne(f => f.Categoria).WithMany().HasForeignKey(f => f.CategoriaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Allegato>(e =>
        {
            e.ToTable("Allegati");
            e.Property(a => a.NomeOriginale).HasMaxLength(255).IsRequired();
            e.Property(a => a.NomeFile).HasMaxLength(255).IsRequired();
            e.Property(a => a.ContentType).HasMaxLength(100).IsRequired();
            e.Ignore(a => a.IsImmagine);

            // Come le loro bollette: quelle nel cestino non si vedono.
            e.HasQueryFilter(a => a.Bolletta!.EliminataIl == null);

            e.HasOne(a => a.Bolletta).WithMany(b => b.Allegati).HasForeignKey(a => a.BollettaId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
