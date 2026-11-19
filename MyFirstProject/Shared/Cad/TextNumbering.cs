using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Shared.Cad;

/// <summary>Shared assignment for commands that own their selection and transaction lifetime.</summary>
public static class TextNumbering
{
    /// <summary>Writes an already ForWrite object and returns false for non-text objects.</summary>
    public static bool TryAssign(DBObject openedForWrite, int number, string prefix, string suffix)
    {
        switch (openedForWrite)
        {
            case DBText text:
                text.TextString = TextNumberingCore.Format(number, prefix, suffix);
                return true;
            case MText text:
                text.Contents = TextNumberingCore.Format(number, prefix, suffix);
                return true;
            default:
                return false;
        }
    }
}