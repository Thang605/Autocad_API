using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.DimTheoDuongQuet;

internal sealed partial class DimTheoDuongQuetForm : QuickDraftForm<DimTheoDuongQuetOptions>
{
    public DimTheoDuongQuetForm(Database db, Editor ed) : base(db, ed, "[D3] Dim theo đường quét")
    {
        BuildParameters();
        BuildLayout("Đặt đoạn quét qua các đối tượng đã chọn, đo các giao điểm theo thứ tự.", "03_DIM", DraftStyle.Dim);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Select("Chọn các đường cần đo", "LINE,LWPOLYLINE,ARC,CIRCLE");
        Point("Điểm đầu đoạn quét");
        Point("Điểm cuối đoạn quét");
        Point("Đặt đường kích thước");
    }
}
