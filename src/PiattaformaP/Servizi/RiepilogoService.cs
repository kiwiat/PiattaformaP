using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;
using PiattaformaP.Dominio;

namespace PiattaformaP.Servizi;

/// <param name="Categoria">La categoria.</param>
/// <param name="Totale">Pagato nell'anno.</param>
/// <param name="TotaleAnnoPrima">Pagato nell'anno precedente.</param>
/// <param name="Numero">Quante bollette nell'anno.</param>
public record SpesaCategoria(Categoria Categoria, decimal Totale, decimal TotaleAnnoPrima, int Numero)
{
    /// <summary>
    /// Variazione percentuale sull'anno prima; <see langword="null"/> se l'anno prima era zero.
    /// </summary>
    public decimal? Variazione => TotaleAnnoPrima > 0
        ? Math.Round((Totale - TotaleAnnoPrima) / TotaleAnnoPrima * 100, 0)
        : null;
}

/// <param name="Anno">Anno del riepilogo.</param>
/// <param name="Totale">Pagato nell'anno.</param>
/// <param name="TotaleAnnoPrima">Pagato in tutto l'anno precedente.</param>
/// <param name="TotaleAnnoPrimaStessoPeriodo">
/// Pagato nell'anno precedente fino allo stesso giorno: per l'anno in corso è il confronto giusto.
/// </param>
/// <param name="PerMese">Pagato in ciascun mese (indice 0 = gennaio).</param>
/// <param name="PerCategoria">Spesa per categoria, dalla più alta.</param>
/// <param name="CostoAnnuoFisse">Quanto costano in un anno le bollette fisse attive.</param>
public record Riepilogo(
    int Anno,
    decimal Totale,
    decimal TotaleAnnoPrima,
    decimal TotaleAnnoPrimaStessoPeriodo,
    decimal[] PerMese,
    List<SpesaCategoria> PerCategoria,
    decimal CostoAnnuoFisse)
{
    public decimal MediaMensile(DateOnly oggi)
    {
        var mesi = Anno == oggi.Year ? oggi.Month : 12;
        return Anno > oggi.Year ? 0 : Math.Round(Totale / mesi, 2);
    }
}

/// <summary>
/// "Quanto ho speso": le bollette pagate, raggruppate per anno, mese e categoria.
/// Conta la data del pagamento, cioè quando i soldi sono usciti.
/// </summary>
public class RiepilogoService(IDbContextFactory<AppDbContext> dbFactory, TimeProvider timeProvider)
{
    public async Task<Riepilogo> CalcolaAsync(int anno)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var dal = new DateOnly(anno - 1, 1, 1);
        var al = new DateOnly(anno, 12, 31);

        var pagate = await db.Bollette
            .AsNoTracking()
            .Where(b => b.DataPagamento >= dal && b.DataPagamento <= al)
            .Select(b => new { b.CategoriaId, b.Importo, Data = b.DataPagamento!.Value })
            .ToListAsync();

        var categorie = await db.Categorie.AsNoTracking().ToDictionaryAsync(c => c.Id);

        var fisse = await db.BolletteFisse
            .AsNoTracking()
            .Where(f => f.Attiva && f.NumeroScadenze == null && f.DataFine == null)
            .ToListAsync();

        var oggi = timeProvider.Oggi();
        var questAnno = pagate.Where(p => p.Data.Year == anno).ToList();
        var annoPrima = pagate.Where(p => p.Data.Year == anno - 1).ToList();

        // Stesso periodo: per l'anno in corso fino a oggi, per gli anni passati tutto l'anno.
        var limiteStessoPeriodo = anno == oggi.Year
            ? new DateOnly(anno - 1, oggi.Month, Math.Min(oggi.Day, DateTime.DaysInMonth(anno - 1, oggi.Month)))
            : new DateOnly(anno - 1, 12, 31);

        var perMese = new decimal[12];
        foreach (var p in questAnno)
            perMese[p.Data.Month - 1] += p.Importo;

        var perCategoria = questAnno.Select(p => p.CategoriaId)
            .Union(annoPrima.Select(p => p.CategoriaId))
            .Select(id => new SpesaCategoria(
                categorie[id],
                questAnno.Where(p => p.CategoriaId == id).Sum(p => p.Importo),
                annoPrima.Where(p => p.CategoriaId == id).Sum(p => p.Importo),
                questAnno.Count(p => p.CategoriaId == id)))
            .OrderByDescending(s => s.Totale)
            .ThenByDescending(s => s.TotaleAnnoPrima)
            .ToList();

        return new Riepilogo(
            anno,
            questAnno.Sum(p => p.Importo),
            annoPrima.Sum(p => p.Importo),
            annoPrima.Where(p => p.Data <= limiteStessoPeriodo).Sum(p => p.Importo),
            perMese,
            perCategoria,
            fisse.Sum(f => f.CostoAnnuo));
    }
}
