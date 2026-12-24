using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeNgatDoan;

internal sealed partial class VeNgatDoanForm : QuickDraftForm<VeNgatDoanOptions>
{
    public VeNgatDoanForm(Database db, Editor ed) : base(db, ed, "[NG] Vẽ ký hiệu ngắt đoạn")
    {
        BuildParameters();
        BuildLayout("Chọn hai đầu đường ngắt để tạo nét gãy giữa đoạn, giữ nguyên cấu kiện.", "12_KY_HIEU_BLOCK", DraftStyle.Layer);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Point("Đầu đường ngắt");
        Point("Cuối đường ngắt");
    }
}
