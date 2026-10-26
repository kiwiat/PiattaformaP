using Microsoft.AspNetCore.Components.Forms;

namespace PiattaformaP.Tests.Supporto;

/// <summary>
/// File scelto nella pagina, per i test dei componenti. Con <paramref name="via"/> la lettura
/// resta ferma finché il task non finisce: è la foto grande letta piano su un PC lento.
/// </summary>
public sealed class FileDiProva(string nome, byte[] dati, Task? via = null) : IBrowserFile
{
    public string Name => nome;

    public DateTimeOffset LastModified => DateTimeOffset.Now;

    public long Size => dati.Length;

    public string ContentType => "application/pdf";

    public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
        new FlussoLento(dati, via ?? Task.CompletedTask);

    private sealed class FlussoLento(byte[] dati, Task via) : Stream
    {
        private readonly MemoryStream interno = new(dati);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await via.WaitAsync(cancellationToken);
            return await interno.ReadAsync(buffer, cancellationToken);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count)
        {
            via.Wait();
            return interno.Read(buffer, offset, count);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => interno.Length;
        public override long Position { get => interno.Position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
