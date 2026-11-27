using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace MyFirstProject.Shared.Civil.Catalogs;

/// <summary>Bounded, read-only metadata reader. Never extracts packages or instantiates XAML/DLLs.</summary>
public static class CatalogReader
{
    public const long MaxMetadataBytes = 8 * 1024 * 1024;
    private const int MaxFiles = 4000;

    public static CatalogSnapshot Load(string root, CancellationToken token = default)
    {
        root = Path.GetFullPath(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Không tìm thấy thư mục tài nguyên enu.");
        var result = new CatalogSnapshot();
        int count = 0;
        foreach (string folder in new[] { "Subassemblies", "XamlSubassemblies" })
        {
            string path = Path.Combine(root, folder);
            if (!Directory.Exists(path)) continue;
            foreach (string file in EnumerateSafe(path, result.Warnings, token))
            {
                token.ThrowIfCancellationRequested();
                if (++count > MaxFiles) { result.Warnings.Add("Đã đạt giới hạn 4000 file; chọn thư mục enu hẹp hơn."); break; }
                try
                {
                    string ext = Path.GetExtension(file);
                    if (ext.Equals(".pkt", StringComparison.OrdinalIgnoreCase)) ReadPackage(file, result);
                    else if (ext.Equals(".atc", StringComparison.OrdinalIgnoreCase))
                    {
                        using var stream = OpenBounded(file);
                        result.Entries.AddRange(ReadAtc(stream, file, ""));
                    }
                }
                catch (Exception ex) when (IsDataError(ex)) { result.Warnings.Add($"{file}: {ex.Message}"); }
            }
        }
        foreach (string file in new[] { Path.Combine(root, "C3DStockSubassemblyScripts.codes"),
            Path.Combine(root, "Subassemblies", "C3DStandardSubassemblyCodes.csv") })
        {
            if (!File.Exists(file)) continue;
            try { ReadCodes(file, result.Codes); }
            catch (Exception ex) when (IsDataError(ex)) { result.Warnings.Add($"{file}: {ex.Message}"); }
        }
        if (result.Entries.Count == 0) result.Warnings.Add("Không có PKT/ATC. Chọn enu chứa Subassemblies hoặc XamlSubassemblies.");
        return result;
    }

    private static IEnumerable<string> EnumerateSafe(string folder, List<string> warnings, CancellationToken token, int depth = 0)
    {
        token.ThrowIfCancellationRequested();
        if (depth > 8) { warnings.Add($"{folder}: bỏ qua nhánh vượt quá 8 cấp."); yield break; }
        string[] files, children;
        try
        {
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) yield break;
            files = Directory.GetFiles(folder);
            children = Directory.GetDirectories(folder);
        }
        catch (Exception ex) when (IsDataError(ex))
        {
            warnings.Add($"{folder}: {ex.Message}");
            yield break;
        }
        foreach (string file in files)
        {
            token.ThrowIfCancellationRequested();
            bool readable;
            try { readable = (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0; }
            catch (Exception ex) when (IsDataError(ex)) { warnings.Add($"{file}: {ex.Message}"); continue; }
            if (readable) yield return file;
        }
        foreach (string child in children)
            foreach (string file in EnumerateSafe(child, warnings, token, depth + 1)) yield return file;
    }

    private static FileStream OpenBounded(string file)
    {
        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Không đọc liên kết tài nguyên.");
        if (new FileInfo(file).Length > MaxMetadataBytes) throw new InvalidDataException("Metadata vượt giới hạn 8 MiB.");
        return File.OpenRead(file);
    }

    private static XDocument ReadXml(Stream stream)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            MaxCharactersInDocument = MaxMetadataBytes, MaxCharactersFromEntities = 1024
        });
        return XDocument.Load(reader);
    }

    private static void ReadPackage(string file, CatalogSnapshot result)
    {
        if (new FileInfo(file).Length > 64 * 1024 * 1024) throw new InvalidDataException("PKT vượt 64 MiB.");
        using var zip = ZipFile.OpenRead(file);
        if (zip.Entries.Count > 256) throw new InvalidDataException("PKT vượt 256 thành phần.");
        var atcs = zip.Entries.Where(e => e.FullName.EndsWith(".atc", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (atcs.Length == 0) throw new InvalidDataException("PKT không có ATC.");
        long total = 0;
        foreach (var entry in atcs)
        {
            total += entry.Length;
            if (total > MaxMetadataBytes) throw new InvalidDataException("ATC trong PKT vượt 8 MiB.");
            using var stream = entry.Open();
            result.Entries.AddRange(ReadAtc(stream, file, entry.FullName));
        }
    }

    public static IReadOnlyList<CatalogEntry> ReadAtc(Stream stream, string source, string member)
    {
        var doc = ReadXml(stream);
        var entries = new List<CatalogEntry>();
        foreach (var tool in doc.Descendants().Where(e => e.Name.LocalName == "Tool"))
        {
            XElement? Child(XElement? e, string name) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == name);
            var props = Child(tool, "Properties");
            var data = Child(tool, "Data");
            var sub = Child(data, "AeccDbSubassembly");
            if (sub == null) continue;
            var dotnet = Child(sub, "DotNetClass");
            var parameters = Child(sub, "Params")?.Elements().Select(p => new CatalogParameter(
                p.Name.LocalName, (string?)p.Attribute("DisplayName") ?? p.Name.LocalName,
                (string?)p.Attribute("DataType") ?? "", string.Concat(p.Nodes().OfType<XText>().Select(t => t.Value)).Trim(),
                (string?)p.Attribute("Description") ?? "", string.Join("; ", Child(p, "Enum")?.Elements().Select(e =>
                    $"{(string?)e.Attribute("DisplayName") ?? e.Name.LocalName} = {e.Value}") ?? Array.Empty<string>()))).ToArray()
                ?? Array.Empty<CatalogParameter>();
            var itemName = Child(props, "ItemName");
            string name = !string.IsNullOrWhiteSpace(itemName?.Value) ? itemName.Value :
                (string?)itemName?.Attribute("resource") ?? (string?)tool.Attribute("Name") ?? dotnet?.Value ?? "(không tên)";
            var description = Child(props, "Description");
            string descriptionText = description?.Value ?? "";
            if (string.IsNullOrWhiteSpace(descriptionText) && description?.Attribute("resource") is { } resource)
                descriptionText = "Tham chiếu resource: " + resource.Value + " (không nạp DLL resource)";
            entries.Add(new CatalogEntry(name, descriptionText, Child(data, "Units")?.Value ?? "Không rõ",
                source, member, dotnet?.Value ?? "", (string?)dotnet?.Attribute("Assembly") ?? "", parameters)
            {
                ToolId = Guid.TryParse((string?)Child(tool, "ItemID")?.Attribute("idValue"), out var id) ? id : Guid.Empty
            });
        }
        return entries;
    }

    public static IReadOnlyList<string> ReadXamlCodes(CatalogEntry entry)
    {
        // These are source expressions, NOT evaluated codes or guaranteed Corridor output.
        XDocument? doc = null;
        string stem = Path.GetFileNameWithoutExtension(entry.Member.Length > 0 ? entry.Member : entry.Source);
        if (entry.Kind == "PKT")
        {
            if (new FileInfo(entry.Source).Length > 64 * 1024 * 1024) throw new InvalidDataException("PKT vượt 64 MiB.");
            using var zip = ZipFile.OpenRead(entry.Source);
            if (zip.Entries.Count > 256) throw new InvalidDataException("PKT vượt 256 thành phần.");
            var xaml = zip.Entries.FirstOrDefault(e => Path.GetFileName(e.FullName).Equals(stem + ".xaml", StringComparison.OrdinalIgnoreCase));
            if (xaml == null) return Array.Empty<string>();
            if (xaml.Length > MaxMetadataBytes) throw new InvalidDataException("XAML vượt 8 MiB.");
            using var stream = xaml.Open();
            doc = ReadXml(stream);
        }
        else
        {
            string file = Path.ChangeExtension(entry.Source, ".xaml");
            if (!File.Exists(file)) return Array.Empty<string>();
            using var stream = OpenBounded(file);
            doc = ReadXml(stream);
        }
        var attributes = doc.Descendants().Attributes().Where(a => a.Name.LocalName.EndsWith("Codes", StringComparison.Ordinal)
                && a.Value != "{x:Null}" && !string.IsNullOrWhiteSpace(a.Value))
            .Select(a => $"{a.Name.LocalName}: {a.Value}");
        var elements = doc.Descendants().Where(e => e.Name.LocalName.EndsWith("Codes", StringComparison.Ordinal))
            .SelectMany(e => e.Descendants().Where(v => !v.HasElements && !string.IsNullOrWhiteSpace(v.Value))
                .Select(v => $"{e.Name.LocalName}: {v.Value.Trim()}"));
        return attributes.Concat(elements).Distinct(StringComparer.Ordinal).OrderBy(s => s).ToArray();
    }

    private static void ReadCodes(string file, List<CatalogCode> codes)
    {
        using var stream = OpenBounded(file);
        using var reader = new StreamReader(stream);
        bool stock = file.EndsWith(".codes", StringComparison.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//", StringComparison.Ordinal)) continue;
            var fields = ParseCsvLine(line);
            if (stock && fields.Count >= 4) codes.Add(new(fields[1], fields[2], fields[3], Path.GetFileName(file)));
            else if (!stock && fields.Count >= 5)
                codes.Add(new(fields[0], fields[0], $"Cờ CSV gốc: {fields[1]}, {fields[2]}, {fields[3]}; kiểu: {fields[4]}", Path.GetFileName(file)));
        }
    }

    public static IReadOnlyList<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var value = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { value.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted) { fields.Add(value.ToString()); value.Clear(); }
            else value.Append(c);
        }
        if (quoted) throw new InvalidDataException("CSV có dấu nháy chưa đóng.");
        fields.Add(value.ToString());
        return fields;
    }

    private static bool IsDataError(Exception ex) => ex is IOException or UnauthorizedAccessException or XmlException or InvalidDataException;
}
