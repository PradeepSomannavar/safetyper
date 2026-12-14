using System.Globalization;

namespace Safetyper.Windows;

internal readonly record struct RewriteEdit(int Offset, string Original, string Replacement)
{
    public static RewriteEdit Find(string original, string replacement)
    {
        var before = StringInfo.ParseCombiningCharacters(original);
        var after = StringInfo.ParseCombiningCharacters(replacement);
        var first = 0;
        while (first < Math.Min(before.Length, after.Length) &&
            Element(original, before, first).SequenceEqual(Element(replacement, after, first)))
            first++;
        var endBefore = before.Length;
        var endAfter = after.Length;
        while (endBefore > first && endAfter > first &&
            Element(original, before, endBefore - 1).SequenceEqual(Element(replacement, after, endAfter - 1)))
        {
            endBefore--;
            endAfter--;
        }

        // An insertion needs a nonempty accessibility range. Include the preceding
        // text element, or the following one when inserting at the start.
        if (first == endBefore && first != 0)
            first--;
        else if (first == endBefore && endBefore < before.Length)
        {
            endBefore++;
            endAfter++;
        }
        var offset = At(original, before, first);
        return new RewriteEdit(offset, original[offset..At(original, before, endBefore)],
            replacement[At(replacement, after, first)..At(replacement, after, endAfter)]);
    }

    private static int At(string text, int[] offsets, int index) =>
        index == offsets.Length ? text.Length : offsets[index];

    private static ReadOnlySpan<char> Element(string text, int[] offsets, int index) =>
        text.AsSpan(offsets[index], At(text, offsets, index + 1) - offsets[index]);
}
