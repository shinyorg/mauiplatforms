using Microsoft.Maui.Graphics;

namespace Bench;

/// <summary>Deterministic content: every head shows the same text, colors and counts.</summary>
public static class BenchData
{
	public static readonly Color Accent = Color.FromArgb("#5B3FE0");
	public static readonly Color Surface = Color.FromArgb("#F1EEFA");
	public static readonly Color Text = Color.FromArgb("#1B1530");
	public static readonly Color Muted = Color.FromArgb("#6A6483");

	static readonly string[] Projects = ["Garden", "Kitchen remodel", "Conference talk", "Tax return", "Road trip", "Piano"];
	static readonly string[] Verbs = ["Call", "Email", "Buy", "Book", "Fix", "Plan", "Write", "Review", "Clean", "Send"];
	static readonly string[] Things = ["the plumber", "seeds for spring", "the slides", "flights", "the gutter", "a birthday gift", "the draft", "receipts", "the car", "an invoice"];
	static readonly Color[] Palette = [Color.FromArgb("#5B3FE0"), Color.FromArgb("#E0533F"), Color.FromArgb("#2E9E6B"), Color.FromArgb("#D99A1E"), Color.FromArgb("#2F7FD8"), Color.FromArgb("#B03FB9")];

	public static IReadOnlyList<ProjectItem> ProjectItems { get; } = Enumerable.Range(0, Projects.Length)
		.Select(i => new ProjectItem(Projects[i], $"{3 + i * 2} tasks · {10 + i * 13 % 80}% done", (10 + i * 13 % 80) / 100.0, Palette[i % Palette.Length]))
		.ToList();

	public static IReadOnlyList<TaskItem> Tasks(int count) => Enumerable.Range(0, count)
		.Select(i => new TaskItem(
			$"{Verbs[i % Verbs.Length]} {Things[i * 7 % Things.Length]}",
			$"{Projects[i % Projects.Length]} · due {1 + i % 28} Jan",
			i % 3 == 0,
			Palette[i % Palette.Length],
			i % 4 == 0 ? "urgent" : i % 4 == 1 ? "home" : i % 4 == 2 ? "work" : "later"))
		.ToList();

	/// <summary>Seven days of completed-task counts for the chart.</summary>
	public static readonly int[] Week = [4, 7, 3, 9, 6, 2, 8];
}

public sealed record ProjectItem(string Name, string Detail, double Progress, Color Color);

public sealed record TaskItem(string Title, string Detail, bool Done, Color Color, string Tag);
