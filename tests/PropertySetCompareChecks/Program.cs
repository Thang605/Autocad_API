using System;
using System.Collections.Generic;
using System.Linq;
using MyFirstProject.Commands.AT.KiemTraPropertySet.Core;

internal static class Program
{
    private static int _checks;

    private static int Main()
    {
        try
        {
            TestIdenticalOrderIndependent();
            TestDifferentPropertySplitsGroupsAndMarksVarying();
            TestIgnoreCaseAndTrimWhitespace();
            TestEmptyNullWhitespaceEquivalence();
            TestNumericToleranceBoundary();
            TestCompareNamesOnly();
            TestIgnoreAutomaticProperties();
            TestFilterByPropertySetAndPropertyKeys();
            TestWithoutPropertySetHandling();
            TestCompareWithSampleMode();

            Console.WriteLine($"PASS: {_checks} PropertySetCompareCore checks.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void TestIdenticalOrderIndependent()
    {
        var e1 = MakeEntity(0, "101", "L1",
            new[] { "PS_B", "PS_A" },
            Text("PS_B", "VatLieu", "BT C30"),
            Real("PS_A", "TheTich", 12.500),
            Text("PS_A", "CauKien", "Dam"));

        var e2 = MakeEntity(1, "102", "L2",
            new[] { "PS_A", "PS_B" },
            Text("PS_A", "CauKien", "Dam"),
            Real("PS_A", "TheTich", 12.500),
            Text("PS_B", "VatLieu", "BT C30"));

        var res = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings());
        Check(res.AllIdentical, "identical regardless of attachment/property order");
        Check(res.Groups.Count == 1 && res.Groups[0].Entities.Count == 2, "merged into single group");
        Check(res.VaryingPropertyKeys.Count == 0, "no varying keys");
    }

    private static void TestDifferentPropertySplitsGroupsAndMarksVarying()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS" }, Text("PS", "CauKien", "Coc"), Text("PS", "VatLieu", "C30"));
        var e2 = MakeEntity(1, "102", "L1", new[] { "PS" }, Text("PS", "CauKien", "Coc"), Text("PS", "VatLieu", "C30"));
        var e3 = MakeEntity(2, "103", "L1", new[] { "PS" }, Text("PS", "CauKien", "Coc"), Text("PS", "VatLieu", "C25"));

        var res = PropertySetCompareCore.Analyze(new[] { e1, e2, e3 }, new PropertyCompareSettings());
        Check(!res.AllIdentical, "different VatLieu is not all identical");
        Check(res.Groups.Count == 2, "two distinct groups");
        Check(res.Groups[0].Entities.Count == 2 && res.Groups[1].Entities.Count == 1, "sorted by count descending");
        Check(res.DuplicateGroupCount == 1 && res.UniqueEntityCount == 1, "duplicate vs unique counts");
        Check(res.VaryingPropertyKeys.Contains(PropertyKey.Format("PS", "VatLieu")), "VatLieu marked varying");
        Check(!res.VaryingPropertyKeys.Contains(PropertyKey.Format("PS", "CauKien")), "CauKien not marked varying");
    }

    private static void TestIgnoreCaseAndTrimWhitespace()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS" }, Text("PS", "Ma", "  Dam_Nhip_1 "));
        var e2 = MakeEntity(1, "102", "L1", new[] { "PS" }, Text("PS", "Ma", "dam_nhip_1"));

        var loose = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings
        {
            IgnoreCase = true,
            TrimWhitespace = true
        });
        Check(loose.AllIdentical, "ignore case + trim merges");

