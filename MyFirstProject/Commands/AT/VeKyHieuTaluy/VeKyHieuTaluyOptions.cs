using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeKyHieuTaluy;

internal sealed class VeKyHieuTaluyOptions : QuickDraftOptions
{
    public double Spacing { get; set; } = 2;
    public double Tick { get; set; } = 3;
    public double Ratio { get; set; } = 50;
}
