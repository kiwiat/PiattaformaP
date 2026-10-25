using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dominio;
using PiattaformaP.Servizi;

namespace PiattaformaP.Dati;

/// <summary>
/// Riempie un database vuoto con bollette verosimili, per provare l'app in sviluppo.
/// Si attiva con <c>Dati:Prova = true</c> (solo in appsettings.Development.json).
/// </summary>
public static class DatiDiProva
{
    public static async Task CreaSeVuotoAsync(AppDbContext db, TimeProvider timeProvider)
    {
        if (await db.Bollette.AnyAsync() || await db.BolletteFisse.AnyAsync())
            return;

        var oggi = timeProvider.Oggi();
        var casuale = new Random(42);

        // Due anni di storico pagato: luce e gas ogni 2 mesi, acqua ogni 3, telefono ogni mese.
        (int Categoria, string Fornitore, int OgniMesi, decimal Media, MetodoPagamento Metodo)[] storico =
        [
            (1, "Enel Energia", 2, 85m, MetodoPagamento.BollettinoPostale),
            (2, "Eni Plenitude", 2, 110m, MetodoPagamento.BollettinoPostale),
            (3, "Acquedotto Pugliese", 3, 48m, MetodoPagamento.PagoPA),
            (4, "TIM", 1, 29.90m, MetodoPagamento.Domiciliazione)
        ];

        var inizio = new DateOnly(oggi.Year - 1, 1, 1);

        foreach (var s in storico)
        {
            for (var data = inizio.AddDays(14); data < oggi.AddMonths(-1); data = data.AddMonths(s.OgniMesi))
            {
                // Il gas costa di più d'inverno.
                var stagione = s.Categoria == 2 && data.Month is 12 or 1 or 2 or 3 ? 1.8m : 1m;
                var importo = Math.Round(s.Media * stagione * (0.85m + (decimal)casuale.NextDouble() * 0.3m), 2);

                db.Bollette.Add(new Bolletta
                {
                    CategoriaId = s.Categoria,
                    Fornitore = s.Fornitore,
                    Periodo = $"{Formato(data.AddMonths(-s.OgniMesi))}",
                    Importo = s.Categoria == 4 ? s.Media : importo,
                    Scadenza = data,
                    DataPagamento = data.AddDays(-casuale.Next(0, 6)),
                    Metodo = s.Metodo
                });
            }
        }

        db.Bollette.AddRange(
            new Bolletta
            {
                CategoriaId = 5, Fornitore = "Comune", Periodo = "TARI " + (oggi.Year - 1) + " - saldo",
                Importo = 187.00m, Scadenza = new DateOnly(oggi.Year - 1, 12, 2),
                DataPagamento = new DateOnly(oggi.Year - 1, 11, 28), Metodo = MetodoPagamento.PagoPA
            },
            new Bolletta
            {
                CategoriaId = 8, Fornitore = "Bollo auto", Importo = 214.50m,
                Scadenza = new DateOnly(oggi.Year, 3, 31), DataPagamento = new DateOnly(oggi.Year, 3, 20),
                Metodo = MetodoPagamento.PagoPA
            },
            new Bolletta
            {
                CategoriaId = 7, Fornitore = "Assicurazione auto", Importo = 412.00m,
                Scadenza = new DateOnly(oggi.Year, 6, 15), DataPagamento = new DateOnly(oggi.Year, 6, 10),
                Metodo = MetodoPagamento.Bonifico
            },
            // Una scaduta, una da pagare tra poco e una più avanti.
            new Bolletta
            {
                CategoriaId = 6, Fornitore = "Amministratore condominio", Periodo = "Rata ottobre",
                Importo = 95.00m, Scadenza = oggi.AddDays(-3)
            },
            new Bolletta
            {
                CategoriaId = 1, Fornitore = "Enel Energia", Periodo = "Settembre-Ottobre",
                Importo = 92.37m, Scadenza = oggi.AddDays(4),
                Note = "Codice cliente 123456789"
            },
            new Bolletta
            {
                CategoriaId = 2, Fornitore = "Eni Plenitude", Periodo = "Settembre-Ottobre",
                Importo = 68.15m, Scadenza = oggi.AddDays(18)
            });

        db.BolletteFisse.AddRange(
            new BollettaFissa
            {
                CategoriaId = 4, Fornitore = "TIM", ImportoStimato = 29.90m, Frequenza = Frequenza.Mensile,
                PrimaScadenza = new DateOnly(oggi.Year, oggi.Month, 1).AddMonths(1).AddDays(4), Domiciliata = true
            },
            new BollettaFissa
            {
                CategoriaId = 5, Fornitore = "Comune", ImportoStimato = 95m, Frequenza = Frequenza.Semestrale,
                PrimaScadenza = new DateOnly(oggi.Year, 12, 2), Note = "TARI: acconto e saldo"
            },
            new BollettaFissa
            {
                CategoriaId = 10, Fornitore = "Rata lavatrice", ImportoStimato = 49.90m, Frequenza = Frequenza.Mensile,
                PrimaScadenza = oggi.AddDays(10), NumeroScadenze = 10
            });

        await db.SaveChangesAsync();
    }

    private static string Formato(DateOnly data) =>
        data.ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("it-IT"));
}
