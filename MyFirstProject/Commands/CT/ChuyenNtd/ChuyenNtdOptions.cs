using System.Text.RegularExpressions;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed record ChuyenNtdOptions(string Input, string Template, string Output, string Route,
    double East, double North, double Azimuth, bool Local, bool SplitSteps)
{
    public string CadSource { get; init; } = "";
    public string CadHandle { get; init; } = "";
    public bool FullAxis { get; init; }
    public bool VerifyMetres { get; init; }

    public const string TemplateName = "C3D-GT-2024 - Toi uu.dwg";

    // The caller may load a shadow copy; retain the project location at compile time.
    public static string DefaultTemplate([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        foreach (string path in new[] { source, typeof(ChuyenNtdOptions).Assembly.Location })
        {
            if (string.IsNullOrEmpty(path)) continue;
            for (var d = Directory.GetParent(path); d != null; d = d.Parent)
            {
                string file = Path.Combine(d.FullName, "CAD file", TemplateName);
                if (File.Exists(file)) return file;
            }
        }
        return "";
    }

    public NtdModel Prepare(CancellationToken token)
    {
        if (CadSource.Length != 0) throw new InvalidDataException("Cần đọc tim DWG trước khi dựng NTD.");
        CheckPath(Input, ".ntd");
        CheckPath(Template, ".dwg");
        if (!File.Exists(Input) || !File.Exists(Template))
            throw new FileNotFoundException("Kiểm tra lại đường dẫn NTD và DWG mẫu.");
        CheckOutput();
        if (!Regex.IsMatch(Route, @"^[\p{L}\p{M}0-9_ -]{1,64}\z") || string.IsNullOrWhiteSpace(Route))
            throw new InvalidDataException("Tên tuyến: 1–64 chữ, số, dấu cách, gạch dưới hoặc gạch ngang.");
        return NtdCore.Parse(Input, Route.Trim(), Local ? 0 : East, Local ? 0 : North, Local ? 90 : Azimuth, SplitSteps, token);
    }

    public void CheckOutput()
    {
        CheckPath(Output, ".dwg");
        if (!Directory.Exists(Path.GetDirectoryName(Output))) throw new DirectoryNotFoundException("Chọn thư mục đích đã có.");
        if (File.Exists(Output) || Directory.Exists(Output) || File.Exists(Path.ChangeExtension(Output, ".dwl")) ||
            File.Exists(Path.ChangeExtension(Output, ".dwl2")))
            throw new IOException("DWG đích đã tồn tại hoặc đang mở. Hãy chọn tên khác, lệnh không ghi đè.");
    }

    private static void CheckPath(string path, string ext)
    {
        if (!Path.IsPathFullyQualified(path) || !ext.Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || string.IsNullOrEmpty(Path.GetFileNameWithoutExtension(path)))
            throw new InvalidDataException($"Chọn đường dẫn đầy đủ đến tệp {ext}.");
    }
}
