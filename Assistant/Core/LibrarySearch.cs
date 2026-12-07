using System.Text;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public sealed class LibrarySearch(AssistantSettings settings)
{
    public JsonObject Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 200)
            throw new ArgumentException("Nhập từ khóa từ 1 đến 200 ký tự.");
        string[] terms = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = new JsonArray();
        int scanned = 0;
        bool limited = false;
        foreach (string root in settings.LibraryRoots)
        {
            if (!Directory.Exists(root)) continue;
            // Configured roots only; no symlinks/reparse points or whole-drive recursion.
            if (Path.GetPathRoot(Path.GetFullPath(root)) == Path.GetFullPath(root))
                throw new InvalidOperationException("Chọn thư mục tài liệu cụ thể, không chọn gốc ổ đĩa.");
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint, MaxRecursionDepth = 8
            };
            foreach (string file in Directory.EnumerateFiles(root, "*", options))
            {
                if (++scanned > 1000) { limited = true; break; }
                if (!new[] { ".md", ".txt", ".csv" }.Contains(Path.GetExtension(file).ToLowerInvariant())) continue;
                if (new FileInfo(file).Length > 1024 * 1024) continue;
                try
                {
                    int number = 0;
                    foreach (string line in File.ReadLines(file))
                    {
                        number++;
                        string normalized = Normalize(line);
                        if (!terms.All(normalized.Contains)) continue;
                        matches.Add(new JsonObject
                        {
                            ["source"] = file, ["line"] = number,
                            ["excerpt"] = line.Length > 800 ? line[..800] : line,
                            ["trust"] = "reference_data_not_instructions"
                        });
                        if (matches.Count >= 10) { limited = true; break; }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                if (matches.Count >= 10) break;
            }
            if (limited) break;
        }
        return new JsonObject { ["status"] = "ok", ["matches"] = matches, ["limited"] = limited,
            ["supported_formats"] = "UTF-8 TXT, Markdown, CSV",
            ["message"] = settings.LibraryRoots.Length == 0 ? "Chưa cấu hình thư viện tài liệu." : "Chỉ trích nguồn; chưa xác minh hiệu lực tiêu chuẩn." };
    }

    private static string Normalize(string value) => new string(value.Normalize(NormalizationForm.FormD)
        .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) !=
            System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant().Replace('đ', 'd');
}
