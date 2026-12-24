using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.OffsetLienTiep;

internal sealed class OffsetLienTiepOptions : QuickDraftOptions
{
    public string Steps { get; set; } = "0,2;0,3;0,5";
}
