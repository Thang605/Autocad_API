using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace MyFirstProject.Shared.Civil.Catalogs;

/// <summary>Accept only a byte-identical installed Autodesk PKT, never arbitrary extracted code.</summary>
public sealed class ValidatedCatalogPackage : IDisposable
{
    private readonly FileStream _original;
    private readonly FileStream _source;
    public string OriginalPath { get; }
    public string Hash { get; }
    public CatalogEntry Entry { get; }

    private ValidatedCatalogPackage(FileStream source, FileStream original, string path, string hash, CatalogEntry entry)
    { _source = source; _original = original; OriginalPath = path; Hash = hash; Entry = entry; }

    public static string InstalledRoot => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.CommonApplicationData), "Autodesk", "C3D 2027", "enu");

    public static ValidatedCatalogPackage Open(CatalogEntry selected, string catalogRoot)
    {
        if (selected.Kind != "PKT") throw new InvalidDataException("Chỉ nhập PKT; ATC rời chưa xác minh đầy đủ tài nguyên đi kèm.");
        string relative = Path.GetRelativePath(Path.GetFullPath(catalogRoot), Path.GetFullPath(selected.Source));
        string[] parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Length != 3 || parts[0] != "Subassemblies" || parts[1] != "Metric" || parts.Any(p => p == ".."))
            throw new InvalidDataException("Chỉ nhập PKT gốc Subassemblies/Metric của bộ Civil 3D 2027.");
        string originalPath = Path.Combine(InstalledRoot, relative);
        RejectLinks(selected.Source);
        RejectLinks(originalPath);
        FileStream? source = null, original = null;
        try
        {
            // Keep both files read-locked until Civil has completed import (no TOCTOU content change).
            source = new FileStream(selected.Source, FileMode.Open, FileAccess.Read, FileShare.Read);
            original = new FileStream(originalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (source.Length > 64 * 1024 * 1024 || source.Length != original.Length)
                throw new InvalidDataException("Kích thước PKT không khớp bản Autodesk cài đặt hoặc vượt 64 MiB.");
            string hash = Convert.ToHexString(SHA256.HashData(source));
            if (hash != Convert.ToHexString(SHA256.HashData(original)))
                throw new InvalidDataException("SHA256 không khớp PKT Autodesk cài đặt. Không nhập bản sao đã thay đổi.");
            original.Position = 0;
            var entry = ValidatePackage(original, originalPath);
            if (entry.ToolId != selected.ToolId || entry.Name != selected.Name || entry.Member != selected.Member ||
                entry.Units != selected.Units || entry.ClassName != selected.ClassName)
                throw new InvalidDataException("Metadata đã thay đổi sau khi nạp. Hãy nạp lại thư viện.");
            return new ValidatedCatalogPackage(source, original, originalPath, hash, entry);
        }
        catch { original?.Dispose(); source?.Dispose(); throw; }
    }

    public static CatalogEntry ValidatePackage(Stream stream, string path)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > 256) throw new InvalidDataException("PKT quá nhiều thành phần.");
        long total = 0;
        foreach (var member in zip.Entries)
        {
            // Stock packages are flat. Do not let the Civil importer extract nested/traversal paths.
            if (member.FullName.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || member.FullName is "." or "..")
                throw new InvalidDataException("PKT chứa đường dẫn thành phần không được hỗ trợ.");
            total += member.Length;
            if (total > 128 * 1024 * 1024) throw new InvalidDataException("Nội dung PKT vượt 128 MiB.");
        }
        if (zip.Entries.Select(e => e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != zip.Entries.Count)
            throw new InvalidDataException("PKT chứa tên thành phần trùng.");
        var atcs = zip.Entries.Where(e => e.FullName.EndsWith(".atc", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (atcs.Length != 1 || atcs[0].Length > CatalogReader.MaxMetadataBytes)
            throw new InvalidDataException("Chỉ nhập PKT có đúng một ATC nhỏ hơn 8 MiB.");
        using var xml = atcs[0].Open();
        var entries = CatalogReader.ReadAtc(xml, path, atcs[0].FullName);
        if (entries.Count != 1) throw new InvalidDataException("PKT nhiều Tool chưa được hỗ trợ nhập tự động.");
        var entry = entries[0];
        if (entry.ToolId == Guid.Empty) throw new InvalidDataException("Tool ID rỗng/zero: không tự sửa ID hoặc nhập gói này.");
        if (!entry.Units.Equals("m", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Metadata Units không phải m; không suy luận đơn vị từ thư mục Metric.");
        if (string.IsNullOrWhiteSpace(entry.AssemblyName) || !zip.Entries.Any(e => e.FullName == entry.AssemblyName) ||
            !zip.Entries.Any(e => e.FullName == Path.ChangeExtension(atcs[0].FullName, ".xaml")))
            throw new InvalidDataException("PKT không phải gói SAC tự chứa DLL/XAML được hỗ trợ.");
        return entry;
    }

    private static void RejectLinks(string path)
    {
        for (string? current = Path.GetFullPath(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Không nhập qua symbolic link/junction: " + current);
    }

    public void Dispose() { _original.Dispose(); _source.Dispose(); }
}
