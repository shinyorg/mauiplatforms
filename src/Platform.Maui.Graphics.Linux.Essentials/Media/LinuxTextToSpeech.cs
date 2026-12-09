// Adapted from dotnet/maui-labs (platforms/Linux.Gtk4/src/Linux.Gtk4.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Maui.Media;

namespace Microsoft.Maui.Essentials.MauiGraphics.Linux.Media;

public class LinuxTextToSpeech : ITextToSpeech
{
	public Task<IEnumerable<Locale>> GetLocalesAsync()
	{
		var culture = CultureInfo.CurrentCulture;
		return Task.FromResult<IEnumerable<Locale>>(
		[
			new Locale(
				culture.TwoLetterISOLanguageName,
				culture.Name,
				culture.DisplayName,
				culture.Name)
		]);
	}

	public async Task SpeakAsync(string text, SpeechOptions? options = null, CancellationToken cancelToken = default)
	{
		if (string.IsNullOrWhiteSpace(text))
			return;

		// Try spd-say (speech-dispatcher CLI) first, then espeak-ng
		var commands = new[]
		{
			("spd-say", BuildSpdSayArgs(text, options)),
			("espeak-ng", BuildEspeakArgs(text, options)),
			("espeak", BuildEspeakArgs(text, options)),
		};

		foreach (var (cmd, argList) in commands)
		{
			try
			{
				var psi = new ProcessStartInfo(cmd)
				{
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				};
				foreach (var arg in argList)
					psi.ArgumentList.Add(arg);
				using var process = Process.Start(psi);
				if (process is not null)
				{
					await process.WaitForExitAsync(cancelToken);
					if (process.ExitCode == 0)
						return;
				}
			}
			catch (System.ComponentModel.Win32Exception)
			{
				// Not installed: try the next one.
			}
		}

		throw new PlatformNotSupportedException(
			"Text-to-speech requires speech-dispatcher (spd-say) or espeak-ng to be installed.");
	}

	private static string[] BuildSpdSayArgs(string text, SpeechOptions? options)
	{
		var args = new List<string> { text };
		if (options?.Pitch.HasValue == true)
		{
			args.Add("-p");
			args.Add(((int)((options.Pitch.Value - 1.0f) * 100)).ToString(CultureInfo.InvariantCulture));
		}
		if (options?.Volume.HasValue == true)
		{
			args.Add("-i");
			args.Add(((int)(options.Volume.Value * 100)).ToString(CultureInfo.InvariantCulture));
		}
		return args.ToArray();
	}

	private static string[] BuildEspeakArgs(string text, SpeechOptions? options)
	{
		var args = new List<string> { text };
		if (options?.Pitch.HasValue == true)
		{
			args.Add("-p");
			args.Add(((int)(options.Pitch.Value * 50)).ToString(CultureInfo.InvariantCulture));
		}
		if (options?.Volume.HasValue == true)
		{
			args.Add("-a");
			args.Add(((int)(options.Volume.Value * 200)).ToString(CultureInfo.InvariantCulture));
		}
		return args.ToArray();
	}
}
