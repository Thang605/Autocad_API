namespace MyFirstProject.Commands.AT.GhiChuVatLieu;

internal sealed partial class GhiChuVatLieuForm
{
    private void BuildParameters()
    {
        string[] materials = ["Bê tông", "Bê tông lót", "Đá dăm", "Đất đắp", "Cát đắp", "Cốt thép", "Bê tông nhựa", "Khác"];
        var combo = Choice("Thư viện", materials, Last.Material, v => Options.Material = v);
        var text = Input("Nội dung", Last.Note, v => Options.Note = v);
        combo.SelectedIndexChanged += (_, _) => text.Text = combo.SelectedIndex == materials.Length - 1 ? "" : combo.Text;
    }
}
