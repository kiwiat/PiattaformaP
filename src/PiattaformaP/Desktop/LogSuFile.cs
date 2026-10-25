using System.Globalization;

namespace PiattaformaP.Desktop;

/// <summary>
/// Log minimale su <c>dati/log.txt</c>: sul PC di papà non c'è una console,
/// e se qualcosa va storto è l'unico modo per capire cosa è successo.
/// Superato 1 MB il file diventa <c>log.vecchio.txt</c> e se ne inizia uno nuovo.
/// </summary>
public sealed class LogSuFileProvider(string percorso) : ILoggerProvider
{
    private const long DimensioneMassima = 1024 * 1024;
    private readonly Lock blocco = new();

    public ILogger CreateLogger(string categoryName) => new LoggerSuFile(this, categoryName);

    public void Dispose()
    {
    }

    private void Scrivi(string riga)
    {
        lock (blocco)
        {
            try
            {
                var file = new FileInfo(percorso);

                if (file is { Exists: true, Length: > DimensioneMassima })
                    File.Move(percorso, Path.ChangeExtension(percorso, ".vecchio.txt"), overwrite: true);

                File.AppendAllText(percorso, riga);
            }
            catch (IOException)
            {
                // Il log non deve mai far cadere l'applicazione.
            }
        }
    }

    private sealed class LoggerSuFile(LogSuFileProvider provider, string categoria) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var ora = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            var riga = $"{ora} [{logLevel}] {categoria}: {formatter(state, exception)}{Environment.NewLine}";

            if (exception is not null)
                riga += exception + Environment.NewLine;

            provider.Scrivi(riga);
        }
    }
}
