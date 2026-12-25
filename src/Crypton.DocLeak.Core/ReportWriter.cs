using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Crypton.DocLeak.Core;

public enum ReportFormat { Html, Csv }

/// <summary>Maskeli rapor. Yalnızca takma ad (Alias) yazılır; ekranda adlar açık olsa bile gerçek ad rapora girmez.</summary>
public static partial class ReportWriter
{
    private const string Warning = "İz görülmeyen dosya temiz demek değildir; yalnızca bakılan yerlerde iz bulunmamıştır.";
    private const string DemoNote = "Örnek veri: bu rapor gerçek dosyaları göstermez.";
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);

    public static void Write(ScanOutput result, ReportFormat format, string path) =>
        File.WriteAllText(path, format == ReportFormat.Csv ? ToCsv(result) : ToHtml(result), new UTF8Encoding(true));

    public static string DateLine(ScanOutput result) => $"Crypton DocLeak raporu, {result.TakenAt:dd.MM.yyyy HH:mm}";

    [GeneratedRegex(@"(^(?=[\t\r\n])|(?:^|[,;\t\r\n])(?=[\s""]*[=+\-@＝＋－＠]))")]
    private static partial Regex FormulaStart();

    /// <summary>Formül başlatabilecek karakterin önüne ' konur; hücre içindeki ayraçtan sonrası da denetlenir.</summary>
    internal static string CsvCell(string? s) => "\"" + FormulaStart().Replace(s ?? "", "$1'").Replace("\"", "\"\"") + "\"";

    public static string ToCsv(ScanOutput result)
    {
        var sb = new StringBuilder();
        void Line(params string?[] cells) => sb.Append(string.Join(";", cells.Select(CsvCell))).Append("\r\n");
        Line("Dosya", "Klasör", "Tür", "Uzantı", "Önem", "Bilgi türü", "Bilgi", "Ne", "Nerede", "Durum", "Ne yapmalı?");
        foreach (var f in result.Files)
        {
            void Row(TraceRow? t, string status, string advice) =>
                Line(f.Name.Alias, f.Folder.Alias, f.TypeText, f.Extension, t == null ? "" : Texts.Tone(t.Tone), t == null ? "" : Texts.Title(t.Kind), t?.Name.Alias, t?.What, t?.Where, status, advice);
            foreach (var t in f.Traces) Row(t, "İz var", Texts.Advice(t.Kind));
            if (f.Problem is { } p) Row(null, $"{p.Short}: {p.Title}. Temiz sayılmaz.", p.Advice);
            if (f.IsNoTrace) Row(null, "İz görülmedi, temiz demek değildir", "");
        }
        Line("Tarama", result.TakenAt.ToString("dd.MM.yyyy HH:mm", Texts.Turkish));
        if (result.IsDemo) Line("Not", DemoNote);
        if (result.SkippedNote != null) Line("Not", result.SkippedNote);
        Line("Not", Warning);
        return sb.ToString();
    }

    public static string ToHtml(ScanOutput result)
    {
        static string H(string? s) => Encoder.Encode(s ?? "");
        var files = result.Files;
        var groups = Grouping.From(files);
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">");
        sb.AppendLine("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\"><title>Crypton DocLeak raporu</title><style>");
        sb.AppendLine("body{background:#F6F7F4;color:#1C1D1F;font:14px/1.5 'Segoe UI',sans-serif;max-width:960px;margin:32px auto;padding:0 20px}h1{font-size:26px;margin:0}h2{font-size:19px;margin:36px 0 8px}h3{font-size:15px;margin:0}");
        sb.AppendLine(".dim{color:#5B6068}.counts{display:flex;gap:40px;margin:20px 0}.counts b{display:block;font-size:28px;line-height:1.2}table{border-collapse:collapse;width:100%}th,td{border-bottom:1px solid #D9DBD5;padding:7px 10px 7px 0;text-align:left;vertical-align:top}");
        sb.AppendLine("td.n,th.n{text-align:right}.file{background:#fff;border:1px solid #D9DBD5;border-radius:6px;padding:14px 18px;margin:12px 0;break-inside:avoid}.High{color:#B3261E;font-weight:600}.Medium{color:#8A5A00;font-weight:600}.problem{border:1px dashed #39688F;border-radius:6px;padding:8px 12px;margin:10px 0}.demo{color:#8A5A00;font-weight:600}ol{margin:6px 0;padding-left:22px}</style></head><body>");
        // İlk bölüm uygulamadaki önizlemeyle aynı metin ve sıradadır.
        sb.AppendLine($"<h1>Dosyalarda kalan bilgiler</h1><div class=\"dim\">{H(DateLine(result))}</div>");
        if (result.IsDemo) sb.AppendLine($"<div class=\"demo\">{H(DemoNote)}</div>");
        sb.AppendLine($"<div class=\"counts\"><div><b>{files.Count}</b><span class=\"dim\">toplam dosya</span></div><div><b>{files.Count(f => f.HasTraces)}</b><span class=\"dim\">bilgi bırakan</span></div><div><b>{files.Count(f => f.IsIncomplete)}</b><span class=\"dim\">okunamayan veya eksik</span></div></div>");
        if (groups.Count > 0)
        {
            sb.AppendLine("<table><tr><th>Bilgi türü</th><th>Önem</th><th class=\"n\">Dosya</th></tr>");
            foreach (var g in groups) sb.AppendLine($"<tr><td>{H(g.Title)}</td><td class=\"{g.Tone}\">{H(g.ToneText)}</td><td class=\"n\">{g.FileCount}</td></tr>");
            sb.AppendLine("</table>");
        }
        sb.AppendLine($"<p class=\"dim\">{H(Warning)}</p>");
        if (result.SkippedNote != null) sb.AppendLine($"<p><b>{H(result.SkippedNote)}</b></p>");

        if (groups.Count > 0) sb.AppendLine("<h2>Saldırgan ne öğrenir?</h2>");
        foreach (var g in groups)
        {
            sb.AppendLine($"<div class=\"file\"><h3>{H(g.Title)}</h3><div>{H(g.AttackerUse)}</div>");
            if (g.HasValues) sb.AppendLine("<p>" + string.Join(", ", g.TopValues.Select(v => $"{H(v.Name.Alias)}: {v.FileCount} dosya")) + "</p>");
            if (g.ValuesNote != null) sb.AppendLine($"<p class=\"dim\">{H(g.ValuesNote)}</p>");
            sb.AppendLine($"<div><b>Ne yapmalı?</b> {H(g.Advice)}</div></div>");
        }
        Section("Bilgi bırakan dosyalar", files.Where(f => f.HasTraces));
        Section("Okunamayan dosyalar", files.Where(f => f.IsIncomplete && !f.HasTraces));
        if (files.Any(f => f.IsNoTrace))
            sb.AppendLine($"<h2>İz görülmeyen dosyalar</h2><p>{H(string.Join(", ", files.Where(f => f.IsNoTrace).Select(f => f.Name.Alias)))}</p>");
        sb.AppendLine("</body></html>");
        return sb.ToString();

        void Section(string title, IEnumerable<FileRow> rows)
        {
            var any = false;
            foreach (var f in rows)
            {
                if (!any) sb.AppendLine($"<h2>{H(title)}</h2>");
                any = true;
                sb.AppendLine($"<div class=\"file\"><h3>{H(f.Name.Alias)} <span class=\"{f.Tone}\">{H(f.ToneText)}</span></h3><div class=\"dim\">{H(f.TypeText)} ({H(f.Extension)}), {H(f.Folder.Alias)} içinde</div>");
                if (f.Problem is { } p) sb.AppendLine($"<div class=\"problem\"><b>{H(p.Title)}</b><br>{H(p.Text)} <b>Bu dosya temiz sayılmaz.</b><br>{H(p.Advice)}</div>");
                if (f.HasTraces)
                {
                    sb.AppendLine("<table><tr><th>Bilgi</th><th>Ne</th><th>Nerede</th><th>Önem</th></tr>");
                    foreach (var t in f.Traces) sb.AppendLine($"<tr><td>{H(t.Name.Alias)}</td><td>{H(t.What)}</td><td>{H(t.Where)}</td><td class=\"{t.Tone}\">{H(Texts.Tone(t.Tone))}</td></tr>");
                    sb.AppendLine("</table><p><b>Nasıl temizlenir?</b></p><ol>");
                    foreach (var s in f.CleanSteps) sb.AppendLine($"<li>{H(s.Text)}</li>");
                    sb.AppendLine("</ol>");
                }
                sb.AppendLine("</div>");
            }
        }
    }
}
