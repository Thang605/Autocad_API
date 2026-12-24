using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.BoTriThep2D.AT_Bo_Tri_Thep_2D_Command))]

namespace MyFirstProject.Commands.AT.BoTriThep2D
{
    /// <summary>
    /// Bố trí thép 2D ngang và dọc.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Bo_Tri_Thep_2D_Command
    {
        [CommandMethod("AT_Bo_Tri_Thep_2D")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Bo_Tri_Thep_2D", (doc, db, ed) =>
            {
                using var form = new BoTriThep2DForm(db, ed);
                if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK) return;

                using var wait = MyFirstProject.Shared.UI.FormBuilder.WaitCursor(form);
                BoTriThep2DService.Execute(db, ed, form.Options);
            });
        }
    }
}
