using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;
using PiattaformaP.Dominio;

namespace PiattaformaP.Servizi;

/// <param name="Fissa">La bolletta fissa.</param>
/// <param name="Prossima">
/// Prossima scadenza: quella della prima bolletta già creata e ancora da pagare,
/// altrimenti la prossima che verrà creata; <see langword="null"/> se è conclusa.
/// </param>
public record FissaConScadenza(BollettaFissa Fissa, DateOnly? Prossima);

/// <summary>
/// Gestione delle bollette fisse.
/// </summary>
/// <remarks>
/// Frequenza e prima scadenza non si modificano: cambierebbero le date
/// delle bollette già create. Per cambiarle si elimina e si ricrea.
/// </remarks>
public class BolletteFisseService(
    IDbContextFactory<AppDbContext> dbFactory,
    GeneratoreBollette generatore,
    TimeProvider timeProvider)
{
    public async Task<List<FissaConScadenza>> ElencoAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var fisse = await db.BolletteFisse
            .AsNoTracking()
            .Include(f => f.Categoria)
            .ToListAsync();

        var daPagare = await db.Bollette
            .Where(b => b.BollettaFissaId != null && b.DataPagamento == null)
            .GroupBy(b => b.BollettaFissaId!.Value)
            .Select(g => new { FissaId = g.Key, Scadenza = g.Min(b => b.Scadenza) })
            .ToDictionaryAsync(x => x.FissaId, x => x.Scadenza);

        // Prima le attive, dalla prossima scadenza più vicina.
        return fisse
            .Select(f => new FissaConScadenza(
                f,
                daPagare.TryGetValue(f.Id, out var scadenza) ? scadenza : f.Attiva ? f.ProssimaData() : null))
            .OrderByDescending(x => x.Fissa.Attiva || x.Prossima is not null)
            .ThenBy(x => x.Prossima ?? DateOnly.MaxValue)
            .ThenBy(x => x.Fissa.Titolo)
            .ToList();
    }

    public async Task<BollettaFissa> CreaAsync(BollettaFissa dati)
    {
        Valida(dati);

        // Una prima scadenza lontana nel passato creerebbe tante bollette "scadute":
        // quelle vecchie, già pagate, si aggiungono a mano.
        if (dati.PrimaScadenza < timeProvider.Oggi().AddMonths(-1))
            throw new ErroreValidazione("Metti la prossima scadenza, non una già passata.");

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            if (!await db.Categorie.AnyAsync(c => c.Id == dati.CategoriaId))
                throw new ErroreValidazione("Scegli che tipo di bolletta è.");

            var fissa = new BollettaFissa
            {
                Frequenza = dati.Frequenza,
                PrimaScadenza = dati.PrimaScadenza
            };
            CopiaModificabili(dati, fissa);

            db.BolletteFisse.Add(fissa);
            await db.SaveChangesAsync();
            dati.Id = fissa.Id;
        }

        // Le bollette già vicine (o passate) compaiono subito.
        await generatore.GeneraAsync();

        return dati;
    }

    /// <summary>
    /// Modifica i dati validi per le prossime scadenze.
    /// Le bollette già create e ancora da controllare prendono il nuovo importo.
    /// </summary>
    public async Task ModificaAsync(BollettaFissa dati)
    {
        Valida(dati);

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var fissa = await db.BolletteFisse.FindAsync(dati.Id)
                        ?? throw new ErroreValidazione("La bolletta fissa non esiste più.");

            var rateDiPrima = fissa.NumeroScadenze;
            CopiaModificabili(dati, fissa);

            // Allungata una bolletta conclusa (es. da 10 a 12 rate): torna attiva.
            fissa.Attiva = true;

            var create = await db.Bollette
                .Where(b => b.BollettaFissaId == fissa.Id)
                .ToListAsync();

            foreach (var bolletta in create)
            {
                // "Rata 1 di 3" diventa "Rata 1 di 5"; un periodo scritto a mano resta com'è.
                if (bolletta.Periodo == GeneratoreBollette.PeriodoRata(bolletta.Occorrenza, rateDiPrima))
                    bolletta.Periodo = GeneratoreBollette.PeriodoRata(bolletta.Occorrenza, fissa.NumeroScadenze);

                if (bolletta.Pagata)
                    continue;

                // Chi paga segue la bolletta fissa anche sulle bollette già controllate:
                // tolto l'addebito in banca, nessuna deve più risultare pagata da sola.
                bolletta.Metodo = fissa.Domiciliata ? MetodoPagamento.Domiciliazione : null;

                if (!bolletta.ImportoStimato)
                    continue;

                bolletta.CategoriaId = fissa.CategoriaId;
                bolletta.Fornitore = fissa.Fornitore;
                bolletta.Importo = fissa.ImportoStimato;
            }

            await db.SaveChangesAsync();
        }

        await generatore.GeneraAsync();
    }

    /// <summary>
    /// Elimina la bolletta fissa. Le bollette pagate o controllate restano;
    /// quelle create e mai toccate spariscono con lei.
    /// </summary>
    public async Task EliminaAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var fissa = await db.BolletteFisse.FindAsync(id);

        if (fissa is null)
            return;

        var nonToccate = await db.Bollette
            .Where(b => b.BollettaFissaId == id && b.DataPagamento == null && b.ImportoStimato && !b.Allegati.Any())
            .ToListAsync();

        db.Bollette.RemoveRange(nonToccate);
        db.BolletteFisse.Remove(fissa);

        await db.SaveChangesAsync();
    }

    private static void CopiaModificabili(BollettaFissa da, BollettaFissa a)
    {
        a.CategoriaId = da.CategoriaId;
        a.Fornitore = string.IsNullOrWhiteSpace(da.Fornitore) ? null : da.Fornitore.Trim();
        a.ImportoStimato = da.ImportoStimato;
        a.NumeroScadenze = da.NumeroScadenze;
        a.DataFine = da.DataFine;
        a.Domiciliata = da.Domiciliata;
        a.Note = string.IsNullOrWhiteSpace(da.Note) ? null : da.Note.Trim();
    }

    private static void Valida(BollettaFissa f)
    {
        if (f.ImportoStimato <= 0)
            throw new ErroreValidazione("Scrivi quanto costa più o meno ogni volta.");

        if (f.ImportoStimato >= 1_000_000)
            throw new ErroreValidazione("L'importo sembra troppo alto: controlla le cifre.");

        if (!Enum.IsDefined(f.Frequenza))
            throw new ErroreValidazione("Scegli ogni quanto arriva.");

        if (f.PrimaScadenza.Year < 2000 || f.PrimaScadenza.Year > 2100)
            throw new ErroreValidazione("Controlla la data della prima scadenza.");

        if (f.NumeroScadenze is < 1 or > 600)
            throw new ErroreValidazione("Il numero di rate deve essere almeno 1.");

        if (f.DataFine.HasValue && f.DataFine < f.PrimaScadenza)
            throw new ErroreValidazione("La data di fine viene prima della prima scadenza.");
    }
}
