namespace Crypton.DocLeak.Core;

public sealed record ScanRequest(string Folder, IReadOnlySet<DocType> Types, bool IncludeSubfolders);

/// <summary>Total null ise dosyalar hâlâ sayılıyordur. Current maskeli olmalı: "Dosya 28 (PDF)".</summary>
public sealed record ScanProgress(int Done, int? Total, string? Current, int LeakyCount, int IncompleteCount);

/// <param name="SkippedNote">Girilmeyen klasör ya da dosya sınırı varsa bunu söyleyen cümle.</param>
public sealed record ScanOutput(IReadOnlyList<FileRow> Files, DateTime TakenAt, string? SkippedNote = null, bool IsDemo = false);

/// <summary>Ekran ile çekirdek arasındaki tek kapı.</summary>
public interface IDocScanner
{
    /// <exception cref="OperationCanceledException">Durdur’a basıldı.</exception>
    Task<ScanOutput> ScanAsync(ScanRequest request, IProgress<ScanProgress> progress, CancellationToken ct);
}

/// <summary>Dosyalardan bilgi türü gruplarını ve sayıları çıkarır.</summary>
public static class Grouping
{
    public static IReadOnlyList<LeakGroup> From(IReadOnlyList<FileRow> files) =>
        files.SelectMany(f => f.Traces.Select(t => (File: f, Trace: t)))
            .GroupBy(x => x.Trace.Kind)
            .Select(g =>
            {
                var fileCount = g.Select(x => x.File).Distinct().Count();
                var values = g.Key is LeakKind.Location or LeakKind.DeletedText ? [] :
                    g.GroupBy(x => x.Trace.Name)
                        .Select(n => new LeakValue(n.Key, n.Select(x => x.File).Distinct().Count(), fileCount))
                        .OrderByDescending(v => v.FileCount).ToList();
                return new LeakGroup(g.Key, g.Max(x => x.Trace.Tone), fileCount, values);
            })
            .OrderByDescending(g => g.Tone).ThenByDescending(g => g.FileCount).ToList();
}
