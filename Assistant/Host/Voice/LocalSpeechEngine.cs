using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Civil3D.Assistant.Host.Voice;

/// <summary>Only local CLI inference; stdout/stderr never enter the assistant protocol.</summary>
public sealed class LocalSpeechEngine(VoiceSettings settings)
{
    public async Task<string> TranscribeAsync(string wavePath, CancellationToken ct)
    {
        settings.RequireInstalled();
        string prefix = wavePath + ".transcript";
        try
        {
            await RunAsync(settings.WhisperExecutable,
                ["-m", settings.WhisperModel, "-f", wavePath, "-l", "vi", "-nt", "-otxt", "-of", prefix,
                 "--prompt", "Từ vựng: Civil 3D, trắc dọc, trắc ngang, cao độ, lý trình, tuyến, mặt, corridor, bản vẽ.",
                 "-t", Math.Clamp(Environment.ProcessorCount / 2, 1, 8).ToString()], null, ct);
            string text = (await File.ReadAllTextAsync(prefix + ".txt", ct)).Trim();
            if (string.IsNullOrWhiteSpace(text) || text.Length > 12000)
                throw new InvalidOperationException("Chưa nhận được lời nói rõ ràng. Bấm Nói và thử lại.");
            return text;
        }
        finally { if (File.Exists(prefix + ".txt")) File.Delete(prefix + ".txt"); }
    }

    public async Task SynthesizeAsync(string text, string outputWave, CancellationToken ct)
    {
        settings.RequireInstalled();
        text = SpeechText(text);
        if (text.Length == 0) throw new InvalidOperationException("Không có nội dung để đọc.");
        await RunAsync(settings.PiperExecutable, ["--model", settings.PiperModel, "--output_file", outputWave], text, ct);
        if (!File.Exists(outputWave) || new FileInfo(outputWave).Length <= 44)
            throw new InvalidOperationException("Bộ giọng đọc chưa tạo được âm thanh.");
    }

    public static string SpeechText(string text)
    {
        text = Regex.Replace(text, @"```[\s\S]*?```", " ");
        text = Regex.Replace(text, @"https?://\S+", " ");
        text = Regex.Replace(text, @"[\[\]`*_#|]", " ");
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length <= 1200 ? text : text[..1200] + ". Xem phần còn lại trong hội thoại.";
    }

    private static async Task RunAsync(string executable, string[] arguments, string? input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable)!,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in arguments) start.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Không mở được bộ xử lý giọng nói.");
        Task output = DrainAsync(process.StandardOutput), errors = DrainAsync(process.StandardError);
        try
        {
            if (input != null) await process.StandardInput.WriteLineAsync(input.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(output, errors);
            if (process.ExitCode != 0) throw new InvalidOperationException("Bộ xử lý giọng nói không hoàn tất. Kiểm tra gói đã cài và tệp model.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new TimeoutException("Xử lý giọng nói quá thời gian. Thử nói câu ngắn hơn."); }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            await Task.WhenAll(output, errors);
        }
    }

    private static async Task DrainAsync(StreamReader reader)
    {
        char[] buffer = new char[2048];
        while (await reader.ReadAsync(buffer) > 0) { }
    }
}
