using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CadBody = Autodesk.AutoCAD.DatabaseServices.Body;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.Gop3DSolid.AT_Gop_3D_Solid_Command))]

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    /// <summary>
    /// Gộp nhiều khối 3D Solid / Body thành 1 khối 3D Solid duy nhất (hoặc theo từng Layer).
    /// </summary>
    public class AT_Gop_3D_Solid_Command
    {
        [CommandMethod("AT_Gop_3D_Solid", CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw)]
        public static void Execute()
        {
            CommandGuard.Run("AT_Gop_3D_Solid", (doc, db, ed) =>
            {
                List<ObjectId> preselected = ReadImpliedSolidOrBodyIds(ed);
                Gop3DSolidOptions options;

                using (var form = new Gop3DSolidForm(db, ed, preselected))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Gop_3D_Solid] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                Gop3DSolidResult res = Gop3DSolidService.Execute(db, ed, options);
                Gop3DSolidService.WriteExecutionReport(ed, res);

                if (options.SelectAfterRun && res.CreatedSolidIds.Count > 0)
                {
                    SelectionHelper.SelectAndOptionallyZoom(db, ed, res.CreatedSolidIds, zoom: options.ZoomAfterRun)
                        .WriteSummary(ed, "AT_Gop_3D_Solid");
                }
            });
        }

        private static List<ObjectId> ReadImpliedSolidOrBodyIds(Editor ed)
        {
            var result = new List<ObjectId>();
            PromptSelectionResult implied = ed.SelectImplied();
            if (implied.Status != PromptStatus.OK || implied.Value == null) return result;

            RXClass solidClass = RXClass.GetClass(typeof(Solid3d));
            RXClass bodyClass = RXClass.GetClass(typeof(CadBody));
            foreach (ObjectId id in implied.Value.GetObjectIds())
            {
                if (id.IsNull || !id.IsValid || id.IsErased) continue;
                RXClass cls = id.ObjectClass;
                if (cls.IsDerivedFrom(solidClass) || cls.IsDerivedFrom(bodyClass))
                {
                    result.Add(id);
                }
            }
            return result;
        }
    }
}
