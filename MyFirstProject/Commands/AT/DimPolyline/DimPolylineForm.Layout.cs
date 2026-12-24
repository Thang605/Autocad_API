namespace MyFirstProject.Commands.AT.DimPolyline;

internal sealed partial class DimPolylineForm
{
    private void BuildParameters()
    {
        Number("Cách cạnh (mm trên giấy)", Last.Gap, v => Options.Gap = v, .1, 500, 2);
        Choice("Phía đặt Dim", ["Ngoài biên kín / phải đường mở", "Đảo phía"], Last.Side, v => Options.Side = v);
    }
}
