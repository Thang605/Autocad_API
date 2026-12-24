namespace MyFirstProject.Commands.AT.VeDuongDoc;

internal sealed partial class VeDuongDocForm
{
    private void BuildParameters()
    {
        Number("Chiều dài chiếu ngang (m)", Last.Run, v => Options.Run = v);
        Number("Độ dốc theo hướng đi (%)", Last.Percent, v => Options.Percent = v, -10000, 10000);
        Choice("Hướng vẽ", ["Sang phải (+X)", "Sang trái (−X)"], Last.Direction, v => Options.Direction = v);
    }
}
