namespace Microsoft.Maui.Platform.MauiGraphics.Text;

/// <summary>The Unicode Bidi_Class of a character (UAX #9, table 4).</summary>
public enum BidiClass : byte
{
	L, R, AL, EN, ES, ET, AN, CS, NSM, BN, B, S, WS, ON, LRE, LRO, RLE, RLO, PDF, LRI, RLI, FSI, PDI,
}

/// <summary>
/// The Unicode Bidirectional Algorithm (UAX #9) for one paragraph: explicit embeddings, overrides and isolates
/// (X1-X10), weak and neutral types (W1-W7, N0 bracket pairs, N1-N2), implicit levels (I1-I2), the separator and
/// trailing whitespace reset (L1) and visual reordering of a line (L2). Character data comes from the Unicode
/// Character Database (<c>Bidi.Data.cs</c>, generated); no ICU, so it runs the same on every host. Mirroring of
/// brackets in right-to-left runs is HarfBuzz's job when it shapes them.
/// </summary>
public static partial class Bidi
{
	const int MaxDepth = 125;

	static readonly BidiClass[] Ascii = CreateAscii();

	static BidiClass[] CreateAscii()
	{
		var table = new BidiClass[128];
		for (var c = 0; c < 128; c++)
			table[c] = Lookup(c);
		return table;
	}

	/// <summary>The Bidi_Class of a code point.</summary>
	public static BidiClass GetClass(int codepoint)
	{
		if (codepoint is >= 0 and < 128)
			return Ascii[codepoint];
		return codepoint is < 0 or > 0x10FFFF ? BidiClass.L : Lookup(codepoint);
	}

	static BidiClass Lookup(int codepoint)
	{
		var starts = RangeStarts;
		int lo = 0, hi = starts.Length - 1;
		while (lo < hi)
		{
			var mid = (lo + hi + 1) >> 1;
			if (starts[mid] <= codepoint)
				lo = mid;
			else
				hi = mid - 1;
		}
		return (BidiClass)RangeClasses[lo];
	}

	/// <summary>True when the text holds any right-to-left character (or explicit directional formatting), so it needs the algorithm at all.</summary>
	public static bool NeedsBidi(ReadOnlySpan<char> text)
	{
		for (var i = 0; i < text.Length; i++)
		{
			var c = text[i];
			if (c >= 0x0590 && (c is >= '֐' and <= 'ࣿ' or >= '\u200E' and <= '\u200F' or >= '\u202A' and <= '\u202E'
				or >= '\u2066' and <= '\u2069' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= '﻿' or >= '\uD802' and <= '\uD803' or '\uD83A' or '\uD83B'))
				return true;
		}
		return false;
	}

	/// <summary>The classes of each UTF-16 unit (both halves of a surrogate pair take the code point's class).</summary>
	public static BidiClass[] GetClasses(ReadOnlySpan<char> text)
	{
		var classes = new BidiClass[text.Length];
		for (var i = 0; i < text.Length; i++)
		{
			var c = text[i];
			if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
			{
				classes[i] = classes[i + 1] = GetClass(char.ConvertToUtf32(c, text[i + 1]));
				i++;
			}
			else
			{
				classes[i] = GetClass(c);
			}
		}
		return classes;
	}

	/// <summary>
	/// The paragraph level by the "first strong" rule (P2, P3): 1 when the first strong character outside isolates is
	/// right-to-left, 0 when it is left-to-right, <paramref name="fallback"/> when there is none.
	/// </summary>
	public static int FirstStrongLevel(ReadOnlySpan<char> text, int fallback = 0)
	{
		var level = FirstStrong(GetClasses(text), 0, text.Length, false);
		return level < 0 ? fallback : level;
	}

	static int FirstStrong(BidiClass[] types, int from, int to, bool stopAtUnmatchedPdi)
	{
		var isolates = 0;
		for (var i = from; i < to; i++)
		{
			var t = types[i];
			if (t is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI)
			{
				isolates++;
			}
			else if (t == BidiClass.PDI)
			{
				if (isolates > 0)
					isolates--;
				else if (stopAtUnmatchedPdi)
					return -1;
			}
			else if (isolates == 0 && t == BidiClass.L)
			{
				return 0;
			}
			else if (isolates == 0 && t is BidiClass.R or BidiClass.AL)
			{
				return 1;
			}
		}
		return -1;
	}

