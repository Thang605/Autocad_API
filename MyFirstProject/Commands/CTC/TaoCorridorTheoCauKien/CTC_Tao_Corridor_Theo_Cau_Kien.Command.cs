using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien.CTC_Tao_Corridor_Theo_Cau_Kien_Command))]

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    /// <summary>
    /// Tạo / cập nhật 1 Corridor cấu kiện từ các FeatureLine hoặc Alignment + Profile,
    /// dùng chung 1 Mặt cắt và Target (giữ nguyên lý trình Region đã có).
    /// </summary>
    public class CTC_Tao_Corridor_Theo_Cau_Kien_Command
    {
        [CommandMethod("CTC_Tao_Corridor_Theo_Cau_Kien")]
        public static void Execute()
        {
            CommandGuard.Run("CTC_Tao_Corridor_Theo_Cau_Kien", (doc, db, ed) =>
            {
                TaoCorridorTheoCauKienOptions options;
                using (var form = new TaoCorridorTheoCauKienForm(db, ed))
                {
                    DialogResult result = Application.ShowModalDialog(form);
                    if (result != DialogResult.OK || !form.FormAccepted)
                    {
                        ed.WriteMessage("\n[Hủy bỏ] Đã hủy tạo / cập nhật Corridor cấu kiện.");
                        return;
                    }
                    options = form.Options;
                }

                ObjectId corridorId = TaoCorridorTheoCauKienService.Execute(db, ed, options);
                TaoCorridorTheoCauKienForm.RememberProcessedCorridor(corridorId);
            });
        }
    }
}
