using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.ChuyenNtdHangLoat.CT_Chuyen_NTD_Hang_Loat_Command))]

namespace MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

public class CT_Chuyen_NTD_Hang_Loat_Command
{
    [CommandMethod("CT_Chuyen_NTD_Hang_Loat")]
    public static void Execute()
    {
        CommandGuard.Run("CT_Chuyen_NTD_Hang_Loat", (doc, db, ed) =>
        {
            using var form = new ChuyenNtdHangLoatForm(ed, ChuyenNtdHangLoatService.RunAsync);
            Application.ShowModalDialog(form);
            foreach (var result in form.Results)
                ed.WriteMessage("\n[NTD] " + result);
        });
    }
}
