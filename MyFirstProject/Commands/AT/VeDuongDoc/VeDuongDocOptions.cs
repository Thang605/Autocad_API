using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeDuongDoc;

internal sealed class VeDuongDocOptions : QuickDraftOptions
{
    public double Run { get; set; } = 10;
    public double Percent { get; set; } = -2;
    public int Direction { get; set; } = 0;
}
