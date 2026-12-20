using System.Windows.Forms;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.TaoCongTrinh.CT_Tao_Cong_Trinh_Command))]

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

public class CT_Tao_Cong_Trinh_Command
{
    [CommandMethod("CT_Tao_Cong_Trinh")]
    public static void Execute()
    {
        CommandGuard.Run("CT_Tao_Cong_Trinh", (doc, db, ed) =>
        {
            // Chỉ giữ khóa định danh, không giữ giao dịch trong lúc mở hộp thoại.
            var drawing = db.BlockTableId;
            using var form = new TaoCongTrinhForm(options => TaoCongTrinhService.CheckDrawing(drawing, options));
            var response = Application.ShowModalDialog(form);
            foreach (string message in form.Log) ed.WriteMessage($"\n[CT_Tao_Cong_Trinh] {message}");
            if (response != DialogResult.OK && form.Log.Count == 0)
                ed.WriteMessage("\n[CT_Tao_Cong_Trinh] Đã đóng, không ghi hồ sơ.");
        });
    }
}
