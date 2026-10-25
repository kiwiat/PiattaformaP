using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;
using PiattaformaP.Dominio;

namespace PiattaformaP.Servizi;

/// <summary>
/// Filtri della pagina "Tutte le bollette"; i campi vuoti non filtrano.
/// </summary>
public record FiltroBollette(int? Anno = null, int? CategoriaId = null, bool? Pagate = null, string? Testo = null);

/// <summary>
/// Lettura e modifica delle bollette.
/// </summary>
/// <remarks>
/// Le bollette di una famiglia sono qualche centinaio in tutto: ordinamenti e somme
/// si fanno in memoria, così gli importi restano decimali esatti.
/// </remarks>
public class BolletteService(
    IDbContextFactory<AppDbContext> dbFactory,
    AllegatiService allegati,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Tutte le bollette ancora da pagare, dalla scadenza più vicina.
    /// </summary>
    public async Task<List<Bolletta>> DaPagareAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await Query(db)
            .Where(b => b.DataPagamento == null)
            .OrderBy(b => b.Scadenza)
            .ToListAsync();
    }

    /// <summary>
    /// Bollette pagate negli ultimi <paramref name="giorni"/> giorni, dalla più recente.
    /// </summary>
    public async Task<List<Bolletta>> PagateDiRecenteAsync(int giorni = 30)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var dal = timeProvider.Oggi().AddDays(-giorni);

        return await Query(db)
            .Where(b => b.DataPagamento >= dal)
            .OrderByDescending(b => b.DataPagamento)
            .ThenByDescending(b => b.Id)
            .ToListAsync();
    }

    /// <summary>
    /// Bollette filtrate; l'anno è quello della scadenza.
    /// </summary>
    public async Task<List<Bolletta>> CercaAsync(FiltroBollette filtro)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var query = Query(db);

        if (filtro.Anno is { } anno)
        {
            var dal = new DateOnly(anno, 1, 1);
            var al = new DateOnly(anno, 12, 31);
            query = query.Where(b => b.Scadenza >= dal && b.Scadenza <= al);
        }

        if (filtro.CategoriaId is { } categoriaId)
            query = query.Where(b => b.CategoriaId == categoriaId);

        if (filtro.Pagate is { } pagate)
            query = pagate
                ? query.Where(b => b.DataPagamento != null)
                : query.Where(b => b.DataPagamento == null);

        var risultato = await query
            .OrderByDescending(b => b.Scadenza)
            .ThenByDescending(b => b.Id)
            .ToListAsync();

        // La ricerca si fa in memoria: SQLite non ignora maiuscole e accenti sulle lettere italiane.
        if (!string.IsNullOrWhiteSpace(filtro.Testo))
        {
            var testo = filtro.Testo.Trim();
            risultato = risultato
                .Where(b => Contiene(b.Fornitore, testo)
                            || Contiene(b.Periodo, testo)
                            || Contiene(b.Note, testo)
                            || Contiene(b.Categoria?.Nome, testo))
                .ToList();
        }

        return risultato;
    }

    public async Task<Bolletta?> GetAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await Query(db).FirstOrDefaultAsync(b => b.Id == id);
    }

    /// <summary>
    /// Anni in cui ci sono bollette, più quello in corso, dal più recente.
    /// </summary>
    public async Task<List<int>> AnniAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var anni = await db.Bollette
            .Select(b => b.Scadenza.Year)
            .Distinct()
            .ToListAsync();

        anni.Add(timeProvider.Oggi().Year);

        return anni.Distinct().OrderDescending().ToList();
    }

    /// <summary>
    /// Fornitori già usati, per suggerirli mentre si scrive.
    /// </summary>
    public async Task<List<string>> FornitoriAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var bollette = await db.Bollette
            .Where(b => b.Fornitore != null && b.Fornitore != "")
            .Select(b => b.Fornitore!)
            .Distinct()
            .ToListAsync();

        var fisse = await db.BolletteFisse
            .Where(f => f.Fornitore != null && f.Fornitore != "")
            .Select(f => f.Fornitore!)
            .Distinct()
            .ToListAsync();

        return bollette.Concat(fisse)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<Bolletta> CreaAsync(Bolletta dati)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await ValidaAsync(db, dati);

        var bolletta = new Bolletta();
        Copia(dati, bolletta);
        bolletta.ImportoStimato = false;

        db.Bollette.Add(bolletta);
        await db.SaveChangesAsync();

        return bolletta;
    }

    /// <summary>
    /// Salva le modifiche: l'importo si considera controllato.
    /// </summary>
    public async Task ModificaAsync(Bolletta dati)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await ValidaAsync(db, dati);

        var bolletta = await db.Bollette.FindAsync(dati.Id)
                       ?? throw new ErroreValidazione("La bolletta non esiste più.");

        Copia(dati, bolletta);
        bolletta.ImportoStimato = false;

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// "Ho pagato": registra il pagamento con l'importo vero.
    /// </summary>
    public async Task PagaAsync(int id, decimal importo, DateOnly data, MetodoPagamento metodo)
    {
        if (importo <= 0)
            throw new ErroreValidazione("Scrivi quanto hai pagato.");

        if (data > timeProvider.Oggi())
            throw new ErroreValidazione("La data del pagamento non può essere nel futuro.");

        await using var db = await dbFactory.CreateDbContextAsync();

        var bolletta = await db.Bollette.FindAsync(id)
                       ?? throw new ErroreValidazione("La bolletta non esiste più.");

        bolletta.Importo = importo;
        bolletta.ImportoStimato = false;
        bolletta.SegnaPagata(data, metodo);

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Rimette la bolletta tra quelle da pagare (pagamento segnato per sbaglio).
    /// </summary>
    public async Task AnnullaPagamentoAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var bolletta = await db.Bollette.FindAsync(id)
                       ?? throw new ErroreValidazione("La bolletta non esiste più.");

        bolletta.AnnullaPagamento();

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Giorni in cui una bolletta resta nel cestino prima di essere cancellata davvero.
    /// </summary>
    public const int GiorniNelCestino = 30;

    /// <summary>
    /// Mette la bolletta nel cestino (con i suoi allegati): per 30 giorni si può rimettere.
    /// </summary>
    public async Task EliminaAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var bolletta = await db.Bollette.FindAsync(id);

        if (bolletta is null)
            return;

        bolletta.EliminataIl = timeProvider.GetLocalNow().DateTime;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Le bollette nel cestino, dall'ultima eliminata.
    /// </summary>
    public async Task<List<Bolletta>> CestinoAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await db.Bollette
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(b => b.Categoria)
            .Where(b => b.EliminataIl != null)
            .OrderByDescending(b => b.EliminataIl)
            .ToListAsync();
    }

    public async Task<int> ContaCestinoAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await db.Bollette.IgnoreQueryFilters().CountAsync(b => b.EliminataIl != null);
    }

    /// <summary>
    /// Toglie la bolletta dal cestino: torna com'era.
    /// </summary>
    public async Task RimettiAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var bolletta = await db.Bollette.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.Id == id);

        if (bolletta is null)
            return;

        bolletta.EliminataIl = null;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Cancella davvero una bolletta del cestino, con i file allegati.
    /// </summary>
    public async Task EliminaPerSempreAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var bolletta = await db.Bollette
            .IgnoreQueryFilters()
            .Include(b => b.Allegati)
            .FirstOrDefaultAsync(b => b.Id == id && b.EliminataIl != null);

        if (bolletta is null)
            return;

        await CancellaAsync(db, [bolletta]);
    }

    /// <summary>
    /// Cancella le bollette nel cestino da più di <see cref="GiorniNelCestino"/> giorni.
    /// </summary>
    /// <returns>Quante ne ha cancellate.</returns>
    public async Task<int> SvuotaCestinoVecchioAsync()
    {
        var limite = timeProvider.GetLocalNow().DateTime.AddDays(-GiorniNelCestino);
        await using var db = await dbFactory.CreateDbContextAsync();

        var vecchie = await db.Bollette
            .IgnoreQueryFilters()
            .Include(b => b.Allegati)
            .Where(b => b.EliminataIl != null && b.EliminataIl < limite)
            .ToListAsync();

        await CancellaAsync(db, vecchie);

        return vecchie.Count;
    }

    private async Task CancellaAsync(AppDbContext db, List<Bolletta> bollette)
    {
        var file = bollette.SelectMany(b => b.Allegati).ToList();

        db.Bollette.RemoveRange(bollette);
        await db.SaveChangesAsync();

        foreach (var allegato in file)
            allegati.EliminaFile(allegato);
    }

    private static IQueryable<Bolletta> Query(AppDbContext db) =>
        db.Bollette
            .AsNoTracking()
            .Include(b => b.Categoria)
            .Include(b => b.Allegati);

    private static void Copia(Bolletta da, Bolletta a)
    {
        a.CategoriaId = da.CategoriaId;
        a.Fornitore = Pulisci(da.Fornitore);
        a.Periodo = Pulisci(da.Periodo);
        a.Importo = da.Importo;
        a.Scadenza = da.Scadenza;
        a.DataPagamento = da.DataPagamento;
        a.Metodo = da.DataPagamento.HasValue ? da.Metodo ?? MetodoPagamento.Altro : da.Metodo;
        a.Note = Pulisci(da.Note);
    }

    private async Task ValidaAsync(AppDbContext db, Bolletta b)
    {
        if (!await db.Categorie.AnyAsync(c => c.Id == b.CategoriaId))
            throw new ErroreValidazione("Scegli che tipo di bolletta è.");

        if (b.Importo <= 0)
            throw new ErroreValidazione("Scrivi l'importo della bolletta.");

        if (b.Importo >= 1_000_000)
            throw new ErroreValidazione("L'importo sembra troppo alto: controlla le cifre.");

        if (b.Scadenza.Year < 2000 || b.Scadenza.Year > 2100)
            throw new ErroreValidazione("Controlla la data di scadenza.");

        if (b.DataPagamento > timeProvider.Oggi())
            throw new ErroreValidazione("La data del pagamento non può essere nel futuro.");
    }

    private static string? Pulisci(string? testo) =>
        string.IsNullOrWhiteSpace(testo) ? null : testo.Trim();

    private static bool Contiene(string? testo, string cercato) =>
        testo is not null && System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(
            testo, cercato,
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
}
