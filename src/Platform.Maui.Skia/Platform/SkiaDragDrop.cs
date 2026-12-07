using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// One MAUI drag and drop gesture inside a window: started by a view's <see cref="DragGestureRecognizer"/>, it shows a
/// translucent snapshot of the source under the pointer, raises DragOver / DragLeave on the
/// <see cref="DropGestureRecognizer"/> of the view under the pointer (the nearest ancestor that allows drops), Drop on
/// release, and DropCompleted on the source.
/// </summary>
internal sealed class SkiaDragSession
{
	readonly View _source;
	readonly DragGestureRecognizer _drag;
	readonly DataPackage _data;
	readonly SkiaRoot _root;
	readonly SkiaDragPreview _preview;
	View? _target;

	SkiaDragSession(View source, DragGestureRecognizer drag, DataPackage data, SkiaRoot root, SkiaDragPreview preview)
	{
		_source = source;
		_drag = drag;
		_data = data;
		_root = root;
		_preview = preview;
	}

	/// <summary>Raises DragStarting and, unless the app cancels it, starts the drag. Null when canceled.</summary>
	public static SkiaDragSession? Start(View source, SkiaView node, DragGestureRecognizer drag, Point window, Point grabOffset)
	{
		if (node.Root is not { } root)
			return null;
		var args = drag.SendDragStarting(source, SkiaGesturePositions.From(window), null);
		if (args.Cancel)
			return null;
		var preview = new SkiaDragPreview(node.RecordPicture(), new Size(node.Width, node.Height), grabOffset);
		root.ShowOverlay(preview);
		var session = new SkiaDragSession(source, drag, args.Data, root, preview);
		session.Move(window);
		return session;
	}

	public void Move(Point window)
	{
		_preview.MoveTo(window);
		var target = DropTargetAt(window);
		if (target != _target && _target is not null)
			Each(_target, drop => drop.SendDragLeave(NewDragEventArgs(_data, SkiaGesturePositions.From(window), null)));
		_target = target;
		if (target is not null)
			Each(target, drop => drop.SendDragOver(NewDragEventArgs(_data, SkiaGesturePositions.From(window), null)));
	}

	public async void Complete(Point window)
	{
		_root.HideOverlay(_preview);
		var target = DropTargetAt(window);
		try
		{
			if (target is not null)
			{
				var over = NewDragEventArgs(_data, SkiaGesturePositions.From(window), null);
				Each(target, drop => drop.SendDragOver(over));
				if (over.AcceptedOperation != DataPackageOperation.None)
				{
					foreach (var drop in DropRecognizers(target))
						await drop.SendDrop(NewDropEventArgs(_data.View, SkiaGesturePositions.From(window), null));
				}
			}
		}
		finally
		{
			_drag.SendDropCompleted(new DropCompletedEventArgs());
		}
	}

	public void Cancel()
	{
		_root.HideOverlay(_preview);
		if (_target is not null)
			Each(_target, drop => drop.SendDragLeave(new DragEventArgs(_data)));
		_drag.SendDropCompleted(new DropCompletedEventArgs());
	}

	/// <summary>The nearest view under the pointer (or an ancestor of it) whose DropGestureRecognizer allows drops.</summary>
	View? DropTargetAt(Point window)
	{
		for (var node = _root.HitTestWindow(window); node is not null; node = node.Parent)
		{
			if (node.VirtualView is View view && DropRecognizers(view).Any())
				return view;
		}
		return null;
	}

	static IEnumerable<DropGestureRecognizer> DropRecognizers(View view)
		=> view.GestureRecognizers.OfType<DropGestureRecognizer>().Where(d => d.AllowDrop);

	static void Each(View view, Action<DropGestureRecognizer> action)
	{
		foreach (var drop in DropRecognizers(view).ToList())
			action(drop);
	}

	// MAUI's position-carrying constructors are internal; UnsafeAccessor binds them at compile time (no reflection).
	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	static extern DragEventArgs NewDragEventArgs(DataPackage data, Func<IElement?, Point?>? getPosition, PlatformDragEventArgs? platformArgs);

	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	static extern DropEventArgs NewDropEventArgs(DataPackageView? view, Func<IElement?, Point?>? getPosition, PlatformDropEventArgs? platformArgs);
}

/// <summary>The dragged view's snapshot, under the pointer where it was grabbed, above everything and transparent to input.</summary>
internal sealed class SkiaDragPreview : SkiaOverlay
{
	readonly SKPicture _picture;
	readonly Size _size;
	readonly Point _grab;
	Point _at;

	public SkiaDragPreview(SKPicture picture, Size size, Point grab)
	{
		_picture = picture;
		_size = size;
		_grab = grab;
		InputTransparent = true;
	}

	public override bool IsModal => false;

	public override SkiaView? HitTest(Point point) => null;

	public override void Layout(Size windowSize) => Frame = new Rect(0, 0, windowSize.Width, windowSize.Height);

	public void MoveTo(Point window)
	{
		_at = window;
		Invalidate();
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var x = (float)(_at.X - _grab.X);
		var y = (float)(_at.Y - _grab.Y);
		using var shadow = new SKPaint { IsAntialias = true, ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 6, 12, 12, new SKColor(0, 0, 0, 0x50)) };
		canvas.DrawRect(x, y, (float)_size.Width, (float)_size.Height, shadow);
		using var paint = new SKPaint { Color = SKColors.Black.WithAlpha(0xC8) };
		canvas.Save();
		canvas.Translate(x, y);
		canvas.DrawPicture(_picture, paint);
		canvas.Restore();
	}

	protected override void OnDetached()
	{
		_picture.Dispose();
		base.OnDetached();
	}
}

/// <summary>GetPosition for MAUI gesture event args: null means the window; a view means that view's coordinates.</summary>
internal static class SkiaGesturePositions
{
	public static Func<IElement?, Point?> From(Point window) => relativeTo => relativeTo switch
	{
		null => window,
		_ when relativeTo.Handler?.PlatformView is SkiaView node => node.FromRoot(window),
		_ => null,
	};
}
