using System.Collections.ObjectModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Skia.Tests.Accessibility;
using Microsoft.Maui.Platform.Skia.Controls;
using SkiaSharp;
using SkiaContentViewHandler = Microsoft.Maui.Platform.Skia.Handlers.ContentViewHandler;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>
/// A list row swiped aside by hand, as a mail list does without a SwipeView: a clipped ContentView over a hidden action
/// layer, the row translated as the finger drags it, let go short, eased back to 0 and the layer hidden. Every frame
/// along the way, the retained (partially repainted) frame must equal a whole frame of the same scene.
/// </summary>
[Collection("Skia app")]
public class SwipeRowDamageTests
{
	static int Differences(SKSurface retained, SkiaRoot root, double scale)
	{
		using var partial = retained.Snapshot();
		// Without the picture cache: a stale recorded picture would otherwise show in both.
		SKImage? reference = null;
		SkiaView.WithoutPictures(() => reference = root.Snapshot(scale));
		using var whole = reference!;
		using var a = SKBitmap.FromImage(partial);
		using var b = SKBitmap.FromImage(whole);
		var count = 0;
		for (var y = 0; y < a.Height; y++)
		{
			for (var x = 0; x < a.Width; x++)
			{
				var p = a.GetPixel(x, y);
				var q = b.GetPixel(x, y);
				var delta = Math.Max(Math.Max(Math.Abs(p.Red - q.Red), Math.Abs(p.Green - q.Green)), Math.Abs(p.Blue - q.Blue));
				count += delta > 24 ? 1 : 0;
			}
		}
		return count;
	}

	sealed class Row
	{
		public required ContentView Swipe;
		public required View Front;
		public required Grid Back;
		public required BoxView Fill;
		public required Label Icon;
	}

	static Row MakeRow(int i)
	{
		var fill = new BoxView { Color = Colors.LightGray };
		var icon = new Label { Text = "✓", FontSize = 20, VerticalOptions = LayoutOptions.Center };
		var caption = new Label { Text = "Archive", VerticalOptions = LayoutOptions.Center };
		var badge = new HorizontalStackLayout { Spacing = 10, Padding = new Thickness(24, 0), Children = { icon, caption } };
		var back = new Grid { IsVisible = false, InputTransparent = true, Children = { fill, badge } };
		var text = new VerticalStackLayout { Spacing = 2, Children = { new Label { Text = $"Sender {i}" }, new Label { Text = $"Subject {i}" } } };
		var grid = new Grid { Padding = new Thickness(8, 12, 16, 12), Children = { text } };
		var line = new BoxView { HeightRequest = 1, Color = Colors.Gray, Margin = new Thickness(64, 0, 0, 0) };
		// As the mail rows: a rounded, transparent Border (it tints when selected), not an opaque row.
		var front = new Border
		{
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			BackgroundColor = Colors.Transparent,
			Content = new VerticalStackLayout { Children = { grid, line } },
		};
		var swipe = new ContentView { IsClippedToBounds = true, Content = new Grid { Children = { back, front } } };
		return new Row { Swipe = swipe, Front = front, Back = back, Fill = fill, Icon = icon };
	}

	sealed record Item(int Id);

