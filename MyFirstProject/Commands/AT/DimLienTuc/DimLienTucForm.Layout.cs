namespace MyFirstProject.Commands.AT.DimLienTuc;

internal sealed partial class DimLienTucForm
{
    private void BuildParameters()
    {
        Choice("Hướng đo", ["Theo từng đoạn", "Ngang (X)", "Đứng (Y)"], Last.Axis, v => Options.Axis = v);
    }
}
