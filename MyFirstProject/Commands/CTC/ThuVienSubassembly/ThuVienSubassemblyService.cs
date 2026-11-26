using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Civil.Catalogs;
using MyFirstProject.Shared.UI;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;

namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

/// <summary>Catalog comparison and explicitly confirmed Civil integration.</summary>
internal static partial class ThuVienSubassemblyService
{
    public static List<NamedObjectItem> GetDrawingObjects(Database db)
    {
        var items = new List<NamedObjectItem>();
        using var tr = db.TransactionManager.StartTransaction();
        var civil = CivilDocument.GetCivilDocument(db);
        foreach (ObjectId id in civil.AssemblyCollection)
            if (PersistentState.IsAlive(id, db) && tr.GetObject(id, OpenMode.ForRead) is CivilAssembly a)
                items.Add(new NamedObjectItem("Assembly: " + a.Name, id));
        foreach (ObjectId id in civil.CorridorCollection)
            if (PersistentState.IsAlive(id, db) && tr.GetObject(id, OpenMode.ForRead) is Corridor c)
                items.Add(new NamedObjectItem("Corridor: " + c.Name, id));
        tr.Commit();
        return items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static string Inspect(Database db, ObjectId id, CatalogSnapshot catalog)
    {
        if (!PersistentState.IsAlive(id, db)) throw new InvalidOperationException("Đối tượng không còn hợp lệ trong bản vẽ này.");
        var text = new StringBuilder("CHỈ ĐỌC — không rebuild hoặc sửa bản vẽ.\r\n");
        using var tr = db.TransactionManager.StartTransaction();
        var obj = tr.GetObject(id, OpenMode.ForRead);
        if (obj is CivilAssembly assembly) DescribeAssembly(tr, db, assembly, catalog, text);
        else if (obj is Corridor corridor)
        {
            text.AppendLine("Corridor: " + corridor.Name);
            DescribeCodes("Link", corridor.GetLinkCodes(), catalog, text);
            DescribeCodes("Shape", corridor.GetShapeCodes(), catalog, text);
            text.AppendLine("\r\nAssembly theo từng Region:");
            foreach (Baseline baseline in corridor.Baselines)
                foreach (BaselineRegion region in baseline.BaselineRegions)
                {
                    string name = PersistentState.IsAlive(region.AssemblyId, db)
                        && tr.GetObject(region.AssemblyId, OpenMode.ForRead) is CivilAssembly a ? a.Name : "(không hợp lệ)";
                    text.AppendLine($"  {baseline.Name} / {region.Name}: {name} [{region.StartStation:G} → {region.EndStation:G}]");
                }
            text.AppendLine("Mã là kết quả hiện có của Corridor, có thể cũ nếu chưa rebuild. Mã ngoài danh mục không nhất thiết là lỗi.");
        }
        else throw new InvalidOperationException("Chỉ hỗ trợ Assembly hoặc Corridor.");
        tr.Commit();
        return text.ToString();
    }

    private static void DescribeAssembly(Transaction tr, Database db, CivilAssembly assembly,
        CatalogSnapshot catalog, StringBuilder text)
    {
        text.AppendLine("Assembly: " + assembly.Name);
        var byClass = catalog.Entries.Where(e => e.ClassName.Length > 0)
            .GroupBy(e => e.ClassName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        foreach (AssemblyGroup group in assembly.Groups)
        {
            text.AppendLine("\r\nNhóm: " + group.Name);
            foreach (ObjectId saId in group.GetSubassemblyIds())
            {
                if (!PersistentState.IsAlive(saId, db) || tr.GetObject(saId, OpenMode.ForRead) is not Autodesk.Civil.DatabaseServices.Subassembly sa) continue;
                var generator = sa.GeometryGenerator;
                string className = generator.MacroOrClassName ?? "";
                text.AppendLine($"  {sa.Name} | {sa.Status} | {className}");
                text.AppendLine("    DLL tham chiếu (không nạp): " + generator.ProjectOrAssemblyName);
                if (byClass.TryGetValue(className, out var matches))
                    foreach (var match in matches) text.AppendLine($"    Ứng viên theo tên class: {match.Name} [{match.Units}] — {match.Source}");
                else text.AppendLine("    Không tìm thấy class trong thư viện đang nạp (không kết luận thiếu DLL).");
            }
        }
        text.AppendLine("\r\nĐối chiếu class chỉ gợi ý; không xác nhận phiên bản, tính tương thích hoặc đơn vị.");
    }

    private static void DescribeCodes(string kind, IEnumerable<string> codes, CatalogSnapshot catalog, StringBuilder text)
    {
        var known = catalog.Codes.SelectMany(c => new[] { c.Code, c.Original }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var values = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.Ordinal).OrderBy(c => c).ToList();
        text.AppendLine($"\r\n{kind}: {values.Count} mã");
        foreach (string code in values) text.AppendLine($"  {code} — {(known.Contains(code) ? "có trong danh mục tham khảo" : "ngoài danh mục tham khảo")}");
    }
}
