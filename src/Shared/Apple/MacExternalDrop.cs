// Compiled into each drawn backend's macOS host as an internal type (src/Shared/Apple).
using AppKit;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using ObjCRuntime;

namespace Microsoft.Maui.Platform.AppleHost;

/// <summary>
/// Drops from outside the app onto a window's content view (an NSDraggingDestination): files from Finder and other
/// apps (file URLs), file promises (Mail attachments, Photos), text and links. The view registers the types with
/// <see cref="Register"/> and forwards its dragging calls here; the drag goes to the scene through the backend's
/// external drag session (<see cref="IAppleExternalDropTarget"/>), in the view's flipped top-left coordinates, as
/// mouse input does.
/// </summary>
sealed class MacExternalDrop(NSView view, IAppleExternalDropTarget target)
{
	// How long a drop waits for promised files to be written before it goes ahead with those that came.
	static readonly TimeSpan PromiseTimeout = TimeSpan.FromSeconds(60);

	static NSOperationQueue? s_promiseQueue;

	static readonly string StringType = NSPasteboardType.String.GetConstant()!;

	/// <summary>Makes the view a destination for the dragged types this reads.</summary>
	public void Register() => view.RegisterForDraggedTypes(
	[
		NSPasteboardType.FileUrl.GetConstant()!,
		NSPasteboardType.Url.GetConstant()!,
		StringType,
		.. NSFilePromiseReceiver.ReadableDraggedTypes,
	]);

	public NSDragOperation Entered(INSDraggingInfo info)
	{
		var pasteboard = info.DraggingPasteboard;
		var files = FileUrls(pasteboard);
		target.Enter(files.Count == 0 ? Text(pasteboard) : null, files);
		return Updated(info);
	}

	public NSDragOperation Updated(INSDraggingInfo info) => ToNative(target.Over(Location(info)), info.DraggingSourceOperationMask);

	public void Exited() => target.Leave();

	/// <summary>
	/// The release: true when the view there accepts. Files on disk and text go to the drop now; promised files once
	/// their sources have written them into a temporary folder.
	/// </summary>
	public bool Perform(INSDraggingInfo info)
	{
		var point = Location(info);
		if (target.Over(point) == DataPackageOperation.None)
		{
			target.Leave();
			return false;
		}

		var pasteboard = info.DraggingPasteboard;
		var files = FileUrls(pasteboard);
		// Finder puts the files' names on the pasteboard as text too: files from disk come without it.
		var text = files.Count == 0 ? Text(pasteboard) : null;
		var promises = files.Count == 0 ? Promises(pasteboard) : [];
		if (promises.Count == 0)
			_ = target.Drop(point, text, files);
		else
			_ = DropPromised(point, text, promises);
		return true;
	}

	/// <summary>The drag session ended (dropped or not): nothing is left to do, Perform or Exited closed the session.</summary>
	public void Concluded()
	{
	}

	Point Location(INSDraggingInfo info)
	{
		var p = view.ConvertPointFromView(info.DraggingLocation, null);
		return new Point(p.X, p.Y);
	}

	/// <summary>
	/// The accepted operation as AppKit's, limited to what the source allows: a Move the source can't do is offered as
	/// a Copy, and the other way round.
	/// </summary>
	static NSDragOperation ToNative(DataPackageOperation accepted, NSDragOperation allowed)
	{
		if (accepted == DataPackageOperation.None)
			return NSDragOperation.None;
		if (accepted.HasFlag(DataPackageOperation.Move) && allowed.HasFlag(NSDragOperation.Move))
			return NSDragOperation.Move;
		if (allowed.HasFlag(NSDragOperation.Copy))
			return NSDragOperation.Copy;
		if (allowed.HasFlag(NSDragOperation.Move))
			return NSDragOperation.Move;
		if (allowed.HasFlag(NSDragOperation.Generic))
			return NSDragOperation.Generic;
		return allowed.HasFlag(NSDragOperation.Link) ? NSDragOperation.Link : NSDragOperation.None;
	}

	/// <summary>The dragged text: a string, or else the links (a non-file URL dragged from a browser), a line each.</summary>
	static string? Text(NSPasteboard pasteboard)
	{
		var text = pasteboard.GetStringForType(StringType);
		if (!string.IsNullOrEmpty(text))
			return text;
		var links = Read(pasteboard, "NSURL", null)
			.OfType<NSUrl>()
			.Where(url => !url.IsFileUrl)
			.Select(url => url.AbsoluteString)
			.OfType<string>()
			.ToList();
		return links.Count == 0 ? null : string.Join("\n", links);
	}

	static List<AppleDroppedPath> FileUrls(NSPasteboard pasteboard)
	{
		var options = NSDictionary.FromObjectAndKey(NSNumber.FromBoolean(true), FileUrlsOnlyKey);
		return Read(pasteboard, "NSURL", options)
			.OfType<NSUrl>()
			.Select(url => url.Path)
			.OfType<string>()
			.Select(path => new AppleDroppedPath(path, AppleExternalDropFiles.MimeOfPath(path)))
			.ToList();
	}

	static List<NSFilePromiseReceiver> Promises(NSPasteboard pasteboard)
		=> Read(pasteboard, "NSFilePromiseReceiver", null).OfType<NSFilePromiseReceiver>().ToList();

	static NSObject[] Read(NSPasteboard pasteboard, string className, NSDictionary? options)
	{
		var classes = new[] { new Class(className) };
		return pasteboard.ReadObjectsForClasses(classes, options) ?? [];
	}

	/// <summary>Waits for each promise's files to be written into a temporary folder, then drops what came.</summary>
	async Task DropPromised(Point point, string? text, List<NSFilePromiseReceiver> promises)
	{
		var folder = AppleExternalDropFiles.NewFolder();
		var destination = NSUrl.CreateFileUrl(folder, true, null);
		s_promiseQueue ??= new NSOperationQueue { Name = "Platform.Maui external drop promises" };
		var received = new List<AppleDroppedPath>();
		var waits = promises.Select(promise => Receive(promise, destination, received)).ToList();
		await Task.WhenAny(Task.WhenAll(waits), Task.Delay(PromiseTimeout));
		List<AppleDroppedPath> files;
		lock (received)
			files = [.. received];
		NSRunLoop.Main.BeginInvokeOnMainThread(() => _ = target.Drop(point, text, files));
	}

	static Task Receive(NSFilePromiseReceiver promise, NSUrl destination, List<AppleDroppedPath> received)
	{
		// One reader call per promised file: the names are known up front when the source gave them.
		var remaining = Math.Max(1, promise.FileNames?.Length ?? 0);
		var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		promise.ReceivePromisedFiles(destination, new NSDictionary(), s_promiseQueue!, (url, error) =>
		{
			if (error is null && url?.Path is { } path)
			{
				lock (received)
					received.Add(new AppleDroppedPath(path, AppleExternalDropFiles.MimeOfPath(path)));
			}
			if (Interlocked.Decrement(ref remaining) == 0)
				done.TrySetResult();
		});
		return done.Task;
	}

	// NSPasteboardURLReadingFileURLsOnlyKey, which the bindings don't expose: AppKit's own constant.
	static NSString? s_fileUrlsOnlyKey;

	static NSString FileUrlsOnlyKey => s_fileUrlsOnlyKey ??= AppKitString("NSPasteboardURLReadingFileURLsOnlyKey");

	static NSString AppKitString(string symbol)
	{
		var appKit = Dlfcn.dlopen("/System/Library/Frameworks/AppKit.framework/AppKit", 0);
		return Dlfcn.GetStringConstant(appKit, symbol) ?? new NSString(symbol);
	}
}
