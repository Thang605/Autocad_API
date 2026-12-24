namespace MyFirstProject.Commands.AT.VeMatCatChuNhat;

internal sealed partial class VeMatCatChuNhatForm
{
    private void BuildParameters()
    {
        Number("Rộng (mm)", Last.Width, v => Options.Width = v, 1, 1000000, 1);
        Number("Cao (mm)", Last.Height, v => Options.Height = v, 1, 1000000, 1);
        Number("Khoảng Dim (mm trên giấy)", Last.Gap, v => Options.Gap = v, .1, 1000, 2);
    }
}
