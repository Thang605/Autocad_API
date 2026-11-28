using System;
using System.Collections.Generic;

namespace Civil3DCsharp;

/// <summary>Filters copy/link destinations without opening or changing drawing objects.</summary>
internal static class TextContentTargets
{
    /// <summary>Excludes the source and duplicates while preserving first-selection order.</summary>
    public static T[] Filter<T>(IEnumerable<T> selected, T source)
    {
        ArgumentNullException.ThrowIfNull(selected);
        var seen = new HashSet<T>();
        var result = new List<T>();
        foreach (var id in selected)
            if (!EqualityComparer<T>.Default.Equals(id, source) && seen.Add(id)) result.Add(id);
        return result.ToArray();
    }
}