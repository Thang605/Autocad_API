using System;
using System.IO;

namespace MyFirstProject.Shared.Cad;

/// <summary>Đường dẫn Windows thông thường, không chấp nhận namespace thiết bị hoặc chuyển hướng.</summary>
public static class OutputPaths
{
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();

    public static string Child(string root, string relative)
    {
        string folder = CheckedPath(root, directory: true);
        ArgumentException.ThrowIfNullOrWhiteSpace(relative);
        if (Path.IsPathRooted(relative)) throw new ArgumentException($"Cần đường dẫn tương đối: {relative}");
        foreach (string part in relative.Split('\\', '/')) CheckName(part);

        string child = Path.GetFullPath(Path.Combine(folder, relative));
        string boundary = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        if (!child.StartsWith(boundary, StringComparison.OrdinalIgnoreCase) || child.Length == boundary.Length)
            throw new IOException($"Đường dẫn ra ngoài thư mục {folder}: {relative}");
        return CheckedPath(child);
    }

    /// <summary>Kiểm tra lại ngay trước khi ghi. Vẫn phải dùng CreateNew hoặc Move không ghi đè.</summary>
    public static void RequireNew(string fullPath)
    {
        string path = CheckedPath(fullPath);
        RequireUnlocked(path);
        if (Attributes(path) != null) throw new IOException($"Đích đã tồn tại: {path}");
    }

    internal static void RequireUnlocked(string path)
    {
        if (IsLockFile(path)) throw new IOException($"Không dùng tệp khóa: {path}");
        if (!Path.GetExtension(path).Equals(".dwg", StringComparison.OrdinalIgnoreCase)) return;
        foreach (string extension in new[] { ".dwl", ".dwl2" })
        {
            string sidecar = Path.ChangeExtension(path, extension);
            if (Attributes(sidecar) != null) throw new IOException($"Bản vẽ có tệp khóa: {sidecar}");
        }
    }

    internal static bool IsLockFile(string path) => path.EndsWith(".dwl", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".dwl2", StringComparison.OrdinalIgnoreCase);

    internal static void CheckName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 255 || name.EndsWith('.') || name.EndsWith(' ') || name.IndexOfAny(Invalid) >= 0)
            throw new ArgumentException($"Tên tệp hoặc thư mục không hợp lệ: «{name}»");
        string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "NUL" or "AUX" or "CONIN$" or "CONOUT$" or "CLOCK$" ||
            (stem.Length == 4 && (stem[..3] is "COM" or "LPT") && "0123456789¹²³".Contains(stem[3])))
            throw new ArgumentException($"Tên dành riêng cho thiết bị: {name}");
    }

    internal static string CheckedPath(string path, bool directory = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = path.Replace('/', '\\');
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            path.StartsWith(@"\\.\", StringComparison.Ordinal) || (!directory && Path.EndsInDirectorySeparator(path)))
            throw new ArgumentException($"Cần đường dẫn đầy đủ hợp lệ: {path}");

        string volume = Path.GetPathRoot(path)!;
        if (volume.StartsWith(@"\\", StringComparison.Ordinal))
        {
            string[] parts = volume[2..].TrimEnd('\\').Split('\\');
            if (parts.Length != 2) throw new ArgumentException($"Thiếu tên thư mục chia sẻ: {volume}");
            foreach (string part in parts) CheckName(part);
        }
        // Kiểm tra tên TRƯỚC GetFullPath để không làm mất dấu chấm, khoảng trắng hoặc '..'.
        var segments = path[volume.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in segments) CheckName(part);
        string current = volume;
        for (int i = 0; i < segments.Length; i++)
        {
            current = Path.Combine(current, segments[i]);
            var attributes = Attributes(current);
            if (attributes == null) break;
            bool isDirectory = attributes.Value.HasFlag(FileAttributes.Directory);
            if (attributes.Value.HasFlag(FileAttributes.ReparsePoint))
            {
                // OneDrive/Dropbox có thể đánh dấu đồng bộ bằng ReparsePoint mà không đổi đích.
                FileSystemInfo entry = isDirectory ? new DirectoryInfo(current) : new FileInfo(current);
                if (entry.LinkTarget != null) throw new IOException($"Không dùng liên kết chuyển hướng: {current}");
            }
            if (!isDirectory && (directory || i < segments.Length - 1))
                throw new IOException($"Có tệp chắn đường dẫn thư mục: {current}");
        }
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }
}
