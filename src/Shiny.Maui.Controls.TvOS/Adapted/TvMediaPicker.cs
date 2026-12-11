using System.Runtime.CompilerServices;
using AVFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;
using Photos;
using Shiny.Maui.Controls.Media;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// MAUI's <see cref="IMediaPicker"/> for Apple TV, where MAUI has none: tvOS has neither the system photo picker
/// (<c>PHPickerViewController</c> and <c>UIImagePickerController</c> are unavailable on tvOS) nor a camera, but it
/// does have the Photos library (the iCloud photos the user signed in with). Picking shows the library as a grid of
/// focusable thumbnails: Select picks one (or ticks it when several may be picked, then the Add button finishes),
/// Menu leaves without a pick. Capture is not supported. <c>UseShinyTvControls()</c> installs it as
/// <c>MediaPicker.Default</c>, which Shiny's <see cref="MediaPickerButton"/> uses. The app needs
/// <c>NSPhotoLibraryUsageDescription</c> in its Info.plist.
/// </summary>
public sealed class TvMediaPicker : IMediaPicker
{
    public static TvMediaPicker Default { get; } = new();

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "SetDefault")]
    static extern void SetDefault([UnsafeAccessorType("Microsoft.Maui.Media.MediaPicker, Microsoft.Maui.Essentials")] object? target, IMediaPicker? implementation);

    /// <summary>Makes this picker <c>MediaPicker.Default</c> (MAUI's own is only a stub on tvOS).</summary>
    public static void Install() => SetDefault(null, Default);

    public bool IsCaptureSupported => false;

    [Obsolete("Switch to PickPhotosAsync which also allows multiple selections.")]
    public async Task<FileResult?> PickPhotoAsync(MediaPickerOptions? options = null) =>
        (await PickAsync(PHAssetMediaType.Image, options?.Title, 1, options)).FirstOrDefault();

    public Task<List<FileResult>> PickPhotosAsync(MediaPickerOptions? options = null) =>
        PickAsync(PHAssetMediaType.Image, options?.Title, options?.SelectionLimit ?? 1, options);

    [Obsolete("Switch to PickVideosAsync which also allows multiple selections.")]
    public async Task<FileResult?> PickVideoAsync(MediaPickerOptions? options = null) =>
        (await PickAsync(PHAssetMediaType.Video, options?.Title, 1, options)).FirstOrDefault();

    public Task<List<FileResult>> PickVideosAsync(MediaPickerOptions? options = null) =>
        PickAsync(PHAssetMediaType.Video, options?.Title, options?.SelectionLimit ?? 1, options);

    public Task<FileResult?> CapturePhotoAsync(MediaPickerOptions? options = null) =>
        throw new FeatureNotSupportedException("Apple TV has no camera.");

    public Task<FileResult?> CaptureVideoAsync(MediaPickerOptions? options = null) =>
        throw new FeatureNotSupportedException("Apple TV has no camera.");

    static async Task<List<FileResult>> PickAsync(PHAssetMediaType type, string? title, int limit, MediaPickerOptions? options)
    {
        var status = await PHPhotoLibrary.RequestAuthorizationAsync(PHAccessLevel.ReadWrite);
        if (status != PHAuthorizationStatus.Authorized)
            throw new PermissionException("Access to the photo library was not granted.");

        // Essentials' MainThread has no tvOS implementation (it throws there): hop to the main queue ourselves
        var presented = new TaskCompletionSource<Task<IReadOnlyList<PHAsset>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() => presented.TrySetResult(Present(type, title, limit)));
        var picked = await await presented.Task;
        var results = new List<FileResult>();
        foreach (var asset in picked)
        {
            var file = type == PHAssetMediaType.Video ? await ExportVideo(asset) : await ExportImage(asset, options);
            if (file != null)
                results.Add(file);
        }
        return results;
    }

    static Task<IReadOnlyList<PHAsset>> Present(PHAssetMediaType type, string? title, int limit)
    {
        var result = new TaskCompletionSource<IReadOnlyList<PHAsset>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var presenter = TopViewController();
        if (presenter == null)
        {
            result.TrySetResult([]);
            return result.Task;
        }
        var fetch = new PHFetchOptions { SortDescriptors = [new NSSortDescriptor("creationDate", false)] };
        var assets = PHAsset.FetchAssets(type, fetch);
        var controller = new TvPhotoPickerController(assets, title ?? (type == PHAssetMediaType.Video ? "Choose a Video" : "Choose a Photo"), Math.Max(1, limit), result);
        presenter.PresentViewController(controller, true, null);
        return result.Task;
    }

    static Task<FileResult?> ExportImage(PHAsset asset, MediaPickerOptions? options)
    {
        var done = new TaskCompletionSource<FileResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var width = options?.MaximumWidth ?? 2048;
        var height = options?.MaximumHeight ?? 2048;
        var request = new PHImageRequestOptions
        {
            DeliveryMode = PHImageRequestOptionsDeliveryMode.HighQualityFormat,
            NetworkAccessAllowed = true,
            Synchronous = false,
        };
        PHImageManager.DefaultManager.RequestImageForAsset(asset, new CGSize(width, height), PHImageContentMode.AspectFit, request, (image, _) =>
        {
            var quality = options == null ? 0.92 : Math.Clamp(options.CompressionQuality, 1, 100) / 100.0;
            var data = image?.AsJPEG((nfloat)quality);
            if (data == null)
            {
                done.TrySetResult(null);
                return;
            }
            var path = Path.Combine(Path.GetTempPath(), $"tv-photo-{Guid.NewGuid():N}.jpg");
            done.TrySetResult(data.Save(NSUrl.FromFilename(path), true) ? new FileResult(path, "image/jpeg") : null);
        });
        return done.Task;
    }

    static Task<FileResult?> ExportVideo(PHAsset asset)
    {
        var done = new TaskCompletionSource<FileResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new PHVideoRequestOptions { NetworkAccessAllowed = true, DeliveryMode = PHVideoRequestOptionsDeliveryMode.HighQualityFormat };
        PHImageManager.DefaultManager.RequestAVAsset(asset, request, (avAsset, _, _) =>
        {
            if (avAsset is not AVUrlAsset { Url: { Path: { } source } })
            {
                done.TrySetResult(null);
                return;
            }
            var path = Path.Combine(Path.GetTempPath(), $"tv-video-{Guid.NewGuid():N}{Path.GetExtension(source)}");
            File.Copy(source, path, true);
            done.TrySetResult(new FileResult(path, "video/quicktime"));
        });
        return done.Task;
    }

    static UIViewController? TopViewController()
    {
        var scene = UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>().FirstOrDefault();
        var window = scene?.Windows.FirstOrDefault(w => w.IsKeyWindow) ?? scene?.Windows.FirstOrDefault();
        var controller = window?.RootViewController;
        while (controller?.PresentedViewController is { } presented)
            controller = presented;
        return controller;
    }

    /// <summary>
    /// Gives Shiny's photo strip the TV picker: it goes straight to the library (no camera to offer), the TV
    /// picker is MediaPicker.Default, and picked photos show.
    /// </summary>
    internal static void Attach(MediaPickerButton picker)
    {
        if (!picker.IsSet(MediaPickerButton.AllowCameraProperty))
            picker.AllowCamera = false;

        // Shiny follows Photos with a handler that starts with Essentials' MainThread.IsMainThread, which has no tvOS
        // implementation and throws, so a picked photo never showed: the subscription is taken over, as the ported
        // grids do with their ItemsSource
        TakeOverPhotos(picker);
        picker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == MediaPickerButton.PhotosProperty.PropertyName)
                picker.Dispatcher.Dispatch(() => TakeOverPhotos(picker));
        };
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "photosSubscription")]
    static extern ref IDisposable? PhotosSubscription(MediaPickerButton picker);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaisePhotosChanged")]
    static extern void RaisePhotosChanged(MediaPickerButton picker);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "UpdateView")]
    static extern void UpdateView(MediaPickerButton picker);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "carousel")]
    static extern ref CarouselGallery.CarouselGallery Carousel(MediaPickerButton picker);

    static void TakeOverPhotos(MediaPickerButton picker)
    {
        // the strip's carousel follows Photos too, with Shiny's same MainThread check, before it is ever shown
        ShinyCollectionChanges.Defuse(Carousel(picker));

        ref var subscription = ref PhotosSubscription(picker);
        subscription?.Dispose();
        subscription = null;
        if (picker.Photos is not System.Collections.Specialized.INotifyCollectionChanged source)
            return;

        var weak = new WeakReference<MediaPickerButton>(picker);
        void Run()
        {
            if (!weak.TryGetTarget(out var target))
                return;
            RaisePhotosChanged(target);
            UpdateView(target);
        }
        void OnChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (picker.Dispatcher.IsDispatchRequired)
                picker.Dispatcher.Dispatch(Run);
            else
                Run();
        }
        source.CollectionChanged += OnChanged;
        subscription = new Unsubscribe(() => source.CollectionChanged -= OnChanged);
    }

    sealed class Unsubscribe(Action dispose) : IDisposable
    {
        Action? onDispose = dispose;

        public void Dispose()
        {
            onDispose?.Invoke();
            onDispose = null;
        }
    }
}

