using System.Globalization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.EntityFrameworkCore;
using PiattaformaP.Components;
using PiattaformaP.Dati;
using PiattaformaP.Desktop;
using PiattaformaP.Servizi;

// Euro, date e nomi dei mesi in italiano ovunque, qualunque sia la lingua di Windows.
var italiano = CultureInfo.GetCultureInfo("it-IT");
CultureInfo.DefaultThreadCurrentCulture = italiano;
CultureInfo.DefaultThreadCurrentUICulture = italiano;

// "bollette:apri" arriva dal clic sulla notifica: apre l'app come un doppio clic.
args = args.Where(a => !a.StartsWith(Notifiche.Protocollo + ":", StringComparison.OrdinalIgnoreCase)).ToArray();

// Lanciato dall'attività pianificata: solo il controllo delle scadenze, poi esce.
if (args.Contains(AttivitaPianificata.ArgomentoPromemoria))
{
    await ModalitaPromemoria.EseguiAsync(args);
    return;
}

// L'exe pubblicato si estrae in una cartella temporanea: wwwroot e i manifest
// stanno lì, non nella cartella da cui è stato lanciato.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

var cartelle = CartelleDati.DaConfigurazione(builder.Configuration, Directory.GetCurrentDirectory());
cartelle.Crea();

builder.Logging.AddProvider(new LogSuFileProvider(Path.Combine(cartelle.Radice, "log.txt")));

var porta = builder.Configuration.GetValue("Avvio:Porta", 5180);
var url = $"http://127.0.0.1:{porta}";

// Un solo processo alla volta: se è già acceso, riapre la finestra e basta.
using var istanza = new Mutex(true, $"PiattaformaP-{porta}", out var primaIstanza);

if (!primaIstanza)
{
    using var loggerFactory = LoggerFactory.Create(l => l.AddProvider(new LogSuFileProvider(Path.Combine(cartelle.Radice, "log.txt"))));
    FinestraApp.Apri(url, loggerFactory.CreateLogger("Avvio"));
    return;
}

if (!builder.Environment.IsDevelopment())
    builder.WebHost.UseUrls(url);

builder.Services.AddSingleton(cartelle);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite(cartelle.ConnectionString));

builder.Services.AddSingleton<GeneratoreBollette>();
builder.Services.AddSingleton<AllegatiService>();
builder.Services.AddSingleton<ImpostazioniService>();
builder.Services.AddSingleton<BackupService>();
builder.Services.AddScoped<RecuperoService>();
builder.Services.AddScoped<PromemoriaService>();
builder.Services.AddScoped<BolletteService>();
builder.Services.AddScoped<BolletteFisseService>();
builder.Services.AddScoped<CategorieService>();
builder.Services.AddScoped<RiepilogoService>();
builder.Services.AddHostedService<GeneratoreWorker>();
builder.Services.AddHostedService<BackupWorker>();

builder.Services.AddSingleton<ContatoreFinestre>();
builder.Services.AddSingleton<CircuitHandler>(sp => sp.GetRequiredService<ContatoreFinestre>());

if (builder.Configuration.GetValue("Avvio:ChiusuraAutomatica", true))
    builder.Services.AddHostedService<ChiusuraAutomatica>();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(o =>
    {
        o.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(2);
        o.DetailedErrors = builder.Environment.IsDevelopment();
    })
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 1024 * 1024);

var app = builder.Build();

try
{
    // Backup prima delle migration: se un aggiornamento rovina qualcosa, si torna indietro.
    app.Services.GetRequiredService<BackupService>().BackupAvvio();

    await using (var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
    {
        await db.Database.MigrateAsync();

        if (builder.Configuration.GetValue("Dati:Prova", false))
            await DatiDiProva.CreaSeVuotoAsync(db, TimeProvider.System);
    }
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "Impossibile preparare il database in {Cartella}", cartelle.Radice);
    throw;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();

// Apre un allegato nel browser (i PDF e le foto si vedono direttamente in Edge).
app.MapGet("/allegati/{id:int}", async (int id, AllegatiService allegati) =>
{
    var allegato = await allegati.GetAsync(id);
    var percorso = allegato is null ? null : allegati.Percorso(allegato);

    return percorso is not null && File.Exists(percorso)
        ? Results.File(percorso, allegato!.ContentType, enableRangeProcessing: true)
        : Results.NotFound();
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.StartAsync();

if (app.Environment.IsDevelopment())
    url = app.Urls.FirstOrDefault() ?? url;

app.Logger.LogInformation("Bollette avviato su {Url}, dati in {Cartella}", url, cartelle.Radice);

if (builder.Configuration.GetValue("Avvio:ApriFinestra", true))
    FinestraApp.Apri(url, app.Logger);

// L'attività pianificata dei promemoria segue l'exe: se la cartella è stata spostata, si aggiorna.
_ = Task.Run(() => AttivitaPianificata.Sincronizza(
    app.Services.GetRequiredService<ImpostazioniService>(), Environment.ProcessPath!, app.Logger));

await app.WaitForShutdownAsync();

public partial class Program;