	/// <param name="scale">Device pixels per unit: 3 as on an iPhone, where eased translations land between pixels.</param>
	/// <param name="list">In a CollectionView (recycled item containers), as the mail list is, or in a ScrollView.</param>
	[Theory]
	[InlineData(1, false)]
	[InlineData(3, false)]
	[InlineData(1, true)]
	[InlineData(3, true)]
	public void ASwipeLetGoShortLeavesNothingBehind(double scale, bool list)
	{
		var rows = new List<Row>();
		View content;
		if (list)
		{
			content = new CollectionView
			{
				ItemsSource = new ObservableCollection<Item>(Enumerable.Range(0, 40).Select(i => new Item(i))),
				ItemTemplate = new DataTemplate(() =>
				{
					var row = MakeRow(rows.Count);
					rows.Add(row);
					return row.Swipe;
				}),
			};
		}
		else
		{
			rows.AddRange(Enumerable.Range(0, 12).Select(MakeRow));
			var stack = new VerticalStackLayout();
			foreach (var row in rows)
				stack.Children.Add(row.Swipe);
			content = new ScrollView { Content = stack };
		}
		var page = new ContentPage { BackgroundColor = Colors.White, Content = content };
		var root = TestSkiaApplication.Instance.Open(() => page, 400, 800, scale: scale);
		using var surface = SKSurface.Create(new SKImageInfo((int)(400 * scale), (int)(800 * scale), SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);

		void Frame(string what)
		{
			TestSkiaApplication.Settle(root);
			var damage = root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
			var diff = Differences(surface, root, scale);
			Assert.True(diff == 0, $"{what}: the partial frame differs from a whole one in {diff} pixels (damage {damage.Bounds})");
		}

		// Idle frames: rows get recorded as pictures, as they are on a phone between gestures.
		for (var i = 0; i < 4; i++)
			Frame($"idle {i}");

		var swiped = rows[3];
		swiped.Back.IsVisible = true;
		Frame("action layer shown");
		foreach (var dx in new[] { 12.3, 30.7, 55.1, 80.9, 95.5, 110.2, 140.6, 160.33 })
		{
			swiped.Front.TranslationX = dx;
			Frame($"dragged to {dx}");
		}
		swiped.Fill.Color = Colors.Green;
		swiped.Icon.Scale = 1.15;
		Frame("armed");
		swiped.Fill.Color = Colors.LightGray;
		swiped.Icon.Scale = 1;
		swiped.Front.TranslationX = 70.4;
		Frame("disarmed");
		// Let go: eased back, then the layer hidden.
		foreach (var dx in new[] { 50.2, 30.9, 15.1, 6.7, 2.2, 0.4, 0.05 })
		{
			swiped.Front.TranslationX = dx;
			Frame($"settling at {dx}");
		}
		swiped.Front.TranslationX = 0;
		swiped.Back.IsVisible = false;
		Frame("settled");
		for (var i = 0; i < 4; i++)
			Frame($"idle after {i}");

		// To the left, and let go early from a recorded row.
		swiped = rows[5];
		swiped.Back.IsVisible = true;
		foreach (var dx in new[] { -10.6, -40.2, -75.8 })
		{
			swiped.Front.TranslationX = dx;
			Frame($"left to {dx}");
		}
		swiped.Front.TranslationX = 0;
		swiped.Back.IsVisible = false;
		Frame("left settled");
	}

	// ── A row swiped by the finger, through the scene's pointer input ──

	/// <summary>
	/// As an app writes a swipe row without SwipeView: its node takes sideways drags over from the row, translates the
	/// row, and on release short of the threshold eases it back and hides the action layer.
	/// </summary>
	public sealed class SwipeRow : ContentView
	{
		public readonly View Front;
		public readonly Grid Back;
		bool _toTheRight;
		public bool Settling;
		public int Releases, Cancels;

		public SwipeRow(View front)
		{
			Front = front;
			Back = new Grid { IsVisible = false, InputTransparent = true, Children = { new BoxView { Color = Colors.LightGray }, new Label { Text = "Archive", Margin = new Thickness(24, 0), VerticalOptions = LayoutOptions.Center } } };
			IsClippedToBounds = true;
			Content = new Grid { Children = { Back, Front } };
			// The action cut to the strip the row leaves (a Clip that changes every frame of the swipe).
			Front.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(TranslationX))
					return;
				var dx = Front.TranslationX;
				Back.Clip = new RectangleGeometry(dx >= 0 ? new Rect(0, 0, dx, Height) : new Rect(Width + dx, 0, -dx, Height));
			};
		}

		double Threshold => Math.Max(88, Width * 0.35);

		internal bool CanSwipe => !Settling;

		internal void Begin(bool toTheRight)
		{
			_toTheRight = toTheRight;
			Back.IsVisible = true;
		}

		internal void Drag(double dx) => Front.TranslationX = _toTheRight ? Math.Clamp(dx, 0, Width) : Math.Clamp(dx, -Width, 0);

		internal void Release()
		{
			Releases++;
			_ = SettleBack();
		}

		internal void Cancel()
		{
			Cancels++;
			_ = SettleBack();
		}

		async Task SettleBack()
		{
			Settling = true;
			await Front.TranslateToAsync(0, 0, 180, Easing.CubicOut);
			Front.CancelAnimations();
			Front.TranslationX = 0;
			Back.IsVisible = false;
			Settling = false;
		}

