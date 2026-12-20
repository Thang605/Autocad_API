using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai.CTA_Nan_Tuyen_Tranh_Chuong_Ngai_Command))]

namespace MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai;

public class CTA_Nan_Tuyen_Tranh_Chuong_Ngai_Command
{
    [CommandMethod("CTA_Nan_Tuyen_Tranh_Chuong_Ngai")]
    public static void Execute()
    {
        CommandGuard.Run("CTA_Nan_Tuyen_Tranh_Chuong_Ngai", (doc, db, ed) =>
        {
            NanTuyenTranhChuongNgaiOptions options;
            using (var form = new NanTuyenTranhChuongNgaiForm(db, ed))
            {
                if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                {
                    ed.WriteMessage("\nĐã hủy nắn tuyến; không ghi tim.");
                    return;
                }
                options = form.Options;
            }
            var report = NanTuyenTranhChuongNgaiService.Execute(db, options);
            ed.WriteMessage("\n" + report);
        });
    }
}
