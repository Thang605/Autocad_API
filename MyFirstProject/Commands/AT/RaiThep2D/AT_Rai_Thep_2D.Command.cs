using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.RaiThep2D.AT_Rai_Thep_2D_Command))]

namespace MyFirstProject.Commands.AT.RaiThep2D
{
    /// <summary>
    /// Rải thép 2D theo thanh mẫu.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Rai_Thep_2D_Command
    {
        [CommandMethod("AT_Rai_Thep_2D")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Rai_Thep_2D", (doc, db, ed) =>
            {
                using var form = new RaiThep2DForm(db, ed);
                if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK) return;

                using var wait = MyFirstProject.Shared.UI.FormBuilder.WaitCursor(form);
                RaiThep2DService.Execute(db, ed, form.Options);
            });
        }
    }
}
