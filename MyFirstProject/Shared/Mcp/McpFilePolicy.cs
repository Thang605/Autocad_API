// (C) Copyright 2026 by T27
// Chính sách đường dẫn đọc/ghi file an toàn, ghi tệp nguyên tử (atomic staging) và chống CSV Formula Injection (P0)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyFirstProject.Shared.Mcp
{
    public sealed record McpPathValidationResult(bool Ok, string NormalizedPath, string? ErrorMessage);

    public static class McpFilePolicy
    {
        private static readonly HashSet<string> BlockedWriteExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".dll", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".js", ".jse", ".wsf", ".msi", ".com", ".scr",
            ".lsp", ".fas", ".vlx", ".arx", ".crx", ".dbx", ".mnl", ".cuix", ".pgp", ".rx"
        };

        private static readonly string[] SystemDirectories = BuildSystemDirectories();

        private static string[] BuildSystemDirectories()
        {
            var list = new List<string>();
            void TryAdd(Environment.SpecialFolder folder)
            {
                try
                {
                    string p = Environment.GetFolderPath(folder);
                    if (!string.IsNullOrWhiteSpace(p))
                        list.Add(EnsureTrailingSeparator(Path.GetFullPath(p)));
                }
                catch { }
            }

            TryAdd(Environment.SpecialFolder.Windows);
            TryAdd(Environment.SpecialFolder.System);
            TryAdd(Environment.SpecialFolder.ProgramFiles);
            TryAdd(Environment.SpecialFolder.ProgramFilesX86);
            TryAdd(Environment.SpecialFolder.CommonApplicationData);
            return list.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static IReadOnlyList<string> ParseAllowedRoots(string? envValue)
        {
            if (string.IsNullOrWhiteSpace(envValue))
                return Array.Empty<string>();

            var roots = new List<string>();
            foreach (string raw in envValue.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    roots.Add(EnsureTrailingSeparator(Path.GetFullPath(raw)));
                }
                catch { }
            }
            return roots;
        }

        public static McpPathValidationResult ValidateOutputPath(
            string? rawPath,
            IReadOnlyCollection<string>? allowedExtensions,
            IReadOnlyCollection<string>? allowedRoots = null)
        {
            McpPathValidationResult baseCheck = ValidateCommonPath(rawPath, allowedExtensions, allowedRoots, isWrite: true);
            if (!baseCheck.Ok) return baseCheck;

            string full = baseCheck.NormalizedPath;
            string ext = Path.GetExtension(full);
            if (BlockedWriteExtensions.Contains(ext))
            {
                return new(false, "", $"Từ chối ghi file có phần mở rộng thực thi/autoload bị cấm: '{ext}'.");
            }

            foreach (string sysDir in SystemDirectories)
            {
                if (full.StartsWith(sysDir, StringComparison.OrdinalIgnoreCase))
                {
                    return new(false, "", $"Từ chối ghi file vào thư mục hệ thống Windows: '{full}'.");
                }
            }

            return baseCheck;
        }

        public static McpPathValidationResult ValidateInputPath(
            string? rawPath,
            IReadOnlyCollection<string>? allowedExtensions,
            IReadOnlyCollection<string>? allowedRoots = null)
        {
            return ValidateCommonPath(rawPath, allowedExtensions, allowedRoots, isWrite: false);
        }

        private static McpPathValidationResult ValidateCommonPath(
            string? rawPath,
            IReadOnlyCollection<string>? allowedExtensions,
            IReadOnlyCollection<string>? allowedRoots,
            bool isWrite)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return new(false, "", "Đường dẫn file không được để trống.");

            foreach (char ch in rawPath)
            {
                if (ch < 0x20)
                    return new(false, "", "Đường dẫn chứa ký tự điều khiển không hợp lệ.");
            }

            string rawNoLead = rawPath.TrimStart(' ');
            if (isWrite && (rawNoLead.EndsWith('.') || rawNoLead.EndsWith(' ')))
                return new(false, "", $"Tên file ghi không được kết thúc bằng dấu chấm hoặc khoảng trắng: '{rawNoLead}'.");

            string trimmed = rawPath.Trim();

            // Chặn NTFS Alternate Data Stream (dấu ':' xuất hiện sau ký tự ổ đĩa C:)
            int colonIdx = trimmed.IndexOf(':');
            if (colonIdx >= 0)
            {
                bool isWindowsDrive = colonIdx == 1 && char.IsLetter(trimmed[0]);
                if (!isWindowsDrive || trimmed.IndexOf(':', 2) >= 0)
                    return new(false, "", $"Đường dẫn chứa dấu ':' (ADS/stream) không hợp lệ: '{trimmed}'.");
            }

            string fileName = Path.GetFileName(trimmed);
            if (string.IsNullOrWhiteSpace(fileName))
                return new(false, "", "Đường dẫn không có tên file hợp lệ.");

            if (isWrite && (fileName.EndsWith('.') || fileName.EndsWith(' ')))
                return new(false, "", $"Tên file ghi không được kết thúc bằng dấu chấm hoặc khoảng trắng: '{fileName}'.");

            string full;
            try
            {
                full = Path.GetFullPath(trimmed);
            }
            catch (Exception ex)
            {
                return new(false, "", $"Đường dẫn không hợp lệ: {ex.Message}");
            }

            bool isUnc = full.StartsWith(@"\\", StringComparison.Ordinal);
            if (allowedRoots != null && allowedRoots.Count > 0)
            {
                bool insideAllowed = false;
                foreach (string root in allowedRoots)
                {
                    string normRoot = EnsureTrailingSeparator(Path.GetFullPath(root));
                    if (full.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        insideAllowed = true;
                        break;
                    }
                }
                if (!insideAllowed)
                {
                    return new(false, "", $"Đường dẫn '{full}' nằm ngoài các thư mục được phép (AUTOCAD_MCP_ALLOWED_PATHS).");
                }
            }
            else if (isUnc)
            {
                return new(false, "", $"Từ chối đường dẫn mạng UNC '{full}' khi chưa được cấp phép tường minh trong AUTOCAD_MCP_ALLOWED_PATHS.");
            }

            if (allowedExtensions != null && allowedExtensions.Count > 0)
            {
                string ext = Path.GetExtension(full);
                if (!allowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
                {
                    return new(false, "", $"Phần mở rộng '{ext}' không nằm trong danh sách cho phép ({string.Join(", ", allowedExtensions)}).");
                }
            }

            return new(true, full, null);
        }

        /// <summary>
        /// Ghi nội dung text theo cơ chế staging file tạm cùng thư mục rồi thay thế nguyên tử.
        /// Nếu lỗi xảy ra giữa chừng, file đích cũ (nếu có) vẫn còn nguyên vẹn.
        /// </summary>
        public static void WriteTextAtomic(string targetPath, string content, Encoding encoding)
        {
            string fullTarget = Path.GetFullPath(targetPath);
            string dir = Path.GetDirectoryName(fullTarget) ?? throw new ArgumentException("Không xác định được thư mục đích.", nameof(targetPath));
            Directory.CreateDirectory(dir);

            string tmpPath = Path.Combine(dir, $".{Path.GetFileName(fullTarget)}.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(fs, encoding))
                {
                    writer.Write(content);
                    writer.Flush();
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(fullTarget))
                {
                    File.Replace(tmpPath, fullTarget, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tmpPath, fullTarget);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tmpPath))
                        File.Delete(tmpPath);
                }
                catch { }
            }
        }

        /// <summary>
        /// Chống CSV Formula Injection (=, +, -, @, Tab, CR ở đầu ô chuỗi) và escape chuẩn RFC 4180.
        /// </summary>
        public static string EscapeCsvCell(string? value)
        {
            string s = value ?? "";
            if (s.Length > 0)
            {
                char first = s[0];
                if (first == '=' || first == '+' || first == '-' || first == '@' || first == '\t' || first == '\r')
                {
                    s = "'" + s;
                }
            }

            bool mustQuote = s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r');
            if (!mustQuote) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        private static string EnsureTrailingSeparator(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            char last = path[path.Length - 1];
            if (last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar)
                return path;
            return path + Path.DirectorySeparatorChar;
        }
    }
}
