namespace MyFirstProject.Shared.Cad;

/// <summary>Formats sequential labels without changing the current culture.</summary>
public static class TextNumberingCore
{
    /// <summary>Preserves the legacy prefix, integer and suffix concatenation.</summary>
    public static string Format(int number, string prefix, string suffix) => prefix + number.ToString() + suffix;

    /// <summary>Stops at the largest integer rather than wrapping into negative numbering.</summary>
    public static bool TryGetNext(int number, out int next)
    {
        next = number;
        if (number == int.MaxValue) return false;
        next = number + 1;
        return true;
    }
}