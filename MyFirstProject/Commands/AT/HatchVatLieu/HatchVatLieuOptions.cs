using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.HatchVatLieu;

internal sealed class HatchVatLieuOptions : QuickDraftOptions
{
    public int Material { get; set; } = 0;
    public double Factor { get; set; } = 1;
    public double Degrees { get; set; } = 0;
}
