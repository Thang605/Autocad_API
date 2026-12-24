using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeDuongDoc;

internal sealed partial class VeDuongDocForm : QuickDraftForm<VeDuongDocOptions>
{
    public VeDuongDocForm(Database db, Editor ed) : base(db, ed, "[DD] Vẽ đường theo độ dốc")
    {
        BuildParameters();
        BuildLayout("Chọn điểm đầu, nhập chiều dài chiếu ngang và độ dốc theo hướng đi.", "04_BAO_BT", DraftStyle.Layer);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Point("Điểm đầu đường dốc");
    }
}
