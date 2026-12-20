using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;

namespace MyFirstProject.Commands.CTC.KiemTraAssembly;

internal static class KiemTraAssemblyService
{
    public static NamedObjectItem[] ListAssemblies(Database db)
    {
        List<NamedObjectItem> items = [];
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (ObjectId id in CivilDocument.GetCivilDocument(db).AssemblyCollection)
            {
                if (!PersistentState.IsAlive(id, db)) continue;
                try
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is CivilAssembly assembly)
                        items.Add(new($"{assembly.Name} [{id.Handle}]", id));
                }
                catch (Autodesk.AutoCAD.Runtime.Exception e)
                {
                    items.Add(new($"[{id.Handle}] Lỗi đọc: {e.ErrorStatus}", id));
                }
            }
            tr.Commit();
        }
        return items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static AssemblySnapshot Read(Database db, KiemTraAssemblyOptions options)
    {
        if (!PersistentState.IsAlive(options.AssemblyId, db))
            throw new InvalidOperationException("Hãy chọn một Assembly còn hiệu lực trong bản vẽ này.");
        using Transaction tr = db.TransactionManager.StartTransaction();
        var snapshot = AssemblyReader.Read(db, tr, options.AssemblyId);
        tr.Commit();
        return snapshot;
    }

    public static KiemTraAssemblyReport Analyze(AssemblySnapshot snapshot, AssemblyRequirements requirements,
        double tolerance, CancellationToken token)
    {
        var findings = AssemblyAudit.Check(snapshot, requirements, tolerance, token);
        var names = snapshot.Parts.GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Name);
        string mode = requirements.Left == null ? "Cấu trúc chung" : "Đối chiếu quy cách";
        string summary = $"{snapshot.Name} • {snapshot.Units} • {snapshot.GroupCount} nhóm, {snapshot.Parts.Length} cấu kiện, " +
            $"{findings.Count(f => f.Code == "ShapeArea")} vùng kín • {findings.Count(f => f.Level == AssemblyLevel.Error)} lỗi, " +
            $"{findings.Count(f => f.Level == AssemblyLevel.Unchecked)} mục chưa đối chiếu.";
        string header = $"{mode} • Dung sai: {tolerance:G9} • Tọa độ tương đối với gốc Assembly.";
        if (requirements.Left != null && requirements.Right != null)
            header += $"\r\nTrái: {Spec(requirements.Left)}\r\nPhải: {Spec(requirements.Right)}";
        return new(header, summary, findings, names);
    }

    private static string Spec(AssemblySideSpec s) =>
        $"B mặt={s.LaneWidth}, i mặt={s.LaneSlope}; B lề={s.ShoulderWidth}, i lề={s.ShoulderSlope}; " +
        $"i đắp={s.FillSlope}, i đào={s.CutSlope}";

    public static void Export(string path, KiemTraAssemblyReport report)
    {
        if (!Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Hãy chọn tên tệp văn bản .txt mới.");
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(stream, new UTF8Encoding(true));
        writer.WriteLine(report.Summary);
        writer.WriteLine(report.Header);
        foreach (var group in report.Findings.GroupBy(f => f.Key))
        {
            writer.WriteLine($"\r\n--- {report.Part(group.Key)} ---");
            foreach (var f in group)
                writer.WriteLine($"[{KiemTraAssemblyReport.Level(f.Level)}] {f.Message}");
        }
    }
}
