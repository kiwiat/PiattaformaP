using Microsoft.EntityFrameworkCore;
using PiattaformaP.Components.Condivisi;
using PiattaformaP.Dati;
using PiattaformaP.Dominio;

namespace PiattaformaP.Servizi;

/// <param name="Titolo">Prima riga della notifica.</param>
/// <param name="Righe">Le bollette, una per riga (al massimo tre, poi "e altre N").</param>
/// <param name="Bollette">Quante bollette riguarda.</param>
public record Promemoria(string Titolo, IReadOnlyList<string> Righe, int Bollette);

/// <summary>
/// Decide se e cosa ricordare a papà con la notifica di Windows:
/// le bollette da pagare che scadono domani o oggi, e quelle già scadute.
/// </summary>
/// <remarks>
/// Le domiciliate non contano (le paga la banca). Al massimo una notifica al giorno:
/// l'attività pianificata gira la mattina e all'accensione, e non deve ripetersi.
/// </remarks>
public class PromemoriaService(
    IDbContextFactory<AppDbContext> dbFactory,
    ImpostazioniService impostazioni,
    TimeProvider timeProvider)
{
    private const int RigheMassime = 3;

    /// <summary>
    /// Il promemoria di oggi, o <see langword="null"/> se non c'è niente da dire.
    /// </summary>
    public async Task<Promemoria?> CalcolaAsync()
    {
        var oggi = timeProvider.Oggi();
        var domani = oggi.AddDays(1);

        await using var db = await dbFactory.CreateDbContextAsync();

        var bollette = await db.Bollette
            .AsNoTracking()
            .Include(b => b.Categoria)
            .Where(b => b.DataPagamento == null
                        && b.Scadenza <= domani
                        && (b.Metodo == null || b.Metodo != MetodoPagamento.Domiciliazione))
            .OrderBy(b => b.Scadenza)
            .ToListAsync();

        if (bollette.Count == 0)
            return null;

        var scadute = bollette.Count(b => b.Scadenza < oggi);
        var titolo = scadute > 0
            ? scadute == 1 ? "C'è una bolletta scaduta" : $"Ci sono {scadute} bollette scadute"
            : bollette.Count == 1 ? "Una bolletta da pagare" : $"{bollette.Count} bollette da pagare";

        var righe = bollette
            .Take(RigheMassime)
            .Select(b => $"{b.Categoria?.Icona} {b.Titolo} {Quando(b.Scadenza, oggi)}: {Formato.Euro(b.Importo)}")
            .ToList();

        if (bollette.Count > RigheMassime)
            righe.Add($"e altre {bollette.Count - RigheMassime}");

        return new Promemoria(titolo, righe, bollette.Count);
    }

    /// <summary>
    /// <see langword="true"/> se oggi la notifica è già stata mostrata.
    /// </summary>
    public bool GiaAvvisatoOggi() => impostazioni.Leggi().UltimoPromemoria == timeProvider.Oggi();

    public void SegnaAvvisato() => impostazioni.Modifica(i => i.UltimoPromemoria = timeProvider.Oggi());

    private static string Quando(DateOnly scadenza, DateOnly oggi) =>
        (scadenza.DayNumber - oggi.DayNumber) switch
        {
            1 => "scade domani",
            0 => "scade oggi",
            -1 => "è scaduta ieri",
            var giorni => $"è scaduta da {-giorni} giorni"
        };
}
