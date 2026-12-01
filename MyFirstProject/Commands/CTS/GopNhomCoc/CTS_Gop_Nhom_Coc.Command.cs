using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTS.GopNhomCoc.CTS_Gop_Nhom_Coc_Command))]

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>
    /// Gộp các nhóm cọc trên tuyến (CTS_Gop_Nhom_Coc).
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class CTS_Gop_Nhom_Coc_Command
    {
        [CommandMethod("CTS_Gop_Nhom_Coc")]
        public static void Execute()
        {
            CommandGuard.Run("CTS_Gop_Nhom_Coc", (doc, db, ed) =>
            {
                GopNhomCocOptions options;
                using (var form = new GopNhomCocForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[CTS_Gop_Nhom_Coc] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                MergeExecutionResult res = GopNhomCocService.Execute(db, ed, options);
                ed.WriteMessage(
                    $"\n[CTS_Gop_Nhom_Coc] Hoàn thành vào nhóm '{res.TargetGroupName}': " +
                    $"Giữ={res.KeptTargetCount}, Tạo mới={res.CreatedCount}, Ghi đè={res.OverwrittenCount}, " +
                    $"Đổi tên={res.RenamedCount}, Bỏ qua trùng={res.SkippedCount}, " +
                    $"Nguồn cắt đồng bộ={res.SyncedSourceCount}, Nhóm nhãn mới={res.CreatedLabelGroupCount}, " +
                    $"Nhóm nguồn đã xóa={res.DeletedGroupCount}, Lỗi={res.ErrorCount}.");

                foreach (string warning in res.Warnings)
                {
                    ed.WriteMessage($"\n[CTS_Gop_Nhom_Coc] Cảnh báo: {warning}");
                }
            });
        }
    }
}
