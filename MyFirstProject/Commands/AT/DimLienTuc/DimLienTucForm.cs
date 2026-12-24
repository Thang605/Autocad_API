using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.DimLienTuc;

internal sealed partial class DimLienTucForm : QuickDraftForm<DimLienTucOptions>
{
    public DimLienTucForm(Database db, Editor ed) : base(db, ed, "[D1] Dim liên tục qua các điểm")
    {
        BuildParameters();
        BuildLayout("Chọn lần lượt các điểm đo, Enter rồi đặt đường kích thước.", "03_DIM", DraftStyle.Dim);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Series("Chọn điểm đo", 2);
        Point("Đặt đường kích thước");
    }
}
