using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTC.ThuVienSubassembly.CTC_Thu_Vien_Subassembly_Command))]
namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

public class CTC_Thu_Vien_Subassembly_Command
{
    [CommandMethod("CTC_Thu_Vien_Subassembly")]
    public static void Execute() => CommandGuard.Run("CTC_Thu_Vien_Subassembly", (doc, db, ed) =>
    {
        using var form = new ThuVienSubassemblyForm(db, ed);
        Application.ShowModalDialog(form);
    });
}
