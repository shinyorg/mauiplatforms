using System.Globalization;
using Microsoft.Maui.Media;
using Microsoft.Win32;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Text to speech with SAPI 5 (the SpVoice COM object every Windows desktop has), through raw vtable calls. The
/// options become SAPI markup (voice, volume, rate, pitch); the voices, and so the locales, are the ones registered
/// under HKLM\SOFTWARE\Microsoft\Speech\Voices. Utterances are spoken one at a time, in the order asked, on a
/// background thread; cancelling stops the voice at once.
/// </summary>
sealed class TextToSpeechImplementation : ITextToSpeech
{
	static readonly Guid CLSID_SpVoice = new("96749377-3391-11D2-9EE3-00C04F797396");
	static readonly Guid IID_ISpVoice = new("6C44DF74-72B9-4992-A1EC-EF996E0422D4");
	const int SpeakSlot = 20;
	const int WaitUntilDoneSlot = 32;
	const uint SPF_ASYNC = 1;
	const uint SPF_PURGEBEFORESPEAK = 2;
	const uint SPF_IS_XML = 8;
	const int S_FALSE = 1;

	readonly SemaphoreSlim _queue = new(1, 1);

	sealed record Voice(string Id, string Name, CultureInfo? Culture);

	static List<Voice> Voices()
	{
		try
		{
			using var tokens = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Speech\Voices\Tokens");
			if (tokens is null)
				return [];
			return tokens.GetSubKeyNames()
				.Select(id => (Id: id, Attributes: tokens.OpenSubKey(id + @"\Attributes")))
				.Where(t => t.Attributes is not null)
				.Select(t =>
				{
					using var attributes = t.Attributes!;
					var name = attributes.GetValue("Name") as string;
					return new Voice(t.Id, string.IsNullOrEmpty(name) ? t.Id : name, EssentialsFormats.VoiceCulture(attributes.GetValue("Language") as string));
				})
				.ToList();
		}
		catch (Exception)
		{
			return [];
		}
	}

	public Task<IEnumerable<Locale>> GetLocalesAsync()
		=> Task.FromResult<IEnumerable<Locale>>(Voices().Select(v => new Locale(v.Culture?.TwoLetterISOLanguageName, Country(v.Culture), v.Name, v.Id)).ToList());

	static string? Country(CultureInfo? culture)
	{
		if (culture is null || culture.IsNeutralCulture)
			return null;
		try
		{
			return new RegionInfo(culture.Name).TwoLetterISORegionName;
		}
		catch (ArgumentException)
		{
			return null;
		}
	}

	public async Task SpeakAsync(string text, SpeechOptions? options = null, CancellationToken cancelToken = default)
	{
		ArgumentNullException.ThrowIfNull(text);
		if (string.IsNullOrWhiteSpace(text))
			return;
		var markup = EssentialsFormats.SpeechMarkup(text, VoiceFor(options?.Locale)?.Name, options?.Pitch, options?.Rate, options?.Volume);
		await _queue.WaitAsync(cancelToken).ConfigureAwait(false);
		try
		{
			await Task.Run(() => Speak(markup, cancelToken), cancelToken).ConfigureAwait(false);
		}
		finally
		{
			_queue.Release();
		}
	}

	static Voice? VoiceFor(Locale? locale)
	{
		if (locale is null)
			return null;
		var voices = Voices();
		return voices.FirstOrDefault(v => v.Id == locale.Id)
			?? voices.FirstOrDefault(v => v.Name == locale.Name)
			?? voices.FirstOrDefault(v => v.Culture is { } c && string.Equals(c.TwoLetterISOLanguageName, locale.Language, StringComparison.OrdinalIgnoreCase) && string.Equals(Country(c), locale.Country, StringComparison.OrdinalIgnoreCase))
			?? voices.FirstOrDefault(v => v.Culture is { } c && string.Equals(c.TwoLetterISOLanguageName, locale.Language, StringComparison.OrdinalIgnoreCase));
	}

	// On a thread-pool thread: SAPI speaks on its own thread (SPF_ASYNC) while this one waits, so cancelling can purge.
	static unsafe void Speak(string markup, CancellationToken cancelToken)
	{
		WinRT.EnsureApartment();
		var clsid = CLSID_SpVoice;
		var iid = IID_ISpVoice;
		nint voice = 0;
		var hr = WinRT.CoCreateInstance(&clsid, 0, WinRT.CLSCTX_ALL, &iid, &voice);
		if (hr != WinRT.S_OK || voice == 0)
			throw new InvalidOperationException($"Text to speech isn't available: SAPI's voice couldn't be created (0x{hr:X8}).");
		try
		{
			var speak = (delegate* unmanaged[Stdcall]<nint, char*, uint, uint*, int>)WinRT.Slot(voice, SpeakSlot);
			var wait = (delegate* unmanaged[Stdcall]<nint, uint, int>)WinRT.Slot(voice, WaitUntilDoneSlot);
			fixed (char* text = markup)
				hr = speak(voice, text, SPF_ASYNC | SPF_IS_XML | SPF_PURGEBEFORESPEAK, null);
			if (hr != WinRT.S_OK)
				throw new InvalidOperationException($"SAPI couldn't speak the text (0x{hr:X8}).");
			while (wait(voice, 100) == S_FALSE)
			{
				if (cancelToken.IsCancellationRequested)
				{
					speak(voice, null, SPF_PURGEBEFORESPEAK, null);
					cancelToken.ThrowIfCancellationRequested();
				}
			}
		}
		finally
		{
			WinRT.Release(voice);
		}
	}
}
