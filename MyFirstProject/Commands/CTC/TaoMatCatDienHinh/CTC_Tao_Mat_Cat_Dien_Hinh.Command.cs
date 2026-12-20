using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTC.TaoMatCatDienHinh.CTC_Tao_Mat_Cat_Dien_Hinh_Command))]

namespace MyFirstProject.Commands.CTC.TaoMatCatDienHinh;

public class CTC_Tao_Mat_Cat_Dien_Hinh_Command
{
    [CommandMethod("CTC_Tao_Mat_Cat_Dien_Hinh")]
    public static void Execute() => CommandGuard.Run("CTC_Tao_Mat_Cat_Dien_Hinh", (doc, db, ed) =>
    {
        using var form = new TaoMatCatDienHinhForm(db, ed);
        if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK || form.Options is not { } options) return;
        if (doc != Application.DocumentManager.MdiActiveDocument || doc.IsDisposed || doc.Database != db)
            throw new InvalidOperationException("Bản vẽ đã thay đổi. Hãy chọn lại.");
        ed.WriteMessage("\nĐang kiểm lại PKT và tạo mặt cắt…");
        using (FormBuilder.WaitCursor(form))
        using (var tr = db.TransactionManager.StartTransaction())
        {
            TaoMatCatDienHinhService.Create(db, tr, options);
            tr.Commit();
        }
        ed.WriteMessage($"\nĐã tạo {options.Name}: 2 nhóm, 6 cấu kiện nhúng, " +
            $"{options.LeftLayers.Length + options.RightLayers.Length} vùng kín. Chưa gán địa hình hay tạo Corridor.");
    });
}
