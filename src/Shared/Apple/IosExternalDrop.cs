// Compiled into each drawn backend's iOS host as an internal type (src/Shared/Apple).
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.AppleHost;

/// <summary>
/// Drops from outside the app onto a window's view, through a UIDropInteraction: files from the Files app and other
/// apps (iPad split view and Slide Over, and iPhone), text and links. iOS hands an item's data over only on release,
/// so DragOver sees no text or files; Drop gets them. Each file is copied into a temporary folder of the app's
/// before its load callback returns (iOS deletes its own copy then). Points go to the scene through
/// <paramref name="toScene"/>, as touches do.
/// </summary>
sealed class IosExternalDrop(UIView view, IAppleExternalDropTarget target, Func<CGPoint, Point> toScene) : UIDropInteractionDelegate
{
	/// <summary>Adds the drop interaction to the view.</summary>
	public static IosExternalDrop Attach(UIView view, IAppleExternalDropTarget target, Func<CGPoint, Point> toScene)
	{
		var drop = new IosExternalDrop(view, target, toScene);
		view.AddInteraction(new UIDropInteraction(drop));
		return drop;
	}

	bool _entered;

	public override bool CanHandleSession(UIDropInteraction interaction, IUIDropSession session) => session.Items.Length > 0;

	public override void SessionDidEnter(UIDropInteraction interaction, IUIDropSession session)
	{
		target.Enter(null, []);
		_entered = true;
	}

	public override UIDropProposal SessionDidUpdate(UIDropInteraction interaction, IUIDropSession session)
	{
		if (!_entered)
			SessionDidEnter(interaction, session);
		var accepted = target.Over(Location(session));
		return new UIDropProposal(ToNative(accepted, session.AllowsMoveOperation));
	}

	public override void SessionDidExit(UIDropInteraction interaction, IUIDropSession session) => End();

	public override void SessionDidEnd(UIDropInteraction interaction, IUIDropSession session) => End();

	public override void PerformDrop(UIDropInteraction interaction, IUIDropSession session)
	{
		var point = Location(session);
		_entered = false;
		var providers = session.Items.Select(item => item.ItemProvider).ToList();
		// A slot per item, so the drop keeps the items' order whichever loads first.
		var texts = new string?[providers.Count];
		var files = new AppleDroppedPath?[providers.Count];
		var remaining = providers.Count;
		void Loaded()
		{
			if (Interlocked.Decrement(ref remaining) == 0)
				DispatchQueue.MainQueue.DispatchAsync(() => Deliver(point, texts, files));
		}
		for (var i = 0; i < providers.Count; i++)
			Load(providers[i], i, texts, files, Loaded);
	}

	void End()
	{
		if (!_entered)
			return;
		_entered = false;
		target.Leave();
	}

	void Deliver(Point point, string?[] texts, AppleDroppedPath?[] files)
	{
		var text = texts.Where(t => !string.IsNullOrEmpty(t)).ToList();
		var dropped = files.OfType<AppleDroppedPath>().ToList();
		_ = target.Drop(point, text.Count == 0 ? null : string.Join("\n", text), dropped);
	}

	Point Location(IUIDropSession session) => toScene(session.LocationInView(view));

	static UIDropOperation ToNative(DataPackageOperation accepted, bool allowsMove)
	{
		if (accepted == DataPackageOperation.None)
			return UIDropOperation.Cancel;
		return accepted.HasFlag(DataPackageOperation.Move) && allowsMove ? UIDropOperation.Move : UIDropOperation.Copy;
	}

	static readonly ObjCRuntime.Class s_urlClass = new("NSURL");
	static readonly ObjCRuntime.Class s_stringClass = new("NSString");

	/// <summary>
	/// One item: a link or plain text (a selection dragged from Safari or Notes, which has no file name) as text,
	/// anything else as a file, in its source's first type (its most faithful one).
	/// </summary>
	static void Load(NSItemProvider provider, int index, string?[] texts, AppleDroppedPath?[] files, Action loaded)
	{
		var named = !string.IsNullOrEmpty(provider.SuggestedName);
		var type = provider.RegisteredTypeIdentifiers.FirstOrDefault();
		if (type is null)
			loaded();
		else if (provider.HasItemConformingTo("public.url") && !provider.HasItemConformingTo("public.file-url") && provider.CanLoadObject(s_urlClass))
		{
			provider.LoadObject<NSUrl>((url, _) =>
			{
				texts[index] = url?.AbsoluteString;
				loaded();
			});
		}
		else if (!named && provider.HasItemConformingTo("public.plain-text") && provider.CanLoadObject(s_stringClass))
		{
			provider.LoadObject<NSString>((value, _) =>
			{
				texts[index] = value?.ToString();
				loaded();
			});
		}
		else
		{
			provider.LoadFileRepresentation(type, (url, error) =>
			{
				// The copy must be made here: iOS deletes the file once this returns.
				if (error is null && url?.Path is { } path)
				{
					try
					{
						// Named as its source suggests (the Files app's name for it): iOS's copy has a generic one
						// ("PDF document.pdf") when the source gives none.
						var copy = AppleExternalDropFiles.Copy(path, provider.SuggestedName);
						files[index] = new AppleDroppedPath(copy, AppleExternalDropFiles.MimeOfType(type) ?? AppleExternalDropFiles.MimeOfPath(copy));
					}
					catch (IOException)
					{
						// Not copied (the disk is full): the drop goes ahead without it.
					}
					catch (UnauthorizedAccessException)
					{
						// Not readable: the drop goes ahead without it.
					}
				}
				loaded();
			});
		}
	}
}
