using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.HatchVatLieu.AT_Hatch_Vat_Lieu_Command))]

namespace MyFirstProject.Commands.AT.HatchVatLieu
{
    /// <summary>
    /// [HT] Hatch vật liệu.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Hatch_Vat_Lieu_Command
    {
        [CommandMethod("AT_Hatch_Vat_Lieu")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Hatch_Vat_Lieu", (doc, db, ed) =>
            {
                HatchVatLieuOptions options;
                using (var form = new HatchVatLieuForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Hatch_Vat_Lieu] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = HatchVatLieuService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Hatch_Vat_Lieu] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
