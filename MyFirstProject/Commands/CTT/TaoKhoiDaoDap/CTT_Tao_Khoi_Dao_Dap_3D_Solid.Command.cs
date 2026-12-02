using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTT.TaoKhoiDaoDap.CTT_Tao_Khoi_Dao_Dap_3D_Solid_Command))]

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    /// <summary>
    /// Tạo khối 3D Solid đào (Cut) và đắp (Fill) giữa 2 mặt phẳng TIN/Grid Surface.
    /// File lệnh CHỈ mở Form, nhận điểm chèn bảng (nếu có) và gọi Service.
    /// </summary>
    public class CTT_Tao_Khoi_Dao_Dap_3D_Solid_Command
    {
        [CommandMethod("CTT_Tao_Khoi_Dao_Dap_3D_Solid", CommandFlags.Modal | CommandFlags.Redraw)]
        public static void Execute()
        {
            CommandGuard.Run("CTT_Tao_Khoi_Dao_Dap_3D_Solid", (doc, db, ed) =>
            {
                TaoKhoiDaoDapOptions options;
                using (var form = new TaoKhoiDaoDapForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[CTT_Tao_Khoi_Dao_Dap_3D_Solid] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                Point3d? tablePt = null;
                if (options.InsertSummaryTable)
                {
                    var ppo = new PromptPointOptions("\nChọn điểm chèn bảng thống kê khối lượng Đào/Đắp (ESC để bỏ qua bảng): ")
                    {
                        AllowNone = true
                    };
                    PromptPointResult ppr = ed.GetPoint(ppo);
                    if (ppr.Status == PromptStatus.OK)
                    {
                        tablePt = ppr.Value;
                    }
                    else
                    {
                        ed.WriteMessage("\n[CTT_Tao_Khoi_Dao_Dap_3D_Solid] Đã bỏ qua chèn bảng thống kê, tiếp tục tạo khối 3D Solid.");
                    }
                }

                CutFillExecutionResult res = TaoKhoiDaoDapService.Execute(db, ed, options, tablePt);
                if (!res.Success)
                {
                    ed.WriteMessage($"\n[CTT_Tao_Khoi_Dao_Dap_3D_Solid] {res.Message}");
                    return;
                }

                string cutCountInfo = res.PreMergeCutSolidCount != res.CreatedCutSolidIds.Count
                    ? $"{res.PreMergeCutSolidCount} mảnh -> ghép còn {res.CreatedCutSolidIds.Count} 3D Solid"
                    : $"{res.CreatedCutSolidIds.Count} 3D Solid";
                string fillCountInfo = res.PreMergeFillSolidCount != res.CreatedFillSolidIds.Count
                    ? $"{res.PreMergeFillSolidCount} mảnh -> ghép còn {res.CreatedFillSolidIds.Count} 3D Solid"
                    : $"{res.CreatedFillSolidIds.Count} 3D Solid";

                ed.WriteMessage("\n======================================================================");
                ed.WriteMessage($"\n  [CTT_Tao_Khoi_Dao_Dap_3D_Solid] {res.Message}");
                ed.WriteMessage($"\n  • Mặt gốc (Base): {options.BaseSurfaceName}  |  Mặt so sánh (Comp): {options.ComparisonSurfaceName}");
                ed.WriteMessage($"\n  • ĐÀO (Cut):  {res.CutZoneCount} vùng | {cutCountInfo} | Diện tích: {res.CutArea:N2} m² | Giải tích: {res.AnalyticalCutVolume:N3} m³ | 3D Solid: {res.ActualSolidCutVolume:N3} m³");
                ed.WriteMessage($"\n  • ĐẮP (Fill): {res.FillZoneCount} vùng | {fillCountInfo} | Diện tích: {res.FillArea:N2} m² | Giải tích: {res.AnalyticalFillVolume:N3} m³ | 3D Solid: {res.ActualSolidFillVolume:N3} m³");
                ed.WriteMessage($"\n  • Chênh lệch (Đắp - Đào): {(res.ActualSolidFillVolume - res.ActualSolidCutVolume):+#,##0.000;-#,##0.000;0.000} m³");
                ed.WriteMessage(
                    $"\n  • Thời gian xử lý: Đọc mặt {res.LoadSeconds:F2}s | Chồng xếp 2D {res.OverlaySeconds:F2}s | " +
                    $"Lưới khối {res.BuildMeshSeconds:F2}s | Dựng Solid {res.ConvertSolidSeconds:F2}s ({res.ConvertCallCount} lần, tách {res.ConvertFallbackSplitCount}, max {res.MaxSingleConvertSeconds:F2}s) | " +
                    $"Ghép {res.MergeSeconds:F2}s (chạm {res.MergeSuccessCount}, rời {res.MergeDisjointFastCount}, chắn {res.MergeSkippedByGuardCount}, max {res.MaxSingleMergeSeconds:F2}s) | Ghi DWG {res.AppendSeconds:F2}s");
                if (res.ClearedOldSolidCount > 0)
                {
                    ed.WriteMessage($"\n  • Đã xóa {res.ClearedOldSolidCount} khối 3D Solid cũ trên Layer đích.");
                }
                if (res.FilteredMicroZoneCount > 0)
                {
                    ed.WriteMessage($"\n  • Đã lọc {res.FilteredMicroZoneCount} vùng nhiễu nhỏ (< {options.MinVolumeTolerance:0.###} m³, tổng {res.FilteredMicroVolume:N3} m³).");
                }
                if (res.MergeTimeLimitReached)
                {
                    ed.WriteMessage($"\n  • Đã dừng ghép thêm khi đạt giới hạn thời gian ({options.MaxMergeSeconds}s); toàn bộ khối lượng vẫn được giữ nguyên.");
                }
                if (res.CancelledByUser)
                {
                    ed.WriteMessage("\n  • Đã dừng sớm theo phím ESC.");
                }
                foreach (string warn in res.Warnings)
                {
                    ed.WriteMessage($"\n  ⚠ {warn}");
                }
                ed.WriteMessage("\n======================================================================");
            });
        }
    }
}
