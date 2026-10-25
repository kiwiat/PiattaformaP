using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;
using PiattaformaP.Dominio;

namespace PiattaformaP.Servizi;

public class CategorieService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>
    /// Icone tra cui scegliere per una nuova categoria.
    /// </summary>
    public static readonly string[] IconeDisponibili =
    [
        "📄", "💡", "🔥", "💧", "📞", "📺", "🗑️", "🏢", "🏠", "🛡️", "🚗", "🏛️",
        "🏥", "💊", "🎓", "🐶", "🌳", "🔧", "🧾", "💳", "🏦", "✂️", "⛽", "🚌"
    ];

    /// <summary>
    /// Colori assegnati in giro alle nuove categorie.
    /// </summary>
    private static readonly string[] Colori =
        ["#DB2777", "#7C3AED", "#0891B2", "#65A30D", "#EA580C", "#4F46E5", "#059669", "#CA8A04"];

    public async Task<List<Categoria>> ElencoAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await db.Categorie
            .AsNoTracking()
            .OrderBy(c => c.Ordine)
            .ThenBy(c => c.Nome)
            .ToListAsync();
    }

    public async Task<Categoria> CreaAsync(string nome, string icona)
    {
        nome = nome.Trim();
        Valida(nome);

        await using var db = await dbFactory.CreateDbContextAsync();
        await VerificaNomeLiberoAsync(db, nome, null);

        var quante = await db.Categorie.CountAsync();
        var categoria = new Categoria
        {
            Nome = nome,
            Icona = string.IsNullOrWhiteSpace(icona) ? "📄" : icona,
            Colore = Colori[quante % Colori.Length],
            // Le nuove vanno prima di "Altro", che resta in fondo.
            Ordine = await db.Categorie.Where(c => c.Id != CategorieIniziali.IdAltro).MaxAsync(c => (int?)c.Ordine) + 1 ?? 1
        };

        db.Categorie.Add(categoria);
        await db.SaveChangesAsync();

        return categoria;
    }

    public async Task ModificaAsync(int id, string nome, string icona)
    {
        nome = nome.Trim();
        Valida(nome);

        await using var db = await dbFactory.CreateDbContextAsync();
        await VerificaNomeLiberoAsync(db, nome, id);

        var categoria = await db.Categorie.FindAsync(id)
                        ?? throw new ErroreValidazione("La categoria non esiste più.");

        categoria.Nome = nome;
        categoria.Icona = string.IsNullOrWhiteSpace(icona) ? categoria.Icona : icona;

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Elimina una categoria mai usata.
    /// </summary>
    public async Task EliminaAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        // Anche quelle nel cestino: la categoria serve ancora se vengono rimesse.
        if (await db.Bollette.IgnoreQueryFilters().AnyAsync(b => b.CategoriaId == id)
            || await db.BolletteFisse.AnyAsync(f => f.CategoriaId == id))
            throw new ErroreValidazione("Ci sono bollette di questo tipo: non si può eliminare.");

        var categoria = await db.Categorie.FindAsync(id);

        if (categoria is null)
            return;

        db.Categorie.Remove(categoria);
        await db.SaveChangesAsync();
    }

    private static void Valida(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
            throw new ErroreValidazione("Scrivi il nome della categoria.");

        if (nome.Length > 50)
            throw new ErroreValidazione("Il nome è troppo lungo (massimo 50 lettere).");
    }

    private static async Task VerificaNomeLiberoAsync(AppDbContext db, string nome, int? escludiId)
    {
        var nomi = await db.Categorie
            .Where(c => c.Id != escludiId)
            .Select(c => c.Nome)
            .ToListAsync();

        if (nomi.Contains(nome, StringComparer.CurrentCultureIgnoreCase))
            throw new ErroreValidazione($"Esiste già una categoria \"{nome}\".");
    }
}
