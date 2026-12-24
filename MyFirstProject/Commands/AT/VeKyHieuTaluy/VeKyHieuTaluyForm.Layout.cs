namespace MyFirstProject.Commands.AT.VeKyHieuTaluy;

internal sealed partial class VeKyHieuTaluyForm
{
    private void BuildParameters()
    {
        Number("Bước vạch (m)", Last.Spacing, v => Options.Spacing = v);
        Number("Vạch dài (m)", Last.Tick, v => Options.Tick = v);
        Number("Vạch ngắn / dài (%)", Last.Ratio, v => Options.Ratio = v, 1, 100, 1);
    }
}
