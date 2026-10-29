namespace App.Mail.Rendering;

internal sealed class BoundedMemoryStream(int maximumBytes) : MemoryStream
{
    private void Validate(int length) { if (Position + length > maximumBytes) throw new InvalidDataException("Inline image exceeds size limit."); }
    public override void Write(byte[] buffer, int offset, int count) { Validate(count); base.Write(buffer, offset, count); }
    public override void Write(ReadOnlySpan<byte> buffer) { Validate(buffer.Length); base.Write(buffer); }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    { cancellationToken.ThrowIfCancellationRequested(); Write(buffer.Span); return ValueTask.CompletedTask; }
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    { cancellationToken.ThrowIfCancellationRequested(); Write(buffer, offset, count); return Task.CompletedTask; }
}
