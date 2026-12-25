using System.Diagnostics;

namespace Crypton.DocLeak.Core;

/// <summary>Seçilen klasörü okuyan gerçek tarayıcı.</summary>
public sealed class DocScanner : IDocScanner
{
    public Task<ScanOutput> ScanAsync(ScanRequest request, IProgress<ScanProgress> progress, CancellationToken ct) => Task.Run(() =>
    {
        var walk = FileWalker.Walk(request, ct);
        return new ScanOutput(Read(walk.Files, progress, ct), DateTime.Now, Note(walk));
    }, ct);

    internal static string? Note(WalkResult walk)
    {
        List<string> parts = [];
        if (walk.LinkedFolders > 0) parts.Add($"{walk.LinkedFolders} klasör bağlantısına girmedik.");
        if (walk.ClosedFolders > 0) parts.Add($"{walk.ClosedFolders} klasör açılamadı.");
        if (walk.CloudFolders > 0) parts.Add($"{walk.CloudFolders} klasör buluttan inmemiş, bakılmadı.");
        if (walk.IsTruncated) parts.Add("Klasör çok büyük olduğu için bir bölümüne bakılmadı.");
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    /// <summary>Örnek veri de aynı yoldan geçer.</summary>
    internal static IReadOnlyList<FileRow> Read(IReadOnlyList<FoundFile> files, IProgress<ScanProgress>? progress, CancellationToken ct, int pauseMs = 0)
    {
        var names = new AliasBook();
        var rows = new List<FileRow>(files.Count);
        int leaky = 0, incomplete = 0;
        var last = 0L;
        for (var i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var file = files[i];
            var name = new MaskedName($"Dosya {i + 1}", LeakRules.Clean(file.Name));
            var extension = file.Extension.TrimStart('.').ToUpperInvariant();
            // Çok küçük dosyalarda ekran ilerleme iletisiyle dolmasın.
            if (progress != null && (i == 0 || pauseMs > 0 || Stopwatch.GetElapsedTime(last).TotalMilliseconds > 50))
            {
                progress.Report(new(i, files.Count, $"{name.Alias} ({extension})", leaky, incomplete));
                last = Stopwatch.GetTimestamp();
            }
            if (pauseMs > 0 && ct.WaitHandle.WaitOne(pauseMs)) ct.ThrowIfCancellationRequested();
            var rules = new LeakRules(names);
            ReadFile(file, rules, new ReadBudget(ct));
            var row = new FileRow(name, names.Get("Klasör", LeakRules.Clean(file.Folder)), file.Type, extension, rules.Traces, rules.Problem);
            rows.Add(row);
            if (row.HasTraces) leaky++;
            if (row.IsIncomplete) incomplete++;
        }
        // Önemi yüksek olan önce; ekran listeyi yeniden sıralamaz.
        return [.. rows.OrderByDescending(f => f.HasTraces ? f.Tone : Tone.None).ThenByDescending(f => f.IsIncomplete && !f.HasTraces).ThenByDescending(f => f.Traces.Count)];
    }

    internal static void ReadFile(FoundFile file, LeakRules rules, ReadBudget budget)
    {
        if (file.Skip != null) { rules.Incomplete(file.Skip); return; }
        try
        {
            using var stream = file.Open();
            switch (file.Type)
            {
                case DocType.Pdf: PdfInfoReader.Read(stream, rules, budget); break;
                case DocType.Photo: ExifReader.Read(new GuardedStream(new BufferedStream(stream), budget, long.MaxValue), rules, budget); break;
                default: ReadOffice(stream, file.Extension, rules, budget); break;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (LimitException) { rules.Incomplete(FileProblem.Limited); }
        catch (EncryptedException) { rules.Incomplete(FileProblem.Encrypted); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or (IOException and not EndOfStreamException)) { rules.Incomplete(FileProblem.NoAccess); }
        // Bozuk ya da kötü niyetli tek dosya taramayı durdurmasın; ne olursa olsun "iz yok" denmez.
        catch (Exception) { rules.Incomplete(rules.Traces.Count > 0 ? FileProblem.Partial : FileProblem.Broken); }
    }

    private static void ReadOffice(Stream stream, string extension, LeakRules rules, ReadBudget budget)
    {
        var head = new byte[4];
        stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        if (head.AsSpan().SequenceEqual((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0]))
        {
            // Parolalı yeni belge de eski biçimin kabuğuyla saklanır; içinde "EncryptedPackage" bölümü vardır.
            if (HasEncryptedPackage(stream, budget)) throw new EncryptedException();
            rules.Incomplete(FileProblem.OldFormat($"adı {extension} ama içi eski"));
            return;
        }
        if (!head.AsSpan().StartsWith("PK"u8)) throw new InvalidDataException();
        OoxmlReader.Read(stream, rules, budget);
    }

    private static bool HasEncryptedPackage(Stream stream, ReadBudget budget)
    {
        var mark = System.Text.Encoding.Unicode.GetBytes("EncryptedPackage");
        var buffer = new byte[1 << 16];
        int kept = 0, read;
        while ((read = stream.Read(buffer, kept, buffer.Length - kept)) > 0)
        {
            budget.Take(read);
            var length = kept + read;
            if (buffer.AsSpan(0, length).IndexOf(mark) >= 0) return true;
            kept = Math.Min(mark.Length, length);
            buffer.AsSpan(length - kept, kept).CopyTo(buffer);
        }
        return false;
    }
}
