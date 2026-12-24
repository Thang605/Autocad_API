using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.DimLienTuc;

internal sealed class DimLienTucOptions : QuickDraftOptions
{
    public int Axis { get; set; } = 0;
}
