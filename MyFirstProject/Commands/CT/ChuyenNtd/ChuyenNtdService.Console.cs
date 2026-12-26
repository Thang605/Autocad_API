using System.Diagnostics;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using AC = Autodesk.AutoCAD.DatabaseServices;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

/// <summary>Chỉ được chạy cho bản sao trong Core Console của lệnh NTD.</summary>
internal sealed partial class NtdDrawing(Database db, Transaction tr, NtdJob job)
{
    private readonly CivilDocument _civil = CivilDocument.GetCivilDocument(db);
    private readonly NtdModel _data = job.Model;
    private readonly bool _local = job.Local;
    private BlockTableRecord _space = null!;
    private ObjectId _text;
    private T Open<T>(ObjectId id) where T : AC.DBObject => (T)tr.GetObject(id, OpenMode.ForWrite);
    private static Point3d Pt(double[] p) => new(p[0], p[1], p[2]);
    private static Point2d XY(double[] p) => new(p[0], p[1]);
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    internal static bool IsChild => Environment.GetEnvironmentVariable(ChuyenNtdService.JobKey) != null &&
        string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "accoreconsole", StringComparison.OrdinalIgnoreCase);

    internal static void RunChild()
    {
        string dll = Environment.GetEnvironmentVariable(ChuyenNtdService.AssemblyKey) ?? "";
        if (!string.Equals(dll, typeof(NtdDrawing).Assembly.Location.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)) return;
        string script = Environment.GetEnvironmentVariable(ChuyenNtdService.JobKey)!;
        string phase = Path.GetFileNameWithoutExtension(script);
        if (phase is not ("axis" or "template" or "build" or "layout" or "review")) return;
        var dir = new DirectoryInfo(Path.GetDirectoryName(script)!);
        if (!dir.Name.StartsWith("CivilNTD-", StringComparison.Ordinal) ||
            !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), dir.Parent?.FullName, StringComparison.OrdinalIgnoreCase)) return;
        string result = Path.Combine(dir.FullName, phase + ".result");
        if (File.Exists(result)) return;
        try
        {
            var database = Application.DocumentManager.MdiActiveDocument.Database;
            var path = Path.Combine(dir.FullName, phase == "axis" ? "axis.dwg" : phase == "review" ? "review.dwg" : "build.dwg");
            Require(path.Equals(database.Filename, StringComparison.OrdinalIgnoreCase), "Sai bản sao đang mở.");
            if (phase == "axis")
            {
                ReadCadAxis(database, dir.FullName);
                File.WriteAllText(result, "OK");
                return;
            }
            var input = JsonSerializer.Deserialize<NtdJob>(File.ReadAllText(Path.Combine(dir.FullName, "input.json")))!;
            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                var drawing = new NtdDrawing(database, transaction, input);
                drawing.ProcessPhase(phase, dir.FullName);
                if (phase is "build" or "layout") transaction.Commit();
                else transaction.Abort(); // Không lưu thay đổi khi đọc mẫu hoặc đối soát.
            }
            File.WriteAllText(result, "OK");
        }
        catch (Exception ex)
        {
            File.WriteAllText(result, ex.GetBaseException().Message + "\n" + ex.StackTrace?.Split('\n').FirstOrDefault());
        }
    }

    private void ProcessPhase(string phase, string dir)
    {
        var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        _space = Open<BlockTableRecord>(table[BlockTableRecord.ModelSpace]);
        string zone = _civil.Settings.DrawingSettings.UnitZoneSettings.CoordinateSystemCode?.Trim() ?? "";
        Require(!_local || zone is "" or ".",
            $"Mẫu gán hệ tọa độ {zone}. Không dùng tọa độ cục bộ; hãy nhập vị trí thật hoặc chọn mẫu chưa gán hệ.");
        if (_data.CadZone is { Length: > 0 } sourceZone && sourceZone != "." && zone is not ("" or "."))
            Require(string.Equals(zone, sourceZone, StringComparison.OrdinalIgnoreCase), $"Khác hệ tọa độ CAD ({sourceZone}) và mẫu ({zone}).");
        string styles = Path.Combine(dir, "styles.json");
        if (phase == "template")
        {
            Require(db.Insunits == UnitsValue.Meters && _civil.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits.ToString() == "Meters",
                "Cần mẫu giao thông Civil 3D hệ mét.");
            Require(!table.Cast<ObjectId>().Any(id => ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).IsFromExternalReference),
                "Mẫu có tham chiếu ngoài. Hãy chọn mẫu giao thông độc lập.");
            File.WriteAllText(styles, JsonSerializer.Serialize(ReadTemplate()));
            return;
        }
        if (phase == "layout")
        {
            ArrangeSurveyViews();
            return;
        }
        var spec = JsonSerializer.Deserialize<SurveyStyles>(File.ReadAllText(styles))!;
        if (phase == "build") Build(spec);
        else Review(spec);
    }
}
