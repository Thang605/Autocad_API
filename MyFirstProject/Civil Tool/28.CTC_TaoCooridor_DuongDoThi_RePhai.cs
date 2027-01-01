using System;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;

[assembly: CommandClass(typeof(Civil3DCsharp.CTC_TaoCooridor_DuongDoThi_RePhai_Commands))]

namespace Civil3DCsharp;

partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
{
    private static TargetMappingConfiguration? _savedTargetMapping;
    private static string? _savedSurfaceName;

    [CommandMethod("CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai")]
    public static void CAC_TaoCooridor_DuongDoThi_RePhai()
    {
        if (A.Doc == null) return;
        try
        {
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            var input = GetUserInputFromForm(tr);
            var targets = GetSharedTargets(tr, input);
            var corridor = (Corridor)tr.GetObject(input.CorridorId, OpenMode.ForWrite);

            // Tạo các đoạn trong cùng transaction. Esc hoặc lỗi sẽ hoàn tác toàn bộ,
            // không cần tạo/xóa Baseline tạm để đọc danh sách Target.
            foreach (var choice in input.Regions)
                ResolveRegion(corridor, choice, input.AssemblyId, create: true);

            var sample = ResolveRegion(corridor, input.Regions[0], input.AssemblyId, create: false);
            var mapping = ConfigureTargets(input, sample.GetTargets(), targets);
            foreach (var choice in input.Regions)
            {
                var region = ResolveRegion(corridor, choice, input.AssemblyId, create: false);
                ApplyRegionTargets(region, choice, mapping, targets);
            }

            corridor.Rebuild();
            foreach (var choice in input.Regions)
            {
                var region = ResolveRegion(corridor, choice, input.AssemblyId, create: false);
                VerifyRegionTargets(region, choice, mapping);
            }
            tr.Commit();
            _savedTargetMapping = mapping;
            int created = input.Regions.Count(c => !c.Existing);
            A.Ed.WriteMessage($"\n[OK] Đã kiểm tra Polyline sau Rebuild: {input.Regions.Count} Region ({created} mới, {input.Regions.Count - created} cập nhật).");
        }
        catch (OperationCanceledException)
        {
            A.Ed.WriteMessage("\nĐã hủy. Không lưu thay đổi Corridor.");
        }
        catch (System.Exception ex)
        {
            A.Ed.WriteMessage($"\n[X] Không thể hoàn tất lệnh: {ex.Message}");
        }
    }
}
