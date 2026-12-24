using System.Diagnostics;
using System.Text;

namespace Civil3D.Assistant;

/// <summary>Chỉ chạy CLI chính thức theo đường dẫn tuyệt đối. Đăng nhập thuộc CLI, không đọc thông tin tài khoản.</summary>
public static class AntigravityCli
{
    private static string Find()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string path = Path.Combine(local, "agy", "bin", "agy.exe");
        if (Path.IsPathFullyQualified(path) && File.Exists(path)) return path;
        throw new FileNotFoundException("Chưa tìm thấy Antigravity CLI trong %LOCALAPPDATA%\\agy\\bin. Cài CLI chính thức của Google rồi thử lại.");
    }

    private static ProcessStartInfo Command(string verb, bool interactive = false)
    {
        var start = new ProcessStartInfo(Find())
        {
            UseShellExecute = false, CreateNoWindow = !interactive,
            RedirectStandardOutput = !interactive, RedirectStandardError = !interactive,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };
        start.ArgumentList.Add(verb);
        foreach (string key in start.Environment.Keys.Where(k => k.EndsWith("_API_KEY", StringComparison.OrdinalIgnoreCase)
            || k.StartsWith("ANTIGRAVITY_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        return start;
    }

    public static void Login(string keyVariable = "")
    {
        var start = Command("login", interactive: true);
        if (keyVariable.Length != 0) start.Environment.Remove(keyVariable);
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Không mở được cửa sổ đăng nhập Antigravity.");
    }

    public static async Task<bool> IsLoggedInAsync(CancellationToken ct, string keyVariable = "")
    {
        var start = Command("login");
        if (keyVariable.Length != 0) start.Environment.Remove(keyVariable);
        start.ArgumentList.Add("--status");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Không mở được Antigravity CLI.");
        try
        {
            await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
                process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
                process.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
            return process.ExitCode switch
            {
                0 => true,
                1 => false,
                _ => throw new InvalidOperationException("Không kiểm tra được đăng nhập. Hãy cập nhật Antigravity CLI.")
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new TimeoutException("Hết thời gian kiểm tra đăng nhập Antigravity."); }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }

    public static ProcessStartInfo Acp(string directory, string keyVariable)
    {
        var start = Command("acp");
        if (keyVariable.Length != 0) start.Environment.Remove(keyVariable);
        start.ArgumentList.Add("--include-default-customizations=false");
        start.ArgumentList.Add("--sandbox");
        start.WorkingDirectory = directory;
        start.RedirectStandardInput = true;
        start.StandardInputEncoding = new UTF8Encoding(false);
        start.StandardOutputEncoding = Encoding.UTF8;
        return start;
    }
}
