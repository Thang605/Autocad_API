using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.GhiChuVatLieu;

internal sealed partial class GhiChuVatLieuForm : QuickDraftForm<GhiChuVatLieuOptions>
{
    public GhiChuVatLieuForm(Database db, Editor ed) : base(db, ed, "[ML] Ghi chú vật liệu")
    {
        BuildParameters();
        BuildLayout("Chọn mẫu, chỉnh nội dung và chọn đầu mũi tên cùng vị trí ghi chú.", "01_TEXT", DraftStyle.Text);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Point("Đầu mũi tên");
        Point("Vị trí đặt ghi chú");
    }

    protected override void ValidateParameters()
    {
        if (string.IsNullOrWhiteSpace(Options.Note)) throw new ArgumentException("Nhập nội dung ghi chú.");
    }
}
