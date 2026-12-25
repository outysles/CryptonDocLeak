using System.Runtime.InteropServices;

namespace Crypton.DocLeak.Core;

/// <summary>Bulunan dosya. Skip doluysa dosya hiç açılmaz.</summary>
internal sealed record FoundFile(string Folder, string Name, DocType Type, Func<Stream> Open, FileProblem? Skip = null)
{
    public string Extension => Path.GetExtension(Name).ToLowerInvariant();
}

internal sealed record WalkResult(IReadOnlyList<FoundFile> Files, int LinkedFolders, int ClosedFolders, int CloudFolders, bool IsTruncated);

/// <summary>Seçilen klasörün kendisi bir bağlantı.</summary>
public sealed class LinkedFolderException : IOException;

/// <summary>Yalnızca seçilen klasörü dolaşır. Bağlantı izlemez, buluttaki dosyayı indirmez.</summary>
internal static class FileWalker
{
    public const int MaxFiles = 20_000, MaxFolders = 50_000;
    // Bu üç öznitelikten biri varsa dosyayı açmak onu internetten indirtebilir.
    private const FileAttributes RecallOnOpen = (FileAttributes)0x40000, RecallOnDataAccess = (FileAttributes)0x400000;
    private const FileAttributes InCloud = FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess;

    private static readonly Dictionary<string, DocType> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".docx"] = DocType.Word, [".docm"] = DocType.Word, [".dotx"] = DocType.Word, [".dotm"] = DocType.Word, [".doc"] = DocType.Word, [".dot"] = DocType.Word,
        [".xlsx"] = DocType.Excel, [".xlsm"] = DocType.Excel, [".xltx"] = DocType.Excel, [".xltm"] = DocType.Excel, [".xls"] = DocType.Excel, [".xlt"] = DocType.Excel, [".xlsb"] = DocType.Excel,
        [".pptx"] = DocType.PowerPoint, [".pptm"] = DocType.PowerPoint, [".potx"] = DocType.PowerPoint, [".potm"] = DocType.PowerPoint, [".ppsx"] = DocType.PowerPoint, [".ppsm"] = DocType.PowerPoint, [".ppt"] = DocType.PowerPoint, [".pps"] = DocType.PowerPoint, [".pot"] = DocType.PowerPoint,
        [".pdf"] = DocType.Pdf,
        [".jpg"] = DocType.Photo, [".jpeg"] = DocType.Photo, [".jpe"] = DocType.Photo, [".jfif"] = DocType.Photo,
    };
    private static readonly HashSet<string> OldFormats = [".doc", ".dot", ".xls", ".xlt", ".ppt", ".pps", ".pot"];

    public static WalkResult Walk(ScanRequest request, CancellationToken ct, int maxFiles = MaxFiles)
    {
        var root = new DirectoryInfo(request.Folder);
        if (!root.Exists) throw new DirectoryNotFoundException();
        if (IsLink(root)) throw new LinkedFolderException();
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false, ReturnSpecialDirectories = false };
        var files = new List<FoundFile>();
        var folders = new Queue<DirectoryInfo>([root]);
        int linked = 0, closed = 0, cloud = 0, seen = 0;
        while (folders.TryDequeue(out var folder))
        {
            var name = folder == root ? root.Name : Path.GetRelativePath(root.FullName, folder.FullName);
            try
            {
                foreach (var item in folder.EnumerateFileSystemInfos("*", options).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    ct.ThrowIfCancellationRequested();
                    if (item is DirectoryInfo sub)
                    {
                        if (!request.IncludeSubfolders) continue;
                        if (IsLink(sub)) linked++;
                        else if (IsInCloud(sub.Attributes)) cloud++;
                        else if (++seen > MaxFolders) return new(files, linked, closed, cloud, true);
                        else folders.Enqueue(sub);
                    }
                    else if (Types.TryGetValue(item.Extension, out var type) && request.Types.Contains(type))
                    {
                        if (files.Count >= maxFiles) return new(files, linked, closed, cloud, true);
                        files.Add(new(name, item.Name, type, () => Open(item.FullName), Skip(item)));
                    }
                }
            }
            // Alt klasör açılmıyorsa sayılır; seçilen klasörün kendisi açılmıyorsa hata ekranı çıkar.
            catch (Exception ex) when (folder != root && (ex is IOException or UnauthorizedAccessException)) { closed++; }
        }
        return new(files, linked, closed, cloud, false);
    }

    /// <summary>Dosyayı değiştirmeden ve başka programı engellemeden açar; açmadan hemen önce özniteliklere yeniden bakar.</summary>
    private static Stream Open(string path)
    {
        var file = new FileInfo(path);
        if (IsInCloud(file.Attributes) || IsLink(file)) throw new IOException();
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }

    private static FileProblem? Skip(FileSystemInfo file) =>
        IsInCloud(file.Attributes) ? FileProblem.CloudOnly
        : IsLink(file) ? FileProblem.Link
        : file.Name.StartsWith("~$", StringComparison.Ordinal) ? FileProblem.OfficeTemp
        : OldFormat(file.Name);

    public static FileProblem? OldFormat(string name) => Path.GetExtension(name).ToLowerInvariant() is var e && OldFormats.Contains(e) ? FileProblem.OldFormat(e) : null;

    internal static bool IsInCloud(FileAttributes attributes) => (attributes & InCloud) != 0;

    /// <summary>OneDrive'ın bilgisayara inmiş dosya ve klasörleri de bağlantı işareti taşır; onlar bağlantı sayılmaz.</summary>
    private static bool IsLink(FileSystemInfo item) =>
        item.Attributes.HasFlag(FileAttributes.ReparsePoint) && !(OperatingSystem.IsWindows() && IsOrdinaryTag(ReparseTag(item.FullName)));

    /// <summary>Bulut (0x9000x01A) ve disk yer kazancı (0x80000013) işaretleri başka bir yeri göstermez.</summary>
    internal static bool IsOrdinaryTag(uint tag) => (tag & 0xFFFF0FFF) == 0x9000001A || tag == 0x80000013;

    private static uint ReparseTag(string path)
    {
        var handle = FindFirstFile(path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path, out var data);
        if (handle == -1) return 0;
        FindClose(handle);
        return data.Tag;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FindData
    {
        public uint Attributes;
        public long Created, Accessed, Written;
        public uint SizeHigh, SizeLow, Tag, Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
    }

    [DllImport("kernel32.dll", EntryPoint = "FindFirstFileW", CharSet = CharSet.Unicode, ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint FindFirstFile(string path, out FindData data);

    [DllImport("kernel32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool FindClose(nint handle);
}
