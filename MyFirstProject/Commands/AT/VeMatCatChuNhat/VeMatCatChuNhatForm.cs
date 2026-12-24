using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeMatCatChuNhat;

internal sealed partial class VeMatCatChuNhatForm : QuickDraftForm<VeMatCatChuNhatOptions>
{
    public VeMatCatChuNhatForm(Database db, Editor ed) : base(db, ed, "[RC] Vẽ mặt cắt chữ nhật")
    {
        BuildParameters();
        BuildLayout("Chọn góc trái dưới để vẽ tiết diện và ghi kích thước rộng, cao.", "04_BAO_BT", DraftStyle.Dim, separateDim: true);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Point("Góc trái dưới tiết diện");
    }
}
