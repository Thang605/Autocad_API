using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Menu_form;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(Civil3DCsharp.CTA_KiemTraTimTuyen_Cmd))]

namespace Civil3DCsharp;

public class CTA_KiemTraTimTuyen_Cmd
{
    [CommandMethod("CTA_Kiem_Tra_Tim_Tuyen")]
    public void KiemTraTimTuyen() => CommandGuard.Run("CTA_Kiem_Tra_Tim_Tuyen", (doc, db, ed) =>
    {
        using var form = new KiemTraTimTuyenForm();
        Application.ShowModalDialog(form);
    });
}
