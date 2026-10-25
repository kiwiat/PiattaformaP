using PiattaformaP.Dominio;

namespace PiattaformaP.Dati;

/// <summary>
/// Categorie create con il database. Altre si aggiungono da Impostazioni.
/// </summary>
public static class CategorieIniziali
{
    public const int IdAltro = 10;

    public static readonly Categoria[] Tutte =
    [
        new() { Id = 1, Nome = "Luce", Icona = "💡", Colore = "#F59E0B", Ordine = 1 },
        new() { Id = 2, Nome = "Gas", Icona = "🔥", Colore = "#EF4444", Ordine = 2 },
        new() { Id = 3, Nome = "Acqua", Icona = "💧", Colore = "#0EA5E9", Ordine = 3 },
        new() { Id = 4, Nome = "Telefono e Internet", Icona = "📞", Colore = "#8B5CF6", Ordine = 4 },
        new() { Id = 5, Nome = "Rifiuti (TARI)", Icona = "🗑️", Colore = "#16A34A", Ordine = 5 },
        new() { Id = 6, Nome = "Condominio", Icona = "🏢", Colore = "#64748B", Ordine = 6 },
        new() { Id = 7, Nome = "Assicurazioni", Icona = "🛡️", Colore = "#0F766E", Ordine = 7 },
        new() { Id = 8, Nome = "Auto e bollo", Icona = "🚗", Colore = "#2563EB", Ordine = 8 },
        new() { Id = 9, Nome = "Tasse e tributi", Icona = "🏛️", Colore = "#B45309", Ordine = 9 },
        new() { Id = IdAltro, Nome = "Altro", Icona = "📄", Colore = "#6B7280", Ordine = 99 }
    ];
}
