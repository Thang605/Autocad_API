using System.Windows.Forms;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.AT_Xuat_Solid_Body_Ra_Ifc_Command))]

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    /// <summary>
    /// Xuất 3D Solid / Body (kèm màu sắc & Property Sets) ra file BIM IFC.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Xuat_Solid_Body_Ra_Ifc_Command
    {
        [CommandMethod("AT_Xuat_Solid_Body_Ra_Ifc")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Xuat_Solid_Body_Ra_Ifc", (doc, db, ed) =>
            {
                XuatSolidBodyRaIfcOptions options;
                using (var form = new XuatSolidBodyRaIfcForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Xuat_Solid_Body_Ra_Ifc] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                IfcExportResult result = XuatSolidBodyRaIfcService.Execute(db, ed, options);
                if (result.ExportedCount == 0)
                {
                    string msg = result.Warnings.Count > 0
                        ? string.Join("\n", result.Warnings)
                        : "Không tìm thấy đối tượng Solid3d / Body hợp lệ nào để xuất.";
                    ed.WriteMessage($"\n[AT_Xuat_Solid_Body_Ra_Ifc] {msg}");
                    MessageBox.Show(msg, "Xuất 3D Solid / Body ra file IFC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                ed.WriteMessage($"\n[AT_Xuat_Solid_Body_Ra_Ifc] Hoàn thành: {result.ExportedCount} đối tượng -> {result.OutputPath}");
            });
        }
    }
}
