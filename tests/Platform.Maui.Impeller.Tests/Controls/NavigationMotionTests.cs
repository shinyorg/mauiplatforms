using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Controls;

/// <summary>
/// Push and pop keep both pages in the scene while the transition runs (drawing needs a GPU, so this checks the
/// nodes and their motion, not pixels): the leaving page goes when it ends, taps wait for it.
/// </summary>
[Collection("Impeller app")]
public class NavigationMotionTests
{
	[Fact]
	public void PushAndPopSlideBothPagesOnTheCupertinoStack()
	{
		var style = ImpellerPageHost.DefaultStyle;
		ImpellerPageHost.DefaultStyle = ImpellerPageTransitionStyle.Cupertino;
		try
		{
			var first = new ContentPage { Title = "First" };
			var navigation = new NavigationPage(first);
			var root = TestImpellerApplication.Instance.Open(() => navigation, 400, 600);
			var host = ((ImpellerNavigationView)navigation.Handler!.PlatformView!).PageHost;
			var firstNode = (ImpellerView)first.Handler!.PlatformView!;

			var second = new ContentPage { Title = "Second" };
			_ = navigation.PushAsync(second, true);
			TestImpellerApplication.Settle(root);
			var secondNode = (ImpellerView)second.Handler!.PlatformView!;
			Assert.True(host.IsTransitioning);
			Assert.Contains(firstNode, host.Children);
			Assert.Equal(secondNode, host.Children[^1]);
			Assert.True(firstNode.Semantics.IsExcluded);
			Assert.Equal(400, secondNode.TranslationX);
			Assert.Equal(host, root.HitTestWindow(new Point(200, host.BoundsInRoot().Center.Y)));

			host.Finish();
			Assert.Equal([secondNode], host.Children);
			Assert.Equal(0, secondNode.TranslationX);
			Assert.False(firstNode.Semantics.IsExcluded);

			_ = navigation.PopAsync(true);
			TestImpellerApplication.Settle(root);
			Assert.True(host.IsTransitioning);
			Assert.Equal(firstNode, host.Children[0]);
			Assert.Equal(secondNode, host.Children[^1]);
			host.Finish();
			Assert.Equal([firstNode], host.Children);
			Assert.Equal(0, firstNode.TranslationX);
		}
		finally
		{
			ImpellerPageHost.DefaultStyle = style;
		}
	}

	[Fact]
	public void ShellPushesAndPopsWithinASection()
	{
		var style = ImpellerPageHost.DefaultStyle;
		ImpellerPageHost.DefaultStyle = ImpellerPageTransitionStyle.Material;
		try
		{
			var home = new ContentPage { Title = "Home" };
			var shell = new Microsoft.Maui.Controls.Shell { Items = { new ShellContent { Content = home } } };
			var root = TestImpellerApplication.Instance.Open(() => shell, 400, 600);
			var host = ((ImpellerShellView)shell.Handler!.PlatformView!).PageHost;
			var homeNode = (ImpellerView)home.Handler!.PlatformView!;

			var detail = new ContentPage { Title = "Detail" };
			_ = shell.Navigation.PushAsync(detail, true);
			TestImpellerApplication.Settle(root);
			var detailNode = (ImpellerView)detail.Handler!.PlatformView!;
			Assert.True(host.IsTransitioning);
			Assert.Contains(homeNode, host.Children);
			Assert.Equal(0, detailNode.Opacity);
			host.Finish();
			Assert.Equal([detailNode], host.Children);
			Assert.Equal(1, detailNode.Opacity);

			_ = shell.Navigation.PopAsync(false);
			TestImpellerApplication.Settle(root);
			Assert.False(host.IsTransitioning);
			Assert.Equal([homeNode], host.Children);
		}
		finally
		{
			ImpellerPageHost.DefaultStyle = style;
		}
	}
}
