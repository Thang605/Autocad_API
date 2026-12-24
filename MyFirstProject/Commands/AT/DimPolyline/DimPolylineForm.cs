using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.DimPolyline;

internal sealed partial class DimPolylineForm : QuickDraftForm<DimPolylineOptions>
{
    public DimPolylineForm(Database db, Editor ed) : base(db, ed, "[D2] Dim toàn bộ Polyline")
    {
        BuildParameters();
        BuildLayout("Đo các cạnh thẳng và chiều dài cung của Polyline 2D.", "03_DIM", DraftStyle.Dim);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Select("Chọn Polyline 2D", "LWPOLYLINE");
    }
}
