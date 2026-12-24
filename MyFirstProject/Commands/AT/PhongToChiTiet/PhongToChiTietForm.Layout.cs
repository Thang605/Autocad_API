namespace MyFirstProject.Commands.AT.PhongToChiTiet;

internal sealed partial class PhongToChiTietForm
{
    private void BuildParameters()
    {
        Number("Tỷ lệ nguồn 1 :", Last.SourceScale > 0 ? Last.SourceScale : DrawingScale,
            v => Options.SourceScale = v, 1, 1000000, 0);
        Number("Hệ số phóng", Last.Zoom, v => Options.Zoom = v, 1.001, 1000, 3);
    }
}
