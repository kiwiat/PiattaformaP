using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;
using PiattaformaP.Dominio;

namespace PiattaformaP.Servizi;

/// <summary>
/// Esito di una generazione.
/// </summary>
/// <param name="Create">Bollette create dalle bollette fisse.</param>
/// <param name="PagateInAutomatico">Bollette domiciliate segnate pagate alla scadenza.</param>
public record EsitoGenerazione(int Create, int PagateInAutomatico);

/// <summary>
/// Crea le bollette delle bollette fisse quando la scadenza si avvicina
/// e segna pagate quelle domiciliate quando la scadenza è passata.
/// </summary>
/// <remarks>
/// Come il RicorrenzeService di LifeCore: recupera anche le scadenze passate
/// (il PC può restare spento per settimane) e si può eseguire quante volte
/// si vuole senza creare doppioni, perché ogni bolletta fissa tiene il conto
/// delle scadenze già create.
/// </remarks>
public class GeneratoreBollette(IDbContextFactory<AppDbContext> dbFactory, TimeProvider timeProvider)
{
    public async Task<EsitoGenerazione> GeneraAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var fisse = await db.BolletteFisse
            .Where(f => f.Attiva)
            .ToListAsync(ct);

        var create = CreaBollette(db, fisse);

        // Prima si salvano le nuove bollette, così anche quelle domiciliate
        // già scadute (PC spento a lungo) vengono pagate in questo giro.
        await db.SaveChangesAsync(ct);

        var pagate = await PagaDomiciliateAsync(db, ct);

        await db.SaveChangesAsync(ct);

        return new EsitoGenerazione(create, pagate);
    }

    private int CreaBollette(AppDbContext db, List<BollettaFissa> fisse)
    {
        var limite = timeProvider.Oggi().AddDays(BollettaFissa.GiorniAnticipo);
        var create = 0;

        foreach (var fissa in fisse)
        {
            while (true)
            {
                var data = fissa.ProssimaData();

                if (data is null)
                {
                    fissa.Attiva = false;
                    break;
                }

                if (data > limite)
                    break;

                var occorrenza = fissa.OccorrenzeGenerate + 1;

                db.Bollette.Add(new Bolletta
                {
                    CategoriaId = fissa.CategoriaId,
                    Fornitore = fissa.Fornitore,
                    Periodo = fissa.NumeroScadenze.HasValue
                        ? $"Rata {occorrenza} di {fissa.NumeroScadenze}"
                        : null,
                    Importo = fissa.ImportoStimato,
                    ImportoStimato = true,
                    Scadenza = data.Value,
                    // Su una bolletta da pagare il metodo è quello previsto:
                    // serve a riconoscere le domiciliate da pagare in automatico.
                    Metodo = fissa.Domiciliata ? MetodoPagamento.Domiciliazione : null,
                    Note = fissa.Note,
                    BollettaFissaId = fissa.Id,
                    Occorrenza = occorrenza
                });

                fissa.OccorrenzeGenerate = occorrenza;
                create++;
            }
        }

        return create;
    }

    /// <summary>
    /// Le bollette domiciliate le paga la banca: alla scadenza diventano pagate.
    /// Se l'utente annulla il pagamento il metodo si azzera e non vengono ripagate.
    /// </summary>
    private async Task<int> PagaDomiciliateAsync(AppDbContext db, CancellationToken ct)
    {
        var oggi = timeProvider.Oggi();

        var scadute = await db.Bollette
            .Where(b => b.DataPagamento == null
                        && b.BollettaFissaId != null
                        && b.Metodo == MetodoPagamento.Domiciliazione
                        && b.Scadenza <= oggi)
            .ToListAsync(ct);

        foreach (var bolletta in scadute)
            bolletta.SegnaPagata(bolletta.Scadenza, MetodoPagamento.Domiciliazione);

        return scadute.Count;
    }
}