	/// <summary>
	/// Resolves the embedding level of each UTF-16 unit of one paragraph. <paramref name="paragraphLevel"/> is 0 (left
	/// to right), 1 (right to left) or -1 to take it from the first strong character (left to right when none);
	/// <paramref name="resolvedParagraphLevel"/> returns the level used. Characters X9 removes (embedding controls,
	/// boundary neutrals) take their neighbor's level. L1 is applied for the whole paragraph as one line.
	/// </summary>
	public static byte[] GetLevels(ReadOnlySpan<char> text, int paragraphLevel, out int resolvedParagraphLevel)
		=> GetLevels(text, GetClasses(text), paragraphLevel, out resolvedParagraphLevel);

	/// <summary>As <see cref="GetLevels(ReadOnlySpan{char}, int, out int)"/>, with the classes already looked up (they are not changed).</summary>
	public static byte[] GetLevels(ReadOnlySpan<char> text, BidiClass[] classes, int paragraphLevel, out int resolvedParagraphLevel)
	{
		var n = classes.Length;
		var originalTypes = classes;
		var types = (BidiClass[])classes.Clone();
		var levels = new byte[n];

		// Matching isolate initiators and PDIs (BD9).
		var matchingPdi = new int[n];
		var matchingInitiator = new int[n];
		Array.Fill(matchingPdi, -1);
		Array.Fill(matchingInitiator, -1);
		var openIsolates = new Stack<int>();
		for (var i = 0; i < n; i++)
		{
			var t = types[i];
			if (t is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI)
			{
				openIsolates.Push(i);
			}
			else if (t == BidiClass.PDI && openIsolates.Count > 0)
			{
				var start = openIsolates.Pop();
				matchingPdi[start] = i;
				matchingInitiator[i] = start;
			}
			else if (t == BidiClass.B)
			{
				openIsolates.Clear();
			}
		}

		var baseLevel = paragraphLevel is 0 or 1 ? paragraphLevel : Math.Max(0, FirstStrong(types, 0, n, false));
		resolvedParagraphLevel = baseLevel;
		if (n == 0)
			return levels;

		ResolveExplicit(types, levels, matchingPdi, baseLevel);

		// X9: embedding controls and boundary neutrals drop out (kept in place as BN, skipped below).
		var removed = new bool[n];
		for (var i = 0; i < n; i++)
		{
			if (originalTypes[i] is BidiClass.RLE or BidiClass.LRE or BidiClass.RLO or BidiClass.LRO or BidiClass.PDF or BidiClass.BN)
			{
				removed[i] = true;
				types[i] = BidiClass.BN;
			}
		}

		// The types after the explicit rules (overrides applied), for N0's NSM rule.
		var explicitTypes = (BidiClass[])types.Clone();

		foreach (var sequence in IsolatingRunSequences(types, levels, removed, matchingPdi, matchingInitiator, baseLevel))
			ResolveSequence(text, sequence, types, explicitTypes, levels, baseLevel);

		// Removed characters take the level of the character before them (or the paragraph's).
		for (var i = 0; i < n; i++)
		{
			if (removed[i])
				levels[i] = i > 0 ? levels[i - 1] : (byte)baseLevel;
		}

		ApplyL1(originalTypes, levels, 0, n, baseLevel);
		return levels;
	}

