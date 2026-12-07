using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.CauHinhTroLyAI.CT_Cau_Hinh_Tro_Ly_AI_Command))]
namespace MyFirstProject.Commands.CT.CauHinhTroLyAI;

public class CT_Cau_Hinh_Tro_Ly_AI_Command
{
    [CommandMethod("CT_Cau_Hinh_Tro_Ly_AI")]
    public static void Execute() => CommandGuard.Run("CT_Cau_Hinh_Tro_Ly_AI", (doc, db, ed) =>
    {
        using var form = new CauHinhTroLyAIForm();
        if (Application.ShowModalDialog(form) == System.Windows.Forms.DialogResult.OK)
            CauHinhTroLyAIService.Execute(form.Options);
    });
}
