namespace MyFirstProject.Commands.AT.HatchVatLieu;

internal sealed partial class HatchVatLieuForm
{
    private void BuildParameters()
    {
        var material = Choice("Vật liệu", ["BTCT • trừ lõi đai", "Bê tông không thép • AR-CONC", "Đất • EARTH", "Đá • GRAVEL"],
            Last.Material, v => Options.Material = v);
        Options.Material = material.SelectedIndex;
        material.SelectedIndexChanged += (_, _) =>
        {
            Options.Material = material.SelectedIndex;
            ClearSelection();
        };
        Number("Hệ số nhân mẫu", Last.Factor, v => Options.Factor = v, .01, 1000, 2);
        Number("Góc xoay (độ)", Last.Degrees, v => Options.Degrees = v, -360, 360, 1);
    }
}
