using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeCotThep;

internal sealed class VeCotThepOptions : QuickDraftOptions
{
    public double Width { get; set; } = 300;
    public double Height { get; set; } = 500;
    public double Cover { get; set; } = 25;
    public double Tie { get; set; } = 8;
    public double Diameter { get; set; } = 16;
    public int Count { get; set; } = 3;
}
