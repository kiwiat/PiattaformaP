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

// "bollette:apri" arrivava dal clic su una notifica delle versioni 1.2/1.3: apre l'app come un doppio clic.
args = args.Where(a => !a.StartsWith(PuliziaNotifiche.Protocollo, StringComparison.OrdinalIgnoreCase)).ToArray();

// Lanciato dalla vecchia attività pianificata dei promemoria: la toglie ed esce, senza aprire l'app.
if (args.Contains(PuliziaNotifiche.ArgomentoPromemoria))
{
    PuliziaNotifiche.TogliAttivita();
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

// Lanciata da bin/ fuori da Development (profilo "come-su-windows", Rider senza profilo) i CSS
// arriverebbero vuoti: senza questo i file di wwwroot si trovano solo nell'output pubblicato.
// Nell'exe pubblicato il manifest di sviluppo non c'è e la chiamata non fa nulla.
builder.WebHost.UseStaticWebAssets();

builder.Services.AddSingleton(cartelle);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite(cartelle.ConnectionString));

builder.Services.AddSingleton<GeneratoreBollette>();
builder.Services.AddSingleton<AllegatiService>();
builder.Services.AddSingleton<ImpostazioniService>();
builder.Services.AddSingleton<BackupService>();
builder.Services.AddScoped<RecuperoService>();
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
    // Controllo di integrità, backup (anche prima di un aggiornamento) e migration.
    await ActivatorUtilities.CreateInstance<PreparazioneDatabase>(app.Services).PreparaAsync();

    if (builder.Configuration.GetValue("Dati:Prova", false))
    {
        await using var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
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

// Una volta sola: toglie i resti dei promemoria con notifica (1.2/1.3).
_ = Task.Run(() => PuliziaNotifiche.Esegui(app.Services.GetRequiredService<ImpostazioniService>(), app.Logger));

await app.WaitForShutdownAsync();

public partial class Program;
