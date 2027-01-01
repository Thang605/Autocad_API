using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTC.CorridorMangLuoi.CTC_Tao_Corridor_Mang_Luoi_Command))]

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

public class CTC_Tao_Corridor_Mang_Luoi_Command
{
    [CommandMethod("CTC_Tao_Corridor_Mang_Luoi")]
    public static void Execute()
    {
        CommandGuard.Run("CTC_Tao_Corridor_Mang_Luoi", (doc, db, ed) =>
        {
            var catalog = CorridorMangLuoiService.Load(db);
            using var form = new CorridorMangLuoiForm(db, ed, catalog);
            if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK ||
                form.Options is not { } options || string.IsNullOrWhiteSpace(form.PreviewReport))
            {
                ed.WriteMessage("\n[CTC_Tao_Corridor_Mang_Luoi] Đã hủy lệnh.");
                return;
            }

            string result = CorridorMangLuoiService.Execute(db, options, form.PreviewReport);
            ed.WriteMessage($"\n[CTC_Tao_Corridor_Mang_Luoi] {result}");
        });
    }
}
