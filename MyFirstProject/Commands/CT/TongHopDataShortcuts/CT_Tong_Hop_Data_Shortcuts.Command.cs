using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.TongHopDataShortcuts.CT_Tong_Hop_Data_Shortcuts_Command))]

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

public class CT_Tong_Hop_Data_Shortcuts_Command
{
    [CommandMethod("CT_Tong_Hop_Data_Shortcuts")]
    public static void Execute() => CommandGuard.Run("CT_Tong_Hop_Data_Shortcuts", (doc, db, ed) =>
    {
        using var form = new TongHopDataShortcutsForm(TongHopDataShortcutsService.RunAsync);
        Application.ShowModalDialog(form);
        if (form.Summary.Length > 0) ed.WriteMessage("\n[CT_Tong_Hop_Data_Shortcuts] " + form.Summary);
    });
}