	static void ResolveExplicit(BidiClass[] types, byte[] levels, int[] matchingPdi, int baseLevel)
	{
		var n = types.Length;
		var levelStack = new byte[MaxDepth + 2];
		var overrideStack = new BidiClass[MaxDepth + 2];
		var isolateStack = new bool[MaxDepth + 2];
		var depth = 0;
		levelStack[0] = (byte)baseLevel;
		overrideStack[0] = BidiClass.ON;
		depth = 1;
		var overflowIsolates = 0;
		var overflowEmbeddings = 0;
		var validIsolates = 0;

		for (var i = 0; i < n; i++)
		{
			var t = types[i];
			var level = levelStack[depth - 1];
			var over = overrideStack[depth - 1];
			switch (t)
			{
				case BidiClass.RLE or BidiClass.LRE or BidiClass.RLO or BidiClass.LRO:
				{
					var rtl = t is BidiClass.RLE or BidiClass.RLO;
					var next = rtl ? (level + 1) | 1 : (level + 2) & ~1;
					levels[i] = level;
					if (next <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
					{
						levelStack[depth] = (byte)next;
						overrideStack[depth] = t == BidiClass.RLO ? BidiClass.R : t == BidiClass.LRO ? BidiClass.L : BidiClass.ON;
						isolateStack[depth] = false;
						depth++;
					}
					else if (overflowIsolates == 0)
					{
						overflowEmbeddings++;
					}
					break;
				}
				case BidiClass.RLI or BidiClass.LRI or BidiClass.FSI:
				{
					levels[i] = level;
					if (over != BidiClass.ON)
						types[i] = over;
					var rtl = t == BidiClass.RLI
						|| (t == BidiClass.FSI && FirstStrong(types, i + 1, matchingPdi[i] >= 0 ? matchingPdi[i] : n, true) == 1);
					var next = rtl ? (level + 1) | 1 : (level + 2) & ~1;
					if (next <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
					{
						validIsolates++;
						levelStack[depth] = (byte)next;
						overrideStack[depth] = BidiClass.ON;
						isolateStack[depth] = true;
						depth++;
					}
					else
					{
						overflowIsolates++;
					}
					break;
				}
				case BidiClass.PDI:
				{
					if (overflowIsolates > 0)
					{
						overflowIsolates--;
					}
					else if (validIsolates > 0)
					{
						overflowEmbeddings = 0;
						while (!isolateStack[depth - 1])
							depth--;
						depth--;
						validIsolates--;
					}
					levels[i] = levelStack[depth - 1];
					if (overrideStack[depth - 1] != BidiClass.ON)
						types[i] = overrideStack[depth - 1];
					break;
				}
				case BidiClass.PDF:
				{
					if (overflowIsolates == 0)
					{
						if (overflowEmbeddings > 0)
							overflowEmbeddings--;
						else if (!isolateStack[depth - 1] && depth >= 2)
							depth--;
					}
					levels[i] = level;
					break;
				}
				case BidiClass.B:
					levels[i] = (byte)baseLevel;
					break;
				case BidiClass.BN:
					levels[i] = level;
					break;
				default:
					levels[i] = level;
					if (over != BidiClass.ON)
						types[i] = over;
					break;
			}
		}
	}

	sealed class Sequence
	{
		public required int[] Indexes;
		public required int Level;
		public required BidiClass Sos;
		public required BidiClass Eos;
	}

	static List<Sequence> IsolatingRunSequences(BidiClass[] types, byte[] levels, bool[] removed, int[] matchingPdi, int[] matchingInitiator, int baseLevel)
	{
		var n = types.Length;
		// Level runs over the characters X9 keeps (BD7).
		var runs = new List<List<int>>();
		var runOf = new int[n];
		var current = new List<int>();
		var currentLevel = -1;
		foreach (var i in Enumerable.Range(0, n).Where(i => !removed[i]))
		{
			if (levels[i] != currentLevel && current.Count > 0)
			{
				runs.Add(current);
				current = new List<int>();
			}
			currentLevel = levels[i];
			runOf[i] = runs.Count;
			current.Add(i);
		}
		if (current.Count > 0)
			runs.Add(current);

		var sequences = new List<Sequence>();
		foreach (var run in runs.Where(r => !(types[r[0]] == BidiClass.PDI && matchingInitiator[r[0]] >= 0)))
		{
			var indexes = new List<int>(run);
			var last = run[^1];
			while (types[last] is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI && matchingPdi[last] >= 0 && !removed[matchingPdi[last]])
			{
				var nextRun = runs[runOf[matchingPdi[last]]];
				indexes.AddRange(nextRun);
				last = nextRun[^1];
			}

			var first = indexes[0];
			var level = levels[first];
			var before = first - 1;
			while (before >= 0 && removed[before])
				before--;
			var beforeLevel = before >= 0 ? levels[before] : baseLevel;

			int afterLevel;
			if (types[last] is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI)
			{
				afterLevel = baseLevel;
			}
			else
			{
				var after = last + 1;
				while (after < n && removed[after])
					after++;
				afterLevel = after < n ? levels[after] : baseLevel;
			}

			sequences.Add(new Sequence
			{
				Indexes = indexes.ToArray(),
				Level = level,
				Sos = (Math.Max(level, beforeLevel) & 1) == 1 ? BidiClass.R : BidiClass.L,
				Eos = (Math.Max(level, afterLevel) & 1) == 1 ? BidiClass.R : BidiClass.L,
			});
		}
		return sequences;
	}

	static bool IsIsolateControl(BidiClass t) => t is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI;

	static bool IsNeutral(BidiClass t) => t is BidiClass.B or BidiClass.S or BidiClass.WS or BidiClass.ON || IsIsolateControl(t);

	static void ResolveSequence(ReadOnlySpan<char> text, Sequence sequence, BidiClass[] allTypes, BidiClass[] explicitTypes, byte[] levels, int baseLevel)
	{
		var idx = sequence.Indexes;
		var len = idx.Length;
		var t = new BidiClass[len];
		for (var k = 0; k < len; k++)
			t[k] = allTypes[idx[k]];

		// W1: NSM takes the type of the character before it (ON after an isolate control).
		for (var k = 0; k < len; k++)
		{
			if (t[k] == BidiClass.NSM)
				t[k] = k == 0 ? sequence.Sos : IsIsolateControl(t[k - 1]) ? BidiClass.ON : t[k - 1];
		}

		// W2: EN after AL becomes AN. W3: AL becomes R.
		var lastStrong = sequence.Sos;
		for (var k = 0; k < len; k++)
		{
			if (t[k] is BidiClass.L or BidiClass.R or BidiClass.AL)
				lastStrong = t[k];
			else if (t[k] == BidiClass.EN && lastStrong == BidiClass.AL)
				t[k] = BidiClass.AN;
		}
		for (var k = 0; k < len; k++)
		{
			if (t[k] == BidiClass.AL)
				t[k] = BidiClass.R;
		}

		// W4: a single separator between two numbers of the same kind joins them.
		for (var k = 1; k < len - 1; k++)
		{
			if (t[k] == BidiClass.ES && t[k - 1] == BidiClass.EN && t[k + 1] == BidiClass.EN)
				t[k] = BidiClass.EN;
			else if (t[k] == BidiClass.CS && t[k - 1] == BidiClass.EN && t[k + 1] == BidiClass.EN)
				t[k] = BidiClass.EN;
			else if (t[k] == BidiClass.CS && t[k - 1] == BidiClass.AN && t[k + 1] == BidiClass.AN)
				t[k] = BidiClass.AN;
		}

		// W5: terminators next to European numbers become numbers.
		for (var k = 0; k < len; k++)
		{
			if (t[k] == BidiClass.ET)
			{
				var end = k;
				while (end < len && t[end] == BidiClass.ET)
					end++;
				var touches = (k > 0 && t[k - 1] == BidiClass.EN) || (end < len && t[end] == BidiClass.EN);
				if (touches)
				{
					for (var j = k; j < end; j++)
						t[j] = BidiClass.EN;
				}
				k = end - 1;
			}
		}

		// W6: remaining separators and terminators are neutral.
		for (var k = 0; k < len; k++)
		{
			if (t[k] is BidiClass.ES or BidiClass.ET or BidiClass.CS)
				t[k] = BidiClass.ON;
		}

		// W7: European numbers after L are L.
		lastStrong = sequence.Sos;
		for (var k = 0; k < len; k++)
		{
			if (t[k] is BidiClass.L or BidiClass.R)
				lastStrong = t[k];
			else if (t[k] == BidiClass.EN && lastStrong == BidiClass.L)
				t[k] = BidiClass.L;
		}

		ResolveBrackets(text, sequence, t, explicitTypes);

		// N1, N2: neutrals between two strong types of the same direction take it; others the embedding direction.
		var embedding = (sequence.Level & 1) == 1 ? BidiClass.R : BidiClass.L;
		for (var k = 0; k < len; k++)
		{
			if (IsNeutral(t[k]))
			{
				var end = k;
				while (end < len && IsNeutral(t[end]))
					end++;
				var before = k == 0 ? sequence.Sos : StrongForNeutrals(t[k - 1]);
				var after = end >= len ? sequence.Eos : StrongForNeutrals(t[end]);
				var resolved = before == after ? before : embedding;
				for (var j = k; j < end; j++)
					t[j] = resolved;
				k = end - 1;
			}
		}

		// I1, I2: implicit levels.
		for (var k = 0; k < len; k++)
		{
			var level = sequence.Level;
			if ((level & 1) == 0)
			{
				if (t[k] == BidiClass.R)
					level += 1;
				else if (t[k] is BidiClass.AN or BidiClass.EN)
					level += 2;
			}
			else if (t[k] is BidiClass.L or BidiClass.EN or BidiClass.AN)
			{
				level += 1;
			}
			levels[idx[k]] = (byte)level;
		}
	}

	// For N0 and N1, numbers count as right-to-left.
	static BidiClass StrongForNeutrals(BidiClass t) => t is BidiClass.EN or BidiClass.AN ? BidiClass.R : t;

	static int BracketIndex(ReadOnlySpan<int> table, int c)
	{
		// U+2329/U+232A are canonically equivalent to U+3008/U+3009.
		var normalized = c switch { 0x2329 => 0x3008, 0x232A => 0x3009, _ => c };
		return table.IndexOf(normalized);
	}

	static void ResolveBrackets(ReadOnlySpan<char> text, Sequence sequence, BidiClass[] t, BidiClass[] explicitTypes)
	{
		var idx = sequence.Indexes;
		var len = idx.Length;
		var pairs = new List<(int Open, int Close)>();
		var stack = new List<(int Bracket, int Position)>();
		var overflow = false;
		for (var k = 0; k < len && !overflow; k++)
		{
			if (t[k] == BidiClass.ON)
			{
				int c = text[idx[k]];
				var open = BracketIndex(OpeningBrackets, c);
				var close = open >= 0 ? -1 : BracketIndex(ClosingBrackets, c);
				if (open >= 0)
				{
					if (stack.Count == 63)
						overflow = true;
					else
						stack.Add((open, k));
				}
				else if (close >= 0)
				{
					var match = stack.FindLastIndex(s => s.Bracket == close);
					if (match >= 0)
					{
						pairs.Add((stack[match].Position, k));
						stack.RemoveRange(match, stack.Count - match);
					}
				}
			}
		}
		if (overflow)
			return;

		pairs.Sort((a, b) => a.Open.CompareTo(b.Open));
		var embedding = (sequence.Level & 1) == 1 ? BidiClass.R : BidiClass.L;
		var opposite = embedding == BidiClass.L ? BidiClass.R : BidiClass.L;
		foreach (var (open, close) in pairs)
		{
			var foundEmbedding = false;
			var foundOpposite = false;
			for (var k = open + 1; k < close; k++)
			{
				var s = StrongForNeutrals(t[k]);
				if (s == embedding)
					foundEmbedding = true;
				else if (s == opposite)
					foundOpposite = true;
			}

			BidiClass? resolved = null;
			if (foundEmbedding)
			{
				resolved = embedding;
			}
			else if (foundOpposite)
			{
				var context = sequence.Sos;
				for (var k = open - 1; k >= 0; k--)
				{
					var s = StrongForNeutrals(t[k]);
					if (s is BidiClass.L or BidiClass.R)
					{
						context = s;
						break;
					}
				}
				resolved = context == opposite ? opposite : embedding;
			}

			if (resolved is { } direction)
			{
				SetBracket(open, direction);
				SetBracket(close, direction);
			}
		}

		void SetBracket(int k, BidiClass direction)
		{
			t[k] = direction;
			// NSMs that followed the bracket take its new type too.
			for (var j = k + 1; j < len && explicitTypes[idx[j]] == BidiClass.NSM; j++)
				t[j] = direction;
		}
	}

	/// <summary>
	/// L1 for a line <paramref name="start"/>..<paramref name="end"/>: segment and paragraph separators, and the
	/// whitespace and isolate controls before them or at the end of the line, return to the paragraph level.
	/// </summary>
	public static void ApplyL1(BidiClass[] originalTypes, byte[] levels, int start, int end, int paragraphLevel)
	{
		var trailing = true;
		for (var i = end - 1; i >= start; i--)
		{
			var t = originalTypes[i];
			if (t is BidiClass.S or BidiClass.B)
			{
				levels[i] = (byte)paragraphLevel;
				trailing = true;
			}
			else if (trailing && (t is BidiClass.WS or BidiClass.BN or BidiClass.LRE or BidiClass.RLE or BidiClass.LRO or BidiClass.RLO or BidiClass.PDF || IsIsolateControl(t)))
			{
				levels[i] = (byte)paragraphLevel;
			}
			else
			{
				trailing = false;
			}
		}
	}

	/// <summary>
	/// L2: the visual order of items with the given levels, as indexes into <paramref name="levels"/> from left to
	/// right (from the highest level down to the lowest odd level, each maximal run at or above it is reversed).
	/// </summary>
	public static int[] VisualOrder(ReadOnlySpan<byte> levels)
	{
		var order = new int[levels.Length];
		for (var i = 0; i < order.Length; i++)
			order[i] = i;
		if (levels.Length == 0)
			return order;

		byte highest = 0, lowestOdd = byte.MaxValue;
		foreach (var level in levels)
		{
			highest = Math.Max(highest, level);
			if ((level & 1) == 1)
				lowestOdd = Math.Min(lowestOdd, level);
		}

		for (int level = highest; level >= lowestOdd && level > 0; level--)
		{
			var i = 0;
			while (i < order.Length)
			{
				if (levels[order[i]] >= level)
				{
					var end = i;
					while (end < order.Length && levels[order[end]] >= level)
						end++;
					Array.Reverse(order, i, end - i);
					i = end;
				}
				else
				{
					i++;
				}
			}
		}
		return order;
	}
}
