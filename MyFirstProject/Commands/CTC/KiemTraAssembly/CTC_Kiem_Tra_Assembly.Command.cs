using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTC.KiemTraAssembly.CTC_Kiem_Tra_Assembly_Command))]

namespace MyFirstProject.Commands.CTC.KiemTraAssembly;

public class CTC_Kiem_Tra_Assembly_Command
{
    [CommandMethod("CTC_Kiem_Tra_Assembly")]
    public static void Execute() => CommandGuard.Run("CTC_Kiem_Tra_Assembly", (_, db, ed) =>
    {
        var assemblies = KiemTraAssemblyService.ListAssemblies(db);
        using var form = new KiemTraAssemblyForm(db, ed, assemblies);
        Application.ShowModalDialog(form);
    });
}
