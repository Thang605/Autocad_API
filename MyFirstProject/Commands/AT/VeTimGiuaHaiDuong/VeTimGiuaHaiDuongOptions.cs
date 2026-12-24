using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeTimGiuaHaiDuong;

internal sealed class VeTimGiuaHaiDuongOptions : QuickDraftOptions
{
    public int Segments { get; set; } = 100;
    public int Reverse { get; set; } = 0;
}
