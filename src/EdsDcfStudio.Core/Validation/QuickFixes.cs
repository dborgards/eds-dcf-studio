using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// The catalogue of quick fixes: for a finding, at most one repair that has one sensible outcome and
/// invents no information (docs/decisions/0020-quick-fixes.md).
/// </summary>
/// <remarks>
/// A repair is offered only after it was tried: it is made on the model, the text a save would write
/// is checked again, and it is taken back. A repair whose finding would still be reported, or whose
/// result cannot be written, is not offered. Several findings could be repaired by calling
/// <see cref="Find"/> again after each change.
/// </remarks>
public static partial class QuickFixes
{
    private static readonly string[] ListNames = ["MandatoryObjects", "OptionalObjects", "ManufacturerObjects"];

    private static readonly string[] ValueKeys = ["DefaultValue", "ParameterValue", "LowLimit", "HighLimit"];

    /// <summary>The repair of <paramref name="finding"/>; <see langword="null"/> when there is none.</summary>
    /// <param name="document">The document the finding is of. It is changed and restored while the repair is tried.</param>
    /// <param name="finding">The finding.</param>
    /// <param name="documents">The service that writes and validates the text.</param>
    /// <param name="options">The options the finding was found with; <see langword="null"/> means the base rules only.</param>
    /// <param name="rules">The project configuration the finding was found with; <see langword="null"/> means none.</param>
    public static QuickFix? Find(
        DeviceDocument document,
        DocumentFinding finding,
        IDeviceDocumentService documents,
        SourceValidationOptions? options = null,
        ProjectRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(documents);

        // Every fix answers a rule of the INI text, which XDD and XDC do not have.
        if (!document.Format.IsIni() || !finding.IsFromSource || Candidate(document, finding) is not { } fix)
        {
            return null;
        }

        document.NoteTrial();
        fix.Change.Apply();
        try
        {
            PendingText pending = documents.GetPendingText(document);
            if (pending.Error is not null || pending.Text is null)
            {
                return null;
            }

            DocumentCheck after = DocumentChecker.CheckText(document, documents, pending.Text, options, rules ?? ProjectRules.None);
            return after.Findings.Any(f => IsSameProblem(f, finding)) ? null : fix;
        }
        finally
        {
            fix.Change.Revert();
        }
    }

    // Lines, list positions and messages change with a repair; the rule and what it is about do not.
    private static bool IsSameProblem(DocumentFinding after, DocumentFinding before)
    {
        if (after.Code != before.Code || after.ObjectIndex != before.ObjectIndex || after.SubIndex != before.SubIndex)
        {
            return false;
        }

        // A finding of an object list names its object in the value of the entry only.
        return before.Code is "LST004" or "LST007"
            ? ParseIndex(after.Value) == ParseIndex(before.Value)
            : string.Equals(after.Key, before.Key, StringComparison.OrdinalIgnoreCase);
    }

    private static QuickFix? Candidate(DeviceDocument document, DocumentFinding finding)
        => finding.Code switch
        {
            "OBJ006" => SubNumber(document, finding),
            "OBJ007" => HighestSubIndex(document, finding),
            "FRM002" => NodeIdFirst(document, finding),
            "LST004" => OneEntry(document, finding),
            "LST005" or "LST007" => RightList(document, finding),
            _ => null,
        };

