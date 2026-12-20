using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTA.ThietKeTimTuyen.CTA_Thiet_Ke_Tim_Tuyen_Command))]

namespace MyFirstProject.Commands.CTA.ThietKeTimTuyen;

public class CTA_Thiet_Ke_Tim_Tuyen_Command
{
    [CommandMethod("CTA_Thiet_Ke_Tim_Tuyen")]
    public static void Execute()
    {
        CommandGuard.Run("CTA_Thiet_Ke_Tim_Tuyen", (doc, db, ed) =>
        {
            using var form = new ThietKeTimTuyenForm(db, ed);
            if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
            {
                ed.WriteMessage("\n[Thiết kế tim tuyến] Đã hủy, không ghi bản vẽ.");
                return;
            }
            var options = form.Options;
            ed.WriteMessage($"\nĐang tạo và kiểm tra tim {options.Name}…");
            var id = ThietKeTimTuyenService.Execute(db, options);
            ed.WriteMessage($"\nĐã tạo tim độc lập {options.Name} ({id.Handle}), dài {options.Plan.Length:F3} m. " +
                $"{options.Plan.Warnings.Count} cảnh báo sàng lọc. Không thay đổi tim nguồn.");
        });
    }
}
