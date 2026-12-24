namespace MyFirstProject.Commands.AT.VeCotThep;

internal sealed partial class VeCotThepForm
{
    private void BuildParameters()
    {
        Number("Rộng (mm)", Last.Width, v => Options.Width = v, 1, 1000000, 1);
        Number("Cao (mm)", Last.Height, v => Options.Height = v, 1, 1000000, 1);
        Number("Bảo vệ tới mép đai (mm)", Last.Cover, v => Options.Cover = v, 0, 1000, 1);
        Number("Đường kính đai (mm)", Last.Tie, v => Options.Tie = v, 1, 100, 1);
        Number("Đường kính thép chủ (mm)", Last.Diameter, v => Options.Diameter = v, 1, 200, 1);
        Number("Số thanh mỗi hàng", Last.Count, v => Options.Count = (int)v, 2, 100, 0);
    }
}
