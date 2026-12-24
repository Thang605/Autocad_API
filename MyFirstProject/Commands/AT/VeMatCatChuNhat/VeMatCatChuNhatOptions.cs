using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeMatCatChuNhat;

internal sealed class VeMatCatChuNhatOptions : QuickDraftOptions
{
    public double Width { get; set; } = 300;
    public double Height { get; set; } = 500;
    public double Gap { get; set; } = 7;
}