		public bool IsAtRest => Front.TranslationX == 0 && !Back.IsVisible;
	}

	public sealed class SwipeRowHandler : SkiaContentViewHandler
	{
		protected override SkiaBorderView CreatePlatformView() => new SwipeRowNode(this);

		internal SwipeRow? Row => VirtualView as SwipeRow;
	}

	sealed class SwipeRowNode(SwipeRowHandler handler) : SkiaBorderView
	{
		Point _start;
		bool _dragging;

		protected internal override void OnPreviewPointerPressed(SkiaPointerEventArgs e)
		{
			_start = e.WindowPosition;
			_dragging = false;
		}

		protected internal override bool OnInterceptPointerMoved(SkiaPointerEventArgs e)
		{
			if (_dragging || handler.Row is not { } row)
				return false;
			var dx = e.WindowPosition.X - _start.X;
			var dy = e.WindowPosition.Y - _start.Y;
			if (Math.Abs(dx) <= 8 || Math.Abs(dx) <= Math.Abs(dy) * 1.5 || !row.CanSwipe)
				return false;
			_dragging = true;
			row.Begin(dx > 0);
			return true;
		}

		protected override void OnPointerMoved(SkiaPointerEventArgs e)
		{
			if (_dragging)
				handler.Row?.Drag(e.WindowPosition.X - _start.X);
		}

		protected override void OnPointerReleased(SkiaPointerEventArgs e)
		{
			if (!_dragging)
				return;
			_dragging = false;
			handler.Row?.Release();
		}

		protected override void OnPointerCanceled(SkiaPointerEventArgs e)
		{
			if (!_dragging)
				return;
			_dragging = false;
			handler.Row?.Cancel();
		}
	}

	static View MailRow(int i)
	{
		var grid = new Grid { Padding = new Thickness(8, 12, 16, 12), Children = { new VerticalStackLayout { Children = { new Label { Text = $"Sender {i}" }, new Label { Text = $"Subject {i}" } } } } };
		// The mail row's recognizers: tap to open, drag to a folder, hover actions, a long-press menu.
		grid.GestureRecognizers.Add(new TapGestureRecognizer());
		grid.GestureRecognizers.Add(new DragGestureRecognizer { CanDrag = true });
		grid.GestureRecognizers.Add(new PointerGestureRecognizer());
		return new Border
		{
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			BackgroundColor = Colors.Transparent,
			Content = grid,
		};
	}

	/// <param name="animated">The row eases back over frames (the ticker stepped here), or lands at once (reduce motion).</param>
	[Theory]
	[InlineData(1, false)]
	[InlineData(3, false)]
	[InlineData(1, true)]
	[InlineData(3, true)]
	public void AFingerLetGoShortPutsTheRowBack(double scale, bool animated)
	{
		SkiaAccessibilitySettings.ReduceMotion = !animated;
		TestTicker.Manual = animated;
		try
		{
			var rows = new List<SwipeRow>();
			var list = new CollectionView
			{
				ItemsSource = new ObservableCollection<Item>(Enumerable.Range(0, 40).Select(i => new Item(i))),
				ItemTemplate = new DataTemplate(() =>
				{
					var row = new SwipeRow(MailRow(rows.Count));
					rows.Add(row);
					return row;
				}),
			};
			var page = new ContentPage { BackgroundColor = Colors.White, Content = new RefreshView { Content = list } };
			var root = TestSkiaApplication.Instance.Open(() => page, 400, 800, scale: scale);
			using var surface = SKSurface.Create(new SKImageInfo((int)(400 * scale), (int)(800 * scale), SKColorType.Rgba8888, SKAlphaType.Premul));
			root.RenderFrameRetained(surface.Canvas, contentPreserved: false);

			void Frame(string what)
			{
				TestSkiaApplication.Settle(root);
				var damage = root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
				var diff = Differences(surface, root, scale);
				Assert.True(diff == 0, $"{what}: the partial frame differs from a whole one in {diff} pixels (damage {damage.Bounds})");
			}

			for (var i = 0; i < 4; i++)
				Frame($"idle {i}");

			var row = rows[2];
			var node = (SkiaView)row.Handler!.PlatformView!;
			var at = node.BoundsInRoot().Center;
			root.OnPointerPressed(1, at, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
			Frame("pressed");
			foreach (var dx in new[] { 4.0, 12, 25.5, 40.25, 61.7 })
			{
				root.OnPointerMoved(1, new Point(at.X + dx, at.Y + dx / 10), SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
				Frame($"moved {dx}");
			}
			Assert.True(row.Back.IsVisible && row.Front.TranslationX > 0, "the row didn't swipe");
			Assert.NotNull(((SkiaView)row.Back.Handler!.PlatformView!).Clip);
			// Let go short of the threshold, the finger off the row (below it).
			root.OnPointerReleased(1, new Point(at.X + 61.7, at.Y + 80), SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
			Frame("released");
			var ticker = (TestTicker)row.Handler!.MauiContext!.Services.GetRequiredService<Microsoft.Maui.Animations.ITicker>();
			void Animate(string what)
			{
				for (var i = 0; i < 40 && !row.IsAtRest; i++)
				{
					Thread.Sleep(15);
					ticker.Step();
					Frame($"{what}, tick {i}");
				}
			}
			Animate("settling");
			Assert.Equal(1, row.Releases);
			Assert.True(row.IsAtRest, $"the row stayed at {row.Front.TranslationX} with its action layer {(row.Back.IsVisible ? "shown" : "hidden")}");
			for (var i = 0; i < 3; i++)
				Frame($"idle after {i}");

			// A cancel (iOS takes the touch for a system gesture) does the same.
			root.OnPointerPressed(2, at, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
			root.OnPointerMoved(2, new Point(at.X - 30, at.Y), SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
			Frame("swiped left");
			root.OnPointerCanceled(2);
			Frame("canceled");
			Animate("settling after the cancel");
			Assert.Equal(1, row.Cancels);
			Assert.True(row.IsAtRest, "a canceled swipe left the row aside");
		}
		finally
		{
			SkiaAccessibilitySettings.ReduceMotion = false;
			TestTicker.Manual = false;
		}
	}
}