        var strictCase = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings
        {
            IgnoreCase = false,
            TrimWhitespace = true
        });
        Check(!strictCase.AllIdentical && strictCase.Groups.Count == 2, "case sensitive separates");

        var strictTrim = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings
        {
            IgnoreCase = true,
            TrimWhitespace = false
        });
        Check(!strictTrim.AllIdentical && strictTrim.Groups.Count == 2, "whitespace sensitive separates");
    }

    private static void TestEmptyNullWhitespaceEquivalence()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS" }, new PropertyValueEntry
        {
            PropertySetName = "PS", PropertyName = "GhiChu", Kind = PropertyValueKind.Empty, DisplayValue = ""
        });
        var e2 = MakeEntity(1, "102", "L1", new[] { "PS" }, Text("PS", "GhiChu", "   "));

        var res = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings { TrimWhitespace = true });
        Check(res.AllIdentical, "empty and whitespace-only equivalent when TrimWhitespace=true");

        var resStrict = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings { TrimWhitespace = false });
        Check(!resStrict.AllIdentical, "empty and spaces differ when TrimWhitespace=false");
    }

    private static void TestNumericToleranceBoundary()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS" }, Real("PS", "TheTich", 1.0049));
        var e2 = MakeEntity(1, "102", "L1", new[] { "PS" }, Real("PS", "TheTich", 1.0051));
        var e3 = MakeEntity(2, "103", "L1", new[] { "PS" }, Real("PS", "TheTich", 1.0500));

        var res = PropertySetCompareCore.Analyze(new[] { e1, e2, e3 }, new PropertyCompareSettings { NumericTolerance = 0.01 });
        Check(res.Groups.Count == 2, "boundary numbers within 0.01 tolerance grouped together despite 1.005 rounding boundary");
        Check(res.Groups[0].Entities.Count == 2, "e1 and e2 share group");
    }

    private static void TestCompareNamesOnly()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS_1", "PS_2" }, Text("PS_1", "A", "X"));
        var e2 = MakeEntity(1, "102", "L1", new[] { "PS_2", "PS_1" }, Text("PS_1", "A", "Y"));
        var e3 = MakeEntity(2, "103", "L1", new[] { "PS_1" }, Text("PS_1", "A", "X"));

        var res = PropertySetCompareCore.Analyze(new[] { e1, e2, e3 }, new PropertyCompareSettings { CompareNamesOnly = true });
        Check(res.Groups.Count == 2, "same PS names merge even when values differ; missing PS separates");
        Check(res.Groups[0].Entities.Select(e => e.Handle).SequenceEqual(new[] { "101", "102" }), "e1 and e2 grouped");
    }

    private static void TestIgnoreAutomaticProperties()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS" },
            Text("PS", "CauKien", "Mo"),
            new PropertyValueEntry
            {
                PropertySetName = "PS", PropertyName = "Handle", Kind = PropertyValueKind.Text,
                DisplayValue = "101", IsAutomatic = true
            });
        var e2 = MakeEntity(1, "102", "L1", new[] { "PS" },
            Text("PS", "CauKien", "Mo"),
            new PropertyValueEntry
            {
                PropertySetName = "PS", PropertyName = "Handle", Kind = PropertyValueKind.Text,
                DisplayValue = "102", IsAutomatic = true
            });

        var withAuto = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings { IgnoreAutomaticProperties = false });
        Check(!withAuto.AllIdentical, "automatic property difference separates when included");

        var ignoreAuto = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings { IgnoreAutomaticProperties = true });
        Check(ignoreAuto.AllIdentical, "ignoring automatic properties merges identical manual values");
    }

    private static void TestFilterByPropertySetAndPropertyKeys()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS_A", "PS_B" },
            Text("PS_A", "Keep", "Same"),
            Text("PS_A", "IgnoreProp", "Diff1"),
            Text("PS_B", "Other", "X"));
        var e2 = MakeEntity(1, "102", "L1", new[] { "PS_A" },
            Text("PS_A", "Keep", "Same"),
            Text("PS_A", "IgnoreProp", "Diff2"));

        var res = PropertySetCompareCore.Analyze(new[] { e1, e2 }, new PropertyCompareSettings
        {
            SelectedPropertySetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "PS_A" },
            SelectedPropertyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { PropertyKey.Format("PS_A", "Keep") }
        });

        Check(res.AllIdentical, "filtering to PS_A and Keep merges entities");
    }

    private static void TestWithoutPropertySetHandling()
    {
        var e1 = MakeEntity(0, "101", "L1", new[] { "PS" }, Text("PS", "K", "V"));
        var e2 = MakeEntity(1, "102", "L1", Array.Empty<string>());
        var e3 = MakeEntity(2, "103", "L1", Array.Empty<string>());

        var skipNoPs = PropertySetCompareCore.Analyze(new[] { e1, e2, e3 }, new PropertyCompareSettings { IncludeWithoutPropertySet = false });
        Check(skipNoPs.TotalEvaluatedCount == 1 && skipNoPs.SkippedWithoutPropertySetCount == 2, "skipped 2 entities without PS");

        var includeNoPs = PropertySetCompareCore.Analyze(new[] { e1, e2, e3 }, new PropertyCompareSettings { IncludeWithoutPropertySet = true });
        Check(includeNoPs.TotalEvaluatedCount == 3 && includeNoPs.Groups.Count == 2, "included no-PS group separately");
        Check(includeNoPs.Groups[1].HasNoPropertySet && includeNoPs.Groups[1].Entities.Count == 2, "no-PS group placed last with 2 items");
    }

    private static void TestCompareWithSampleMode()
    {
        var sample = MakeEntity(99, "AAA", "L0", new[] { "PS1", "PS2" },
            Text("PS1", "VatLieu", "C30"),
            Text("PS2", "HangMuc", "Cau"));

        var match = MakeEntity(0, "101", "L1", new[] { "PS1", "PS2" },
            Text("PS1", "VatLieu", "C30"),
            Text("PS2", "HangMuc", "Cau"));
        var diff1 = MakeEntity(1, "102", "L1", new[] { "PS1", "PS2" },
            Text("PS1", "VatLieu", "C25"),
            Text("PS2", "HangMuc", "Cau"));
        var diff1Clone = MakeEntity(2, "103", "L1", new[] { "PS1", "PS2" },
            Text("PS1", "VatLieu", "C25"),
            Text("PS2", "HangMuc", "Cau"));
        var missingPs = MakeEntity(3, "104", "L1", new[] { "PS1" },
            Text("PS1", "VatLieu", "C30"));

        var res = PropertySetCompareCore.Analyze(
            new[] { match, diff1, diff1Clone, missingPs },
            new PropertyCompareSettings { IsCompareWithSample = true },
            sample);

        Check(!res.AllIdentical, "sample compare detects differences");
        Check(res.Groups.Count == 3, "1 matching group + 2 distinct diff groups");
        Check(res.Groups[0].MatchesSample && res.Groups[0].Entities.Count == 1, "first group matches sample");
        Check(!res.Groups[1].MatchesSample && res.Groups[1].Entities.Count == 2, "identical diff entities grouped together");
        Check(res.Groups[1].PropertyDetails.Any(d => d.PropertyName == "VatLieu" && d.Status == PropertyDiffStatus.ValueDifferent), "ValueDifferent detected");
        Check(res.Groups[2].PropertyDetails.Any(d => d.PropertySetName == "PS2" && d.Status == PropertyDiffStatus.MissingPropertySet), "MissingPropertySet detected");
    }

    private static EntityPropertySnapshot MakeEntity(
        int idx,
        string handle,
        string layer,
        IEnumerable<string> psNames,
        params PropertyValueEntry[] values)
    {
        var psList = psNames.ToList();
        return new EntityPropertySnapshot
        {
            SourceIndex = idx,
            Handle = handle,
            EntityType = "3DSOLID",
            Layer = layer,
            AttachedPropertySetNames = psList,
            TotalAttachedPropertySetCount = psList.Count,
            Values = values.ToList()
        };
    }

    private static PropertyValueEntry Text(string ps, string prop, string val) => new()
    {
        PropertySetName = ps,
        PropertyName = prop,
        DataTypeName = "Text",
        Kind = PropertyValueKind.Text,
        DisplayValue = val
    };

    private static PropertyValueEntry Real(string ps, string prop, double val) => new()
    {
        PropertySetName = ps,
        PropertyName = prop,
        DataTypeName = "Real",
        Kind = PropertyValueKind.Real,
        NumericValue = val,
        DisplayValue = val.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)
    };

    private static void Check(bool cond, string label)
    {
        if (!cond) throw new InvalidOperationException("FAIL: " + label);
        _checks++;
    }
}
