namespace Crypton.DocLeak.Core;

/// <summary>Güvenli okuma sınırı aşıldı; dosya "eksik okundu" sayılır.</summary>
internal sealed class LimitException : Exception;

/// <summary>Dosya parola korumalı.</summary>
internal sealed class EncryptedException : Exception;

/// <summary>Bir dosya için toplam süre ve açılan bayt hakkı. Boyut başlıktan değil, gerçekten okunan bayttan sayılır.</summary>
internal sealed class ReadBudget(CancellationToken ct, long maxBytes = 256L << 20, TimeSpan? maxTime = null)
{
    public const int MaxEntries = 10_000;
    public const long MaxDirectoryBytes = 8L << 20;
    public const long MaxPartBytes = 64L << 20;
    public const int MaxRatio = 200;
    private const long RatioStartsAt = 4L << 20;

    private readonly long _end = Environment.TickCount64 + (long)(maxTime ?? TimeSpan.FromSeconds(20)).TotalMilliseconds;
    private long _bytesLeft = maxBytes;

    /// <summary>Toplam hak bittiyse dosyanın kalanına da bakılmaz.</summary>
    public bool IsExhausted => _bytesLeft < 0 || Environment.TickCount64 > _end;

    public void Check()
    {
        ct.ThrowIfCancellationRequested();
        if (IsExhausted) throw new LimitException();
    }

    public void Take(long bytes)
    {
        _bytesLeft -= bytes;
        Check();
    }

    /// <summary>Tek parçanın boyutunu ve sıkıştırma oranını denetler.</summary>
    public static void CheckPart(long opened, long packed, long max = MaxPartBytes)
    {
        if (opened > max || opened > RatioStartsAt && opened / Math.Max(1, packed) > MaxRatio) throw new LimitException();
    }
}

/// <summary>Salt okunur sarmalayıcı: okunan her baytı sayar, sınırda durur.</summary>
internal sealed class GuardedStream(Stream inner, ReadBudget budget, long packedLength, long max = ReadBudget.MaxPartBytes) : Stream
{
    private long _read;

    /// <summary>Zip dizini okunduktan sonra dosyanın kendisi için sayaç kaldırılır; parçalar ayrıca sayılır.</summary>
    public bool CountOnlyTime { get; set; }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        budget.Check();
        var n = inner.Read(buffer);
        if (CountOnlyTime) return n;
        _read += n;
        budget.Take(n);
        ReadBudget.CheckPart(_read, packedLength, max);
        return n;
    }

    public byte[] ReadAll()
    {
        using var copy = new MemoryStream();
        CopyTo(copy);
        return copy.ToArray();
    }

    public override bool CanRead => true;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => false;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
