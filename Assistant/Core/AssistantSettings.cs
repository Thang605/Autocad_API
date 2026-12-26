using System.Text.Json;

namespace Civil3D.Assistant;

public sealed class AssistantSettings
{
    public string Provider { get; set; } = ""; // "" = OpenAI-compatible; "anthropic" = Claude; "antigravity" = CLI qua ACP
    public string Endpoint { get; set; } = "";
    public string Model { get; set; } = "";
    public string ReasoningEffort { get; set; } = "medium";
    public int ProviderTimeoutSeconds { get; set; } = 300;
    public string HostPath { get; set; } = "";
    public string ApiKeyEnvironmentVariable { get; set; } = "CIVIL3D_AI_API_KEY";
    public string[] LibraryRoots { get; set; } = [];
    public int MaxSteps { get; set; } = 12;
    public VoiceSettings Voice { get; set; } = new();
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Civil3D_Tools_AI", "settings.json");

    public void Validate(bool requireProvider = true)
    {
        if (Voice == null) throw new InvalidOperationException("Cấu hình voice không hợp lệ.");
        Voice.Validate();
        if (Provider != "antigravity" && (requireProvider || Endpoint.Length > 0))
        {
            if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri) ||
                !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)) ||
                uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new InvalidOperationException("Endpoint phải là HTTPS (hoặc HTTP localhost), không chứa khóa hay query.");
            if (string.IsNullOrWhiteSpace(Model))
                throw new InvalidOperationException("Chưa cấu hình model AI.");
        }
        if (MaxSteps is < 1 or > 30) throw new InvalidOperationException("Số bước phải từ 1 đến 30.");
        if (Provider is not ("" or "anthropic" or "antigravity")) throw new InvalidOperationException("Bộ xử lý AI không được hỗ trợ.");
        ValidateReasoningEffort(ReasoningEffort);
        if (ProviderTimeoutSeconds is < 30 or > 1800)
            throw new InvalidOperationException("Thời gian chờ AI phải từ 30 đến 1800 giây.");
        if (ApiKeyEnvironmentVariable.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_')))
            throw new InvalidOperationException("Tên biến môi trường API key không hợp lệ.");
        if (HostPath.Length > 0 && (!Path.IsPathFullyQualified(HostPath) || !File.Exists(HostPath)))
            throw new InvalidOperationException("Đường dẫn Assistant Host phải là file có thật, dùng đường dẫn tuyệt đối.");
        foreach (string path in LibraryRoots)
            if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path) ||
                Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) == Path.GetPathRoot(path)?.TrimEnd(Path.DirectorySeparatorChar) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Thư mục tài liệu phải tồn tại và có đường dẫn tuyệt đối.");
    }

    public static void ValidateReasoningEffort(string effort)
    {
        if (effort is not ("" or "auto" or "minimal" or "low" or "medium" or "high" or "xhigh" or "max"))
            throw new InvalidOperationException("Mức suy luận không hợp lệ.");
    }

    public static AssistantSettings Load(string? path = null) =>
        File.Exists(path ?? DefaultPath)
            ? JsonSerializer.Deserialize<AssistantSettings>(File.ReadAllText(path ?? DefaultPath))
                ?? throw new InvalidOperationException("Cấu hình AI rỗng.")
            : new();

    public void Save(string? path = null)
    {
        Validate(requireProvider: false);
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
