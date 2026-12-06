using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Civil3D.Assistant;

namespace MyFirstProject.Assistant;

internal sealed class AssistantProcess(string settingsPath) : IDisposable
{
    private Process? _process;
    private readonly SemaphoreSlim _write = new(1, 1);
    public event Action<JsonObject>? Received;

    public void Start()
    {
        if (_process != null) return;
        string path = LocateHost();
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(path)!
        };
        start.ArgumentList.Add("--assistant"); start.ArgumentList.Add("--pid");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add("--settings"); start.ArgumentList.Add(settingsPath);
        _process = Process.Start(start) ?? throw new InvalidOperationException("Không mở được Assistant Host.");
        _ = ReadAsync(_process);
        _ = _process.StandardError.ReadToEndAsync();
    }

    public async Task SendAsync(JsonObject request)
    {
        Start();
        await _write.WaitAsync();
        try
        {
            if (_process == null || _process.HasExited) throw new InvalidOperationException("Host đã dừng. Bấm Kết nối lại.");
            await _process.StandardInput.WriteLineAsync(request.ToJsonString());
            await _process.StandardInput.FlushAsync();
        }
        finally { _write.Release(); }
    }

    private async Task ReadAsync(Process process)
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
                Received?.Invoke(JsonData.Object(line));
            Received?.Invoke(new() { ["type"] = "disconnected", ["text"] = "Bộ điều phối đã dừng. Kết nối lại và đối soát thao tác đang chờ." });
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or System.Text.Json.JsonException) { }
    }

    private string LocateHost()
    {
        string configured = AssistantSettings.Load(settingsPath).HostPath;
        if (configured.Length > 0 && File.Exists(configured)) return configured;
        Assembly assembly = typeof(AssistantProcess).Assembly;
        string beside = Path.Combine(Path.GetDirectoryName(assembly.Location)!, "AssistantHost", "Civil3D.Assistant.Host.exe");
        if (File.Exists(beside)) return beside;
        string? built = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "Civil3DAssistantHost")?.Value;
        if (!string.IsNullOrEmpty(built) && File.Exists(built)) return built;
        throw new FileNotFoundException("Chưa có Assistant Host. Build bằng BuildProject.ps1 hoặc cấu hình đường dẫn host.");
    }

    public void Dispose()
    {
        Process? process = _process; _process = null; Received = null;
        if (process == null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                if (!process.HasExited)
                {
                    await process.StandardInput.WriteLineAsync("{\"action\":\"cancel\"}");
                    process.StandardInput.Close();
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                    try { await process.WaitForExitAsync(timeout.Token); }
                    catch (OperationCanceledException) { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        });
    }
}
