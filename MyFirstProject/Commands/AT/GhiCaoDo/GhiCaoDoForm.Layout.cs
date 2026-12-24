namespace MyFirstProject.Commands.AT.GhiCaoDo;

internal sealed partial class GhiCaoDoForm
{
    private void BuildParameters()
    {
        Number("Cao độ mốc (m)", Last.Datum, v => Options.Datum = v, -100000, 100000);
        Number("Hệ số ΔY → m", Last.Factor, v => Options.Factor = v, .000001, 10000, 6);
        Number("Chữ số thập phân", Last.Precision, v => Options.Precision = (int)v, 0, 6, 0);
    }
}
