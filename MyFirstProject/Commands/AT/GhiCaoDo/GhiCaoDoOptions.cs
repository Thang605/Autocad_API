using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.GhiCaoDo;

internal sealed class GhiCaoDoOptions : QuickDraftOptions
{
    public double Datum { get; set; } = 0;
    public double Factor { get; set; } = 1;
    public int Precision { get; set; } = 3;
}
