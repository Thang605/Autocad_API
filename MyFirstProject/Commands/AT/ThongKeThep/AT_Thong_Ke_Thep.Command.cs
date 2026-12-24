using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.ThongKeThep.AT_Thong_Ke_Thep_Command))]

namespace MyFirstProject.Commands.AT.ThongKeThep
{
    /// <summary>
    /// Thống kê khối lượng cốt thép.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Thong_Ke_Thep_Command
    {
        [CommandMethod("AT_Thong_Ke_Thep")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Thong_Ke_Thep", (doc, db, ed) =>
            {
                using var form = new ThongKeThepForm(db, ed);
                if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK) return;

                using var wait = MyFirstProject.Shared.UI.FormBuilder.WaitCursor(form);
                ThongKeThepService.Execute(db, ed, form.Options);
            });
        }
    }
}
