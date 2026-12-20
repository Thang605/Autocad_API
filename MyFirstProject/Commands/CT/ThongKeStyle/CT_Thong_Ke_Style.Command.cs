using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.ThongKeStyle.CT_Thong_Ke_Style_Command))]

namespace MyFirstProject.Commands.CT.ThongKeStyle;

public class CT_Thong_Ke_Style_Command
{
    [CommandMethod("CT_Thong_Ke_Style")]
    public static void Execute() => CommandGuard.Run("CT_Thong_Ke_Style", (doc, db, ed) =>
    {
        var drawing = doc.Name;
        var report = ThongKeStyleService.Read(db);
        foreach (var warning in report.Warnings) ed.WriteMessage($"\n[CT_Thong_Ke_Style] {warning}");
        ed.WriteMessage($"\n[CT_Thong_Ke_Style] {drawing}: đọc được {report.Rows.Length} style.");
        using var form = new ThongKeStyleForm(drawing, report, ThongKeStyleService.BlockReason(doc));
        if (Application.ShowModalDialog(form) != DialogResult.OK) return;
        var selected = form.Confirmed;
        try
        {
            ThongKeStyleService.Delete(doc, drawing, selected);
        }
        catch (System.Exception ex)
        {
            string error = $"Không hoàn tất xóa. Đã hủy giao dịch.\n{ex.Message}";
            ed.WriteMessage($"\n[CT_Thong_Ke_Style] {error}");
            Application.ShowAlertDialog(error);
            return;
        }
        foreach (var row in selected) ed.WriteMessage($"\nĐã xóa: {row.Group} / {row.Name} [{row.Handle:X}]");
        string result = $"Đã xóa {selected.Length} style. Bản vẽ chưa được lưu.";
        ed.WriteMessage($"\n[CT_Thong_Ke_Style] {result}");
        Application.ShowAlertDialog(result);
    });
}
