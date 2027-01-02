using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.AppleHost;

namespace Microsoft.Maui.Platform.Skia.Apple;

/// <summary>The window's <see cref="SkiaExternalDrag"/>, as the shared Apple drop code (src/Shared/Apple) drives it.</summary>
sealed class AppleExternalDropTarget(Func<SkiaRoot?> root) : IAppleExternalDropTarget
{
	SkiaExternalDrag? _drag;

	public void Enter(string? text, IReadOnlyList<AppleDroppedPath> files)
	{
		_drag?.Leave();
		_drag = root() is { } scene ? new SkiaExternalDrag(scene, text, Files(files)) : null;
	}

	public DataPackageOperation Over(Point window) => _drag?.Over(window) ?? DataPackageOperation.None;

	public void Leave()
	{
		_drag?.Leave();
		_drag = null;
	}

	public async Task<bool> Drop(Point window, string? text, IReadOnlyList<AppleDroppedPath>? files)
	{
		var drag = _drag;
		_drag = null;
		return drag is not null && await drag.Drop(window, text, files is null ? null : Files(files));
	}

	static List<SkiaDroppedFile> Files(IReadOnlyList<AppleDroppedPath> files)
		=> files.Select(file => SkiaDroppedFile.FromPath(file.Path, file.ContentType)).ToList();
}
