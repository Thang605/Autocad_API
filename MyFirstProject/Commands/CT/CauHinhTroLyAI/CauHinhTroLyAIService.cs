using MyFirstProject.Assistant;
namespace MyFirstProject.Commands.CT.CauHinhTroLyAI;
public static class CauHinhTroLyAIService
{
    public static void Execute(CauHinhTroLyAIOptions options)
    {
        options.Settings.Save();
        ToolPaletteLoader.AT_Show_Palette();
        AssistantPalette.Focus();
    }
}
