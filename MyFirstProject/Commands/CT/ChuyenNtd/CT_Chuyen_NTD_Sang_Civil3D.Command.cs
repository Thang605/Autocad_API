using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.ChuyenNtd.CT_Chuyen_NTD_Sang_Civil3D_Command))]

namespace MyFirstProject.Commands.CT.ChuyenNtd;

public class CT_Chuyen_NTD_Sang_Civil3D_Command
{
    [CommandMethod("CT_Chuyen_NTD_Sang_Civil3D")]
    public static void Execute()
    {
        CommandGuard.Run("CT_Chuyen_NTD_Sang_Civil3D", (doc, db, ed) =>
        {
            using var form = new ChuyenNtdForm(ed);
            if (Application.ShowModalDialog(form) == DialogResult.OK)
                ed.WriteMessage($"\n[NTD] Đã mở lại và kiểm tra: {form.Result}");
        });
    }
}
