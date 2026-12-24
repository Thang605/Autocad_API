namespace MyFirstProject.Commands.AT.VeNgatDoan;

internal sealed partial class VeNgatDoanForm
{
    private void BuildParameters()
    {
        Number("Biên độ (mm trên giấy)", Last.Size, v => Options.Size = v, .1, 100, 2);
    }
}