    // ARRAY and RECORD whose sub-objects the file lists one by one, all of them read.
    private static CanOpenObject? Composite(DeviceDocument document, DocumentFinding finding)
        => finding.ObjectIndex is { } index
            && document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? found)
            && found.ObjectType is CanOpenObjectType.Array or CanOpenObjectType.Record
            && !ObjectStructure.IsCompact(found)
            && ObjectStructure.UnloadedSubIndexes(document, index).Count == 0
                ? found
                : null;

    private static QuickFix? SubNumber(DeviceDocument document, DocumentFinding finding)
    {
        if (!IsKey(finding, "SubNumber")
            || finding.SubIndex is not null
            || Composite(document, finding) is not { SubNumber: { } stated and > 0 } target)
        {
            return null;
        }

        // FFh is not counted (CiA 306).
        int count = target.SubObjects.Keys.Count(k => k != 0xFF);
        if (count == 0 || count == stated || count > byte.MaxValue)
        {
            return null;
        }

        // A count above the sections may mean that descriptions are missing. Only when sub-index 0
        // names the highest described sub-index does nothing else say so.
        if (stated > count && !(target.SubObjects.GetValueOrDefault((byte)0) is { } zero
            && ValueNotation.TryParseInteger(zero.ParameterValue ?? zero.DefaultValue ?? string.Empty, out BigInteger announced)
            && announced == ObjectStructure.Highest(target)))
        {
            return null;
        }

        var number = (byte)count;
        return new QuickFix(
            QuickFixKind.SetSubNumber,
            new StructureChange(target.Index, null, () => target.SubNumber = number, () => target.SubNumber = stated))
        {
            Key = "SubNumber",
            Value = number.ToString(CultureInfo.InvariantCulture),
        };
    }

    // Only a value below the highest described sub-index: that sub-object is there, so the value is
    // wrong. A value above it may announce a sub-object whose description is missing.
    private static QuickFix? HighestSubIndex(DeviceDocument document, DocumentFinding finding)
    {
        bool configured = IsKey(finding, "ParameterValue");
        if ((!configured && !IsKey(finding, "DefaultValue"))
            || finding.SubIndex is not 0
            || Composite(document, finding) is not { } target
            || !target.SubObjects.TryGetValue(0, out CanOpenSubObject? zero))
        {
            return null;
        }

        string? before = configured ? zero.ParameterValue : zero.DefaultValue;
        byte highest = ObjectStructure.Highest(target);
        if (before is null || !ValueNotation.TryParseInteger(before.Trim(), out BigInteger announced) || announced >= highest)
        {
            return null;
        }

        string after = ObjectStructure.Spell(before.Trim(), highest);
        Action<string?> set = configured ? v => zero.ParameterValue = v : v => zero.DefaultValue = v!;
        return new QuickFix(
            QuickFixKind.SetHighestSubIndex,
            new StructureChange(target.Index, 0, () => set(after), () => set(before)))
        {
            Key = configured ? "ParameterValue" : "DefaultValue",
            Value = after,
        };
    }

    private static QuickFix? NodeIdFirst(DeviceDocument document, DocumentFinding finding)
    {
        if (finding.ObjectIndex is not { } index
            || ValueKeys.FirstOrDefault(k => IsKey(finding, k)) is not { } key
            || !document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? found))
        {
            return null;
        }

        string? before;
        Action<string?> set;
        if (finding.SubIndex is { } sub)
        {
            if (!found.SubObjects.TryGetValue(sub, out CanOpenSubObject? part))
            {
                return null;
            }

            (before, set) = key switch
            {
                "DefaultValue" => (part.DefaultValue, (Action<string?>)(v => part.DefaultValue = v!)),
                "ParameterValue" => (part.ParameterValue, v => part.ParameterValue = v),
                "LowLimit" => (part.LowLimit, v => part.LowLimit = v),
                _ => (part.HighLimit, v => part.HighLimit = v),
            };
        }
        else
        {
            (before, set) = key switch
            {
                "DefaultValue" => (found.DefaultValue, (Action<string?>)(v => found.DefaultValue = v!)),
                "ParameterValue" => (found.ParameterValue, v => found.ParameterValue = v),
                "LowLimit" => (found.LowLimit, v => found.LowLimit = v),
                _ => (found.HighLimit, v => found.HighLimit = v),
            };
        }

        // The model's value is the one the finding quotes: not another line the reader did not take.
        if (before is null
            || (finding.Value is { } quoted && quoted.Trim() != before.Trim())
            || NumberPlusNodeId().Match(before) is not { Success: true } match)
        {
            return null;
        }

        string after = "$NODEID+" + match.Groups["number"].Value;
        return new QuickFix(
            QuickFixKind.PutNodeIdFirst,
            new StructureChange(index, finding.SubIndex, () => set(after), () => set(before)))
        {
            Key = key,
            Value = after,
        };
    }

    private static QuickFix? OneEntry(DeviceDocument document, DocumentFinding finding)
    {
        ObjectDictionary dictionary = document.ObjectDictionary;
        if (ParseIndex(finding.Value) is not { } index || !dictionary.Objects.ContainsKey(index))
        {
            return null;
        }

        List<ushort>[] lists = ObjectStructure.Lists(dictionary);
        List<ushort>[] naming = [.. lists.Where(l => l.Contains(index))];
        if (lists.Sum(l => l.Count(i => i == index)) < 2)
        {
            return null;
        }

        // Named by one list only, that one keeps it. Else the list the index belongs in, unless
        // [MandatoryObjects] names it too: that list may hold any object, so which entry is
        // meant is not known.
        List<ushort> natural = ObjectStructure.ListFor(dictionary, index);
        List<ushort>? keeper = naming.Length == 1
            ? naming[0]
            : naming.Contains(natural) && (natural == dictionary.MandatoryObjects || !naming.Contains(dictionary.MandatoryObjects))
                ? natural
                : null;
        if (keeper is null)
        {
            return null;
        }

        return ListChange(QuickFixKind.RemoveDuplicateEntries, dictionary, index, keeper, () =>
        {
            int first = keeper.IndexOf(index);
            foreach (List<ushort> list in lists)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (list[i] == index && !(list == keeper && i == first))
                    {
                        list.RemoveAt(i);
                    }
                }
            }
        });
    }

    private static QuickFix? RightList(DeviceDocument document, DocumentFinding finding)
    {
        ObjectDictionary dictionary = document.ObjectDictionary;

        // LST005 sits on the object's section, LST007 on the list entry.
        ushort? named = finding.Code == "LST005" ? finding.ObjectIndex : ParseIndex(finding.Value);
        if (named is not { } index || !dictionary.Objects.ContainsKey(index))
        {
            return null;
        }

        List<ushort>[] lists = ObjectStructure.Lists(dictionary);
        List<ushort> target = ObjectStructure.ListFor(dictionary, index);
        if (lists.Sum(l => l.Count(i => i == index)) != 1 || target.Contains(index))
        {
            return null;
        }

        return ListChange(QuickFixKind.MoveToObjectList, dictionary, index, target, () =>
        {
            foreach (List<ushort> list in lists)
            {
                list.Remove(index);
            }

            target.Add(index);
        });
    }

    // A change of the object lists, taken back by putting every entry where it was.
    private static QuickFix ListChange(QuickFixKind kind, ObjectDictionary dictionary, ushort index, List<ushort> keeper, Action change)
    {
        List<ushort>[] lists = ObjectStructure.Lists(dictionary);
        ushort[][] before = [];
        return new QuickFix(
            kind,
            new StructureChange(
                index,
                null,
                () =>
                {
                    before = [.. lists.Select(l => l.ToArray())];
                    change();
                },
                () =>
                {
                    for (int i = 0; i < lists.Length; i++)
                    {
                        lists[i].Clear();
                        lists[i].AddRange(before[i]);
                    }
                }))
        {
            ObjectList = ListNames[Array.IndexOf(lists, keeper)],
        };
    }

    private static bool IsKey(DocumentFinding finding, string key)
        => string.Equals(finding.Key, key, StringComparison.OrdinalIgnoreCase);

    private static ushort? ParseIndex(string? text)
        => text is not null
            && ValueNotation.TryParseInteger(text.Trim(), out BigInteger number)
            && number >= 0 && number <= ushort.MaxValue
                ? (ushort)number
                : null;

    [GeneratedRegex(@"^\s*(?<number>0[xX][0-9a-fA-F]+|[0-9]+)\s*\+\s*\$NODEID\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberPlusNodeId();
}