/// <summary>The photo library as a grid of focusable thumbnails, presented full screen; Menu dismisses it.</summary>
sealed class TvPhotoPickerController : UIViewController, IUICollectionViewDataSource, IUICollectionViewDelegate
{
    const string CellId = "TvPhotoCell";
    static readonly CGSize ThumbSize = new(330, 220);

    readonly PHFetchResult assets;
    readonly string title;
    readonly int limit;
    readonly TaskCompletionSource<IReadOnlyList<PHAsset>> result;
    readonly List<PHAsset> ticked = [];
    readonly PHCachingImageManager images = new();
    IReadOnlyList<PHAsset>? chosen;
    UICollectionView? grid;
    UIButton? addButton;

    public TvPhotoPickerController(PHFetchResult assets, string title, int limit, TaskCompletionSource<IReadOnlyList<PHAsset>> result)
    {
        this.assets = assets;
        this.title = title;
        this.limit = limit;
        this.result = result;
        ModalPresentationStyle = UIModalPresentationStyle.FullScreen;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = TvTheme.ToUI(TvTheme.Current.Background);

        var heading = new UILabel
        {
            Text = title,
            Font = UIFont.BoldSystemFontOfSize(52)!,
            TextColor = UIColor.White,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        View.AddSubview(heading);

        var layout = new UICollectionViewFlowLayout
        {
            ItemSize = ThumbSize,
            MinimumInteritemSpacing = 48,
            MinimumLineSpacing = 64,
            SectionInset = new UIEdgeInsets(40, 0, 80, 0),
        };
        grid = new UICollectionView(CGRect.Empty, layout)
        {
            BackgroundColor = UIColor.Clear,
            ClipsToBounds = false,
            RemembersLastFocusedIndexPath = true,
            TranslatesAutoresizingMaskIntoConstraints = false,
            WeakDataSource = this,
            WeakDelegate = this,
        };
        grid.RegisterClassForCell(typeof(TvPhotoCell), CellId);
        View.AddSubview(grid);

        var gutter = (nfloat)TvTheme.Current.Gutter;
        var constraints = new List<NSLayoutConstraint>
        {
            heading.TopAnchor.ConstraintEqualTo(View.TopAnchor, 60),
            heading.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor, gutter),
            grid.TopAnchor.ConstraintEqualTo(heading.BottomAnchor, 20),
            grid.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor, gutter),
            grid.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor, -gutter),
            grid.BottomAnchor.ConstraintEqualTo(View.BottomAnchor),
        };

        if (limit > 1)
        {
            addButton = new UIButton(UIButtonType.System) { TranslatesAutoresizingMaskIntoConstraints = false };
            addButton.PrimaryActionTriggered += (_, _) => Finish(ticked.ToList());
            View.AddSubview(addButton);
            constraints.Add(addButton.CenterYAnchor.ConstraintEqualTo(heading.CenterYAnchor));
            constraints.Add(addButton.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor, -gutter));
            UpdateAddButton();
        }

        if (assets.Count == 0)
        {
            var empty = new UILabel
            {
                Text = "There are no photos in this Apple TV's library.",
                Font = UIFont.SystemFontOfSize(34)!,
                TextColor = UIColor.FromWhiteAlpha(1, 0.6f),
                TranslatesAutoresizingMaskIntoConstraints = false,
            };
            View.AddSubview(empty);
            constraints.Add(empty.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor));
            constraints.Add(empty.CenterYAnchor.ConstraintEqualTo(View.CenterYAnchor));
        }
        NSLayoutConstraint.ActivateConstraints(constraints.ToArray());
    }

    void UpdateAddButton() =>
        addButton?.SetTitle(ticked.Count == 0 ? "Add" : $"Add {ticked.Count}", UIControlState.Normal);

    public nint GetItemsCount(UICollectionView collectionView, nint section) => (nint)assets.Count;

    public UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
    {
        var cell = (TvPhotoCell)collectionView.DequeueReusableCell(CellId, indexPath);
        var asset = (PHAsset)assets[indexPath.Item];
        cell.Show(asset, images, ThumbSize, ticked.Contains(asset));
        return cell;
    }

    [Export("collectionView:didSelectItemAtIndexPath:")]
    public void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        var asset = (PHAsset)assets[indexPath.Item];
        if (limit == 1)
        {
            Finish([asset]);
            return;
        }
        if (!ticked.Remove(asset) && ticked.Count < limit)
            ticked.Add(asset);
        (collectionView.CellForItem(indexPath) as TvPhotoCell)?.SetTicked(ticked.Contains(asset));
        UpdateAddButton();
    }

    void Finish(IReadOnlyList<PHAsset> picked)
    {
        if (chosen != null)
            return;
        chosen = picked;
        DismissViewController(true, null);
    }

    // gone with a pick, or with Menu (which dismisses a presented controller on tvOS): a cancel
    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        result.TrySetResult(chosen ?? []);
    }
}

