using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.DimTheoDuongQuet.AT_Dim_Theo_Duong_Quet_Command))]

namespace MyFirstProject.Commands.AT.DimTheoDuongQuet
{
    /// <summary>
    /// [D3] Dim theo đường quét.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Dim_Theo_Duong_Quet_Command
    {
        [CommandMethod("AT_Dim_Theo_Duong_Quet")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Dim_Theo_Duong_Quet", (doc, db, ed) =>
            {
                DimTheoDuongQuetOptions options;
                using (var form = new DimTheoDuongQuetForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Dim_Theo_Duong_Quet] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = DimTheoDuongQuetService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Dim_Theo_Duong_Quet] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
