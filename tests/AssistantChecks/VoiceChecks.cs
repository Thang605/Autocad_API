using Civil3D.Assistant;
using Civil3D.Assistant.Host.Voice;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System.Globalization;
using System.Text;

internal static class VoiceChecks
{
    public static async Task AudioSmoke(string root)
    {
        Directory.CreateDirectory(root);
        var engine = new LocalSpeechEngine(new VoiceSettings { Enabled = true });
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        string spoken = "Xin chào. Hãy kiểm tra cao độ của trắc dọc thiết kế trước khi thay đổi bản vẽ.";
        string reply = Path.Combine(root, "reply.wav"), input = Path.Combine(root, "input.wav");
        await engine.SynthesizeAsync(spoken, reply, timeout.Token);
        using (var reader = new WaveFileReader(reply))
        {
            Checks.That(reader.TotalTime.TotalSeconds > 1, "real Vietnamese Piper produces nonempty audio without playback");
            var resampled = new WdlResamplingSampleProvider(reader.ToSampleProvider(), 16000);
            WaveFileWriter.CreateWaveFile16(input, resampled);
        }
        string transcript = await engine.TranscribeAsync(input, timeout.Token);
        Console.WriteLine("VIETNAMESE TRANSCRIPT: " + transcript);
        string normalized = new(transcript.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        normalized = normalized.ToLowerInvariant().Replace('đ', 'd');
        const string expected = "xin chao hay kiem tra cao do cua trac doc thiet ke truoc khi thay doi ban ve";
        string[] words = System.Text.RegularExpressions.Regex.Matches(normalized, @"[a-z0-9]+")
            .Select(m => m.Value).ToArray();
        double errorRate = WordErrorRate(expected.Split(' '), words);
        Console.WriteLine($"Synthetic speech word error rate (ignoring tones/punctuation): {errorRate:P1}");
        Checks.That(normalized.Contains("cao do") && normalized.Contains("thiet ke") && normalized.Contains("thay doi") && errorRate <= 0.25,
            "Vietnamese round trip preserves key meaning within 25 percent word error; technical terms still need review");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { await engine.SynthesizeAsync("Thử hủy", Path.Combine(root, "cancelled.wav"), cancelled.Token); throw new Exception("Cancellation ignored"); }
        catch (OperationCanceledException) { Checks.That(true, "local speech rejects cancellation before launching a child"); }
        Checks.That(!File.Exists(input + ".transcript.txt"), "temporary transcript is removed after recognition");
    }

    private static double WordErrorRate(string[] expected, string[] actual)
    {
        int[,] distance = new int[expected.Length + 1, actual.Length + 1];
        for (int i = 0; i <= expected.Length; i++) distance[i, 0] = i;
        for (int j = 0; j <= actual.Length; j++) distance[0, j] = j;
        for (int i = 1; i <= expected.Length; i++)
            for (int j = 1; j <= actual.Length; j++)
                distance[i, j] = Math.Min(Math.Min(distance[i - 1, j] + 1, distance[i, j - 1] + 1),
                    distance[i - 1, j - 1] + (expected[i - 1] == actual[j - 1] ? 0 : 1));
        return (double)distance[expected.Length, actual.Length] / expected.Length;
    }
}
