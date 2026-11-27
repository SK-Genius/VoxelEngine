using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Copied from SPO_CS/src/Common/mJNI.cs. Collections and InvalidDataException
// replace SPO's streams, result and tree types; the JNI grammar is unchanged.
public static class mJNI
{
	public sealed record tEntry(tText Key, (tInt32 LineNr, tText Line)[] Lines, tInt32 KeyLineNr);

	public static (tInt32 LineNr, tText Line)[] ToLines(tText aText, tInt32 aLineOffset = 0) =>
	aText
	.Replace("\r\n", "\n")
	.Replace('\r', '\n')
	.Split('\n')
	.Select((aLine, aIndex) => (aLineOffset + 1 + aIndex, aLine))
	.ToArray();

	public static tText ToText(IEnumerable<(tInt32 LineNr, tText Line)> aLines) =>
	tText.Join("\n", aLines.Select(aLine => aLine.Line));

	public static tEntry[] ParseList(tText aText, tText aSrcName) => ParseList(ToLines(aText), aSrcName);

	public static tEntry[] ParseList(IReadOnlyList<(tInt32 LineNr, tText Line)> aLines, tText aSrcName)
	{
		var Entries = new List<tEntry>();
		static tBool Ignored(tText aLine) => tText.IsNullOrWhiteSpace(aLine) || aLine.TrimStart().StartsWith('#');
		InvalidDataException Error(tInt32 aLine, tText aMessage) => new($"{aSrcName}:{aLine}: {aMessage}");

		for (var Index = 0; Index < aLines.Count; Index += 1)
		{
			var (LineNr, Line) = aLines[Index];
			
			if (Ignored(Line))
			{
				continue;
			}
			
			var Header = Line.Trim();
			var Equals = Line.IndexOf('=');
			var Multiline = Equals < 0 && Header.EndsWith(':');

			if (Header.StartsWith('|') || (Equals < 0 && !Multiline))
			{
				throw Error(LineNr, "Expected key=value or key: followed by | lines.");
			}

			var Key = Multiline ? Header[..^1].Trim() : Line[..Equals].Trim();
			
			if (Key.Length == 0)
			{
				throw Error(LineNr, "Expected a nonempty key.");
			}
			
			var Value = new List<(tInt32 LineNr, tText Line)>();

			if (Multiline)
			{
				while (Index + 1 < aLines.Count)
				{
					var Next = aLines[Index + 1];

					if (Next.Line.StartsWith('|'))
					{
						Value.Add((Next.LineNr, Next.Line[1..]));
					}
					else if (!Ignored(Next.Line))
					{
						break;
					}

					Index += 1;
				}
			}
			else
			{
				Value.Add((LineNr, Line[(Equals + 1)..]));
			}

			Entries.Add(new(Key, Value.ToArray(), LineNr));
		}

		return Entries.ToArray();
	}

	public static Dictionary<tText, tEntry> ParseTree(IReadOnlyList<(tInt32 LineNr, tText Line)> aLines, tText aSrcName)
	{
		var Tree = new Dictionary<tText, tEntry>(StringComparer.Ordinal);

		foreach (var Entry in ParseList(aLines, aSrcName))
		{
			if (!Tree.TryAdd(Entry.Key, Entry))
			{
				throw new InvalidDataException($"{aSrcName}:{Entry.KeyLineNr}: Duplicate key '{Entry.Key}'.");
			}
		}

		return Tree;
	}
}