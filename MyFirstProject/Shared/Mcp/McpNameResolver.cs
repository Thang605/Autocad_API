// (C) Copyright 2026 by T27
// Bộ định giải tên bản vẽ / đối tượng Civil 3D theo nguyên tắc Fail-Closed (chính xác + bắt mơ hồ) (P0)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MyFirstProject.Shared.Mcp
{
    public enum McpResolveStatus
    {
        ExactMatch,
        UniqueSubstringMatch,
        DefaultFirst,
        NotFound,
        Ambiguous
    }

    public sealed record McpResolveResult<T>(
        McpResolveStatus Status,
        T? Value,
        IReadOnlyList<string> Candidates,
        string? ErrorMessage)
    {
        public bool Ok =>
            Status == McpResolveStatus.ExactMatch ||
            Status == McpResolveStatus.UniqueSubstringMatch ||
            Status == McpResolveStatus.DefaultFirst;
    }

    public static class McpNameResolver
    {
        /// <summary>
        /// Định giải đối tượng theo tên hoặc đường dẫn.
        /// Thứ tự ưu tiên: (1) khớp chính xác fullPath -> (2) khớp chính xác name/basename (nếu >= 2 thì báo Ambiguous)
        /// -> (3) nếu strictExactOnly=false, chỉ chấp nhận substring khi DUY NHẤT 1 ứng viên khớp.
        /// Tuyệt đối không silent fallback về phần tử đầu tiên khi caller đã truyền tên nhưng không khớp.
        /// </summary>
        public static McpResolveResult<T> Resolve<T>(
            IReadOnlyList<T> items,
            Func<T, string> getName,
            Func<T, string?>? getFullPath,
            string? requested,
            bool strictExactOnly,
            bool allowDefaultFirstWhenEmpty = false,
            string entityKindLabel = "đối tượng")
        {
            var allNames = items.Select(i => getName(i)).ToList();

            if (string.IsNullOrWhiteSpace(requested))
            {
                if (allowDefaultFirstWhenEmpty && items.Count > 0)
                {
                    return new(McpResolveStatus.DefaultFirst, items[0], allNames, null);
                }
                return new(McpResolveStatus.NotFound, default, allNames,
                    $"Chưa chỉ định tên {entityKindLabel}. Danh sách hiện có: [{string.Join(", ", allNames)}]");
            }

            string filter = requested.Trim();

            // 1. Khớp chính xác đường dẫn đầy đủ (nếu có)
            if (getFullPath != null)
            {
                var fullExact = items.Where(i =>
                {
                    string? fp = getFullPath(i);
                    return !string.IsNullOrWhiteSpace(fp) && fp.Equals(filter, StringComparison.OrdinalIgnoreCase);
                }).ToList();

                if (fullExact.Count == 1)
                    return new(McpResolveStatus.ExactMatch, fullExact[0], allNames, null);
                if (fullExact.Count > 1)
                    return new(McpResolveStatus.Ambiguous, default, fullExact.Select(getName).ToList(),
                        $"Có nhiều {entityKindLabel} cùng đường dẫn '{filter}'.");
            }

            // 2. Khớp chính xác tên hoặc basename (không chấp nhận mơ hồ)
            string filterBase = SafeFileName(filter);
            var nameExact = items.Where(i =>
            {
                string n = getName(i);
                string nBase = SafeFileName(n);
                return n.Equals(filter, StringComparison.OrdinalIgnoreCase) ||
                       nBase.Equals(filter, StringComparison.OrdinalIgnoreCase) ||
                       (!string.IsNullOrEmpty(filterBase) && nBase.Equals(filterBase, StringComparison.OrdinalIgnoreCase));
            }).ToList();

            if (nameExact.Count == 1)
                return new(McpResolveStatus.ExactMatch, nameExact[0], allNames, null);

            if (nameExact.Count > 1)
            {
                var dupLabels = nameExact.Select(i => getFullPath?.Invoke(i) ?? getName(i)).ToList();
                return new(
                    McpResolveStatus.Ambiguous,
                    default,
                    dupLabels,
                    $"Tên {entityKindLabel} '{filter}' bị trùng (mơ hồ) giữa {nameExact.Count} mục: [{string.Join(", ", dupLabels)}]. Hãy chỉ định đường dẫn đầy đủ hoặc document_id.");
            }

            // 3. Nếu cho phép đọc mềm (không phải mutation), chỉ nhận substring khi DUY NHẤT 1 kết quả
            if (!strictExactOnly)
            {
                var partial = items.Where(i =>
                {
                    string n = getName(i);
                    string? fp = getFullPath?.Invoke(i);
                    return n.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                           (!string.IsNullOrWhiteSpace(fp) && fp.Contains(filter, StringComparison.OrdinalIgnoreCase));
                }).ToList();

                if (partial.Count == 1)
                    return new(McpResolveStatus.UniqueSubstringMatch, partial[0], allNames, null);

                if (partial.Count > 1)
                {
                    var ambLabels = partial.Select(i => getFullPath?.Invoke(i) ?? getName(i)).ToList();
                    return new(
                        McpResolveStatus.Ambiguous,
                        default,
                        ambLabels,
                        $"Từ khóa '{filter}' khớp với nhiều {entityKindLabel}: [{string.Join(", ", ambLabels)}]. Hãy chỉ định tên chính xác.");
                }
            }

            return new(
                McpResolveStatus.NotFound,
                default,
                allNames,
                $"Không tìm thấy {entityKindLabel} '{filter}'. Danh sách hiện có: [{string.Join(", ", allNames)}]");
        }

        private static string SafeFileName(string value)
        {
            try
            {
                return Path.GetFileName(value);
            }
            catch
            {
                return value;
            }
        }
    }
}
