namespace MauiWebRunner.Cli;

static class Out
{
	public static void Step(string message) => Write(ConsoleColor.Cyan, "==> ", message);

	public static void Info(string message) => Console.WriteLine($"    {message}");

	public static void Warn(string message) => Write(ConsoleColor.Yellow, "warning: ", message);

	public static void Error(string message) => Write(ConsoleColor.Red, "error: ", message, Console.Error);

	static void Write(ConsoleColor color, string prefix, string message, TextWriter? writer = null)
	{
		writer ??= Console.Out;
		var redirected = writer == Console.Error ? Console.IsErrorRedirected : Console.IsOutputRedirected;
		if (!redirected)
			Console.ForegroundColor = color;
		writer.Write(prefix);
		if (!redirected)
			Console.ResetColor();
		writer.WriteLine(message);
	}
}
