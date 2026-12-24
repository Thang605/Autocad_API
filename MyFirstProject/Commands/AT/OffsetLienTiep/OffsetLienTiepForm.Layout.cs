namespace MyFirstProject.Commands.AT.OffsetLienTiep;

internal sealed partial class OffsetLienTiepForm
{
    private void BuildParameters()
    {
        Input("Các bước (m), ngăn bởi ;", Last.Steps, v => Options.Steps = v);
    }
}
