using Microsoft.Maui.Platform.Impeller.Windows.Interop;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// The input method (IME) for a window, through IMM32. The composition (preedit) text is drawn inline by the focused
/// field (<see cref="ImpellerRoot.OnCompositionChanged"/>), so the system composition window is suppressed; the candidate
/// list is placed just below the caret (<see cref="ImpellerTextInputState.CaretBounds"/>). The IME is detached from the
/// window while no text field (or a password field) has focus, so keys reach the scene unconverted.
/// </summary>
/// <remarks>
/// IMM32 rather than TSF for this pass: Windows' TSF-based IMEs (Japanese, Chinese, Korean) support IMM32 clients
/// through their compatibility layer. TSF (ITextStoreACP) would add reconversion, inline candidate placement per
/// character and the touch keyboard's text suggestions.
/// </remarks>
sealed unsafe class WindowsTextInput(nint hwnd)
{
	ImpellerTextInputState? _state;
	bool _attached = true;
	bool _composing;

	/// <summary>Device pixels per unit, for placing the candidate window.</summary>
	public double Scale { get; set; } = 1;

	public ImpellerTextInputState? State => _state;

	public void Update(ImpellerTextInputState? state)
	{
		_state = state;
		var attach = state is { IsPassword: false };
		if (attach != _attached)
		{
			if (!attach && _composing)
				CancelComposition();
			// A null context with no flags detaches the IME from the window; IACE_DEFAULT gives it back its default one.
			Imm32.ImmAssociateContextEx(hwnd, 0, attach ? WinApi.IACE_DEFAULT : 0);
			_attached = attach;
		}
		if (attach)
			PlaceWindows();
	}

	void CancelComposition()
	{
		var context = Imm32.ImmGetContext(hwnd);
		if (context == 0)
			return;
		Imm32.ImmNotifyIME(context, WinApi.NI_COMPOSITIONSTR, WinApi.CPS_CANCEL, 0);
		Imm32.ImmReleaseContext(hwnd, context);
		_composing = false;
	}

	/// <summary>Puts the composition window's origin at the caret and keeps the candidate list clear of the caret line.</summary>
	void PlaceWindows()
	{
		if (_state is not { } state)
			return;
		var context = Imm32.ImmGetContext(hwnd);
		if (context == 0)
			return;
		var caret = state.CaretBounds;
		var left = WindowsUnits.ToPixels(caret.X, Scale);
		var top = WindowsUnits.ToPixels(caret.Y, Scale);
		var right = left + Math.Max(1, WindowsUnits.ToPixels(caret.Width, Scale));
		var bottom = top + Math.Max(1, WindowsUnits.ToPixels(caret.Height, Scale));
		var composition = new COMPOSITIONFORM { Style = WinApi.CFS_POINT, CurrentPos = new POINT { X = left, Y = top } };
		Imm32.ImmSetCompositionWindow(context, &composition);
		var candidate = new CANDIDATEFORM
		{
			Index = 0,
			Style = WinApi.CFS_EXCLUDE,
			CurrentPos = new POINT { X = left, Y = bottom },
			Area = new RECT { Left = left, Top = top, Right = right, Bottom = bottom },
		};
		Imm32.ImmSetCandidateWindow(context, &candidate);
		Imm32.ImmReleaseContext(hwnd, context);
	}

	/// <summary>Handles the IME messages; returns true (with the result) for one it consumed.</summary>
	public bool Handle(ImpellerRoot? root, uint msg, nint wParam, nint lParam, out nint result)
	{
		result = 0;
		switch (msg)
		{
			case WinApi.WM_IME_SETCONTEXT:
				// The field draws the composition itself: ask the IME not to show its own composition window.
				result = User32.DefWindowProcW(hwnd, msg, wParam, (nint)((long)lParam & ~WinApi.ISC_SHOWUICOMPOSITIONWINDOW));
				return true;
			case WinApi.WM_IME_STARTCOMPOSITION:
				_composing = true;
				PlaceWindows();
				return true;
			case WinApi.WM_IME_COMPOSITION:
				OnComposition(root, (uint)lParam);
				return true;
			case WinApi.WM_IME_ENDCOMPOSITION:
				_composing = false;
				root?.OnCompositionChanged("", 0);
				return true;
			default:
				return false;
		}
	}

	// Handled without DefWindowProc, which would turn the result into WM_IME_CHAR / WM_CHAR messages and type it twice.
	void OnComposition(ImpellerRoot? root, uint flags)
	{
		if (root is null)
			return;
		var context = Imm32.ImmGetContext(hwnd);
		if (context == 0)
			return;
		try
		{
			// A message can carry both: the text just committed, then the start of the next composition.
			if ((flags & WinApi.GCS_RESULTSTR) != 0)
			{
				var committed = Read(context, WinApi.GCS_RESULTSTR);
				root.OnCompositionChanged("", 0);
				if (committed.Length > 0)
					root.OnTextInput(committed);
			}
			if ((flags & WinApi.GCS_COMPSTR) != 0)
			{
				var composition = Read(context, WinApi.GCS_COMPSTR);
				var cursor = (flags & WinApi.GCS_CURSORPOS) != 0
					? Math.Clamp(Imm32.ImmGetCompositionStringW(context, WinApi.GCS_CURSORPOS, null, 0), 0, composition.Length)
					: composition.Length;
				root.OnCompositionChanged(composition, cursor);
			}
		}
		finally
		{
			Imm32.ImmReleaseContext(hwnd, context);
		}
		PlaceWindows();
	}

	static string Read(nint context, uint index)
	{
		var bytes = Imm32.ImmGetCompositionStringW(context, index, null, 0);
		if (bytes <= 0)
			return string.Empty;
		var buffer = new char[bytes / sizeof(char)];
		fixed (char* chars = buffer)
			bytes = Imm32.ImmGetCompositionStringW(context, index, chars, (uint)(buffer.Length * sizeof(char)));
		return bytes <= 0 ? string.Empty : new string(buffer, 0, bytes / sizeof(char));
	}
}
