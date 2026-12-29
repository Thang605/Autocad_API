using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTC.CorridorRePhaiV2.CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai_V2_Command))]

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2
{
    /// <summary>
    /// Tạo Corridor đường đô thị rẽ phải V2.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai_V2_Command
    {
        [CommandMethod("CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai_V2")]
        public static void Execute()
        {
            CommandGuard.Run("CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai_V2", (doc, db, ed) =>
            {
                CorridorRePhaiV2Options options;
                string[] keys;
                using (var form = new CorridorRePhaiV2Form(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai_V2] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                    keys = form.SelectedKeys;
                }

                int processed = CorridorRePhaiV2Service.Execute(db, ed, options, keys);
                ed.WriteMessage($"\n[CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai_V2] Đã ghi {processed}/{keys.Length} góc rẽ.");
            });
        }
    }
}
