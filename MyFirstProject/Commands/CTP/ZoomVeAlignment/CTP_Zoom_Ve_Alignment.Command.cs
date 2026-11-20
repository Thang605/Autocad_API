using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTP.ZoomVeAlignment.CTP_Zoom_Ve_Alignment_Command))]

namespace MyFirstProject.Commands.CTP.ZoomVeAlignment
{
    /// <summary>
    /// Lệnh chọn nhanh 1 ProfileView (hoặc Profile) để zoom về Alignment tương ứng.
    /// Lệnh đơn giản, chạy trực tiếp không dùng Form.
    /// </summary>
    public class CTP_Zoom_Ve_Alignment_Command
    {
        [CommandMethod("CTP_Zoom_Ve_Alignment", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public static void Execute()
        {
            CommandGuard.Run("CTP_Zoom_Ve_Alignment", (doc, db, ed) =>
                ZoomVeAlignmentService.Execute(db, ed));
        }
    }
}
