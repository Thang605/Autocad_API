using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.GhiChuVatLieu;

internal sealed class GhiChuVatLieuOptions : QuickDraftOptions
{
    public int Material { get; set; } = 0;
    public string Note { get; set; } = "Bê tông";
}