/// <summary>A thumbnail that lifts and tilts under the focus, as tvOS's own photo grids do.</summary>
sealed class TvPhotoCell : UICollectionViewCell
{
    readonly UIImageView image = new()
    {
        ContentMode = UIViewContentMode.ScaleAspectFill,
        AdjustsImageWhenAncestorFocused = true,
        ClipsToBounds = false,
    };
    readonly UIImageView tick = new(UIImage.GetSystemImage("checkmark.circle.fill"))
    {
        TintColor = UIColor.White,
        Hidden = true,
    };
    int request;

    public TvPhotoCell() => Build();

    public TvPhotoCell(CGRect frame) : base(frame) => Build();

    public TvPhotoCell(ObjCRuntime.NativeHandle handle) : base(handle) => Build();

    void Build()
    {
        ContentView.AddSubview(image);
        image.OverlayContentView.AddSubview(tick);
        IsAccessibilityElement = true;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        image.Frame = ContentView.Bounds;
        tick.Frame = new CGRect(ContentView.Bounds.Width - 64, 16, 48, 48);
    }

    public void Show(PHAsset asset, PHCachingImageManager images, CGSize size, bool ticked)
    {
        image.Image = null;
        SetTicked(ticked);
        var created = asset.CreationDate is { } date ? ((DateTime)date).ToLocalTime().ToString("D") : null;
        AccessibilityLabel = asset.MediaType == PHAssetMediaType.Video ? $"Video {created}" : $"Photo {created}";
        var scale = UIScreen.MainScreen.Scale * 1.2;
        var id = ++request;
        images.RequestImageForAsset(asset, new CGSize(size.Width * scale, size.Height * scale), PHImageContentMode.AspectFill,
            new PHImageRequestOptions { NetworkAccessAllowed = true, DeliveryMode = PHImageRequestOptionsDeliveryMode.Opportunistic },
            (thumb, _) =>
            {
                if (id == request)
                    image.Image = thumb;
            });
    }

    public void SetTicked(bool ticked)
    {
        tick.Hidden = !ticked;
        AccessibilityTraits = ticked ? UIAccessibilityTrait.Selected : UIAccessibilityTrait.None;
    }
}
