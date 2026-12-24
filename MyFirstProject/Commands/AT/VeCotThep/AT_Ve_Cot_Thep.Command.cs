using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.VeCotThep.AT_Ve_Cot_Thep_Command))]

namespace MyFirstProject.Commands.AT.VeCotThep
{
    /// <summary>
    /// [VC] Vẽ thép chủ và đai.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ve_Cot_Thep_Command
    {
        [CommandMethod("AT_Ve_Cot_Thep")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ve_Cot_Thep", (doc, db, ed) =>
            {
                VeCotThepOptions options;
                using (var form = new VeCotThepForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ve_Cot_Thep] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = VeCotThepService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ve_Cot_Thep] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
