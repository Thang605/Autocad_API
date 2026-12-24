using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.PhongToChiTiet;

internal sealed class PhongToChiTietOptions : QuickDraftOptions
{
    public double SourceScale { get; set; }
    public double Zoom { get; set; } = 2;
}
