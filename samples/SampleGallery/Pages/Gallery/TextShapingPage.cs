using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace SampleGallery.Pages;

/// <summary>HarfBuzz shaping and the bidirectional algorithm: ligatures, kerning, complex scripts, mixed-direction text and emoji.</summary>
public class TextShapingPage : SpecimenPage
{
	public TextShapingPage() : base("Text shaping", "Text is shaped with HarfBuzz and laid out with the Unicode Bidirectional Algorithm, so ligatures and kerning apply, Arabic letters join, Indic and Thai clusters form, and right-to-left text reads right to left, mixed with left-to-right words and numbers.")
	{
		Specimen("System font weights", "Apple's private system font names that MAUI apps set as FontFamily (.SFUI-Regular to .SFUI-Bold) give San Francisco at that weight; on other platforms they fall back to the default font. The last line is FontAttributes Bold.",
			new VerticalStackLayout
			{
				Spacing = 4,
				Children =
				{
					new Label { Text = ".SFUI-Regular: Projects", FontSize = 20, FontFamily = ".SFUI-Regular" },
					new Label { Text = ".SFUI-Medium: Projects", FontSize = 20, FontFamily = ".SFUI-Medium" },
					new Label { Text = ".SFUI-SemiBold: Projects", FontSize = 20, FontFamily = ".SFUI-SemiBold" },
					new Label { Text = ".SFUI-Bold: Projects", FontSize = 20, FontFamily = ".SFUI-Bold" },
					new Label { Text = "FontAttributes Bold: Projects", FontSize = 20, FontAttributes = FontAttributes.Bold },
				},
			});

		Specimen("Ligatures and kerning", "The fonts' own ligatures (fi, fl, ffi) and kerning pairs (AV, To, Wa), from their OpenType tables.",
			new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					Big("office affluent fjord", Theme.Display),
					Big("AVATAR · Toward · Wave", Theme.Display),
					Big("office affluent AVATAR Toward", null),
				},
			});

		Specimen("Arabic", "Letters join into their initial, medial and final forms, and the line runs right to left.",
			new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					Big("مرحبا بالعالم", null),
					Big("السلام عليكم ورحمة الله", null),
				},
			});

		Specimen("Hebrew mixed with English", "Each paragraph takes its direction from its first strong letter; English words and numbers inside keep their order, and brackets mirror.",
			new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					Big("שלום עולם! (Hello world) 2026", null),
					Big("The word שלום means peace (שָׁלוֹם).", null),
					new Label { Text = "FlowDirection RightToLeft: Hello, world!", FontSize = 18, FlowDirection = FlowDirection.RightToLeft },
				},
			});

		Specimen("Devanagari and Thai", "Conjuncts, vowel signs placed before their consonant, and stacked Thai marks are clusters HarfBuzz forms.",
			new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					Big("नमस्ते दुनिया — क्षत्रिय, हिन्दी", null),
					Big("สวัสดีชาวโลก น้ำใจ", null),
				},
			});

		Specimen("Emoji and CJK", "An emoji ZWJ sequence, a flag and a skin tone are each one grapheme: one caret stop, one backspace.",
			new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					Big("👨‍👩‍👧 🇯🇵 👍🏽 ❤️‍🔥", null),
					Big("你好，世界 · こんにちは · 안녕하세요", null),
				},
			});

		Specimen("Editing mixed text", "Arrow keys move the caret as drawn (visually, as on macOS); selections across a direction change can show as separate pieces; backspace deletes one grapheme.",
			new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					new Entry { Text = "abc שלום עולם def 123" },
					new Entry { Text = "مرحبا Hello بالعالم", FlowDirection = FlowDirection.RightToLeft },
					new Editor { Text = "Family 👨‍👩‍👧 and office fi ligature.\nשלום (world) עולם", HeightRequest = 90 },
				},
			});
	}

	static Label Big(string text, string? family) => new() { Text = text, FontSize = 24, FontFamily = family };
}
