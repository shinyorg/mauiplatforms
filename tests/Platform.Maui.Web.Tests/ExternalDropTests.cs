using Microsoft.Maui.Platform.Drawn.Web;

namespace Microsoft.Maui.Platform.Web.Tests;

/// <summary>
/// Drops from outside the page: MAUI Web's dropped files read like the drawn backends' (FileName, ContentType, Size,
/// FullPath, OpenReadAsync, under Properties["Files"]), and the payload the page's JavaScript hands over parses alike on
/// the DOM backend and the drawn web hosts.
/// </summary>
public class ExternalDropTests
{
	[Fact]
	public void AWebDroppedFileHasNoPath()
	{
		var file = new WebDroppedFile(7, "notes.txt", "text/plain", 5);
		Assert.Equal("notes.txt", file.FileName);
		Assert.Equal("text/plain", file.ContentType);
		Assert.Equal(5, file.Size);
		Assert.Null(file.FullPath);
		Assert.Equal("notes.txt", file.ToString());
	}

	[Fact]
	public void TheFilesKeyIsTheDrawnBackendsKey() => Assert.Equal("Files", WebDroppedFile.PropertyKey);

	[Fact]
	public void TheDomPayloadParses()
	{
		var payload = WebDropPayload.Parse("""{"text":"hi","files":[{"id":3,"name":"a.png","type":"image/png","size":42}]}""");
		Assert.Equal("hi", payload.Text);
		var file = Assert.Single(payload.Files);
		Assert.Equal(new WebDropFilePayload(3, "a.png", "image/png", 42), file);
	}

	[Fact]
	public void TheCanvasPayloadParses()
	{
		var drop = DrawnWebDrop.Parse("""{"text":"hi","files":[{"id":3,"name":"a.png","type":"image/png","size":42},{"id":4,"name":"b","type":null,"size":0},"junk"]}""");
		Assert.Equal("hi", drop.Text);
		Assert.Equal([new DrawnWebDropFile(3, "a.png", "image/png", 42), new DrawnWebDropFile(4, "b", null, 0)], drop.Files);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("""{"text":null,"files":[]}""")]
	[InlineData("""{"text":""}""")]
	public void AnEmptyCanvasPayloadHasNothing(string? json)
	{
		var drop = DrawnWebDrop.Parse(json);
		Assert.Null(drop.Text);
		Assert.Empty(drop.Files);
	}

	[Fact]
	public async Task ACanvasFileReadsItsBytesThroughThePage()
	{
		byte[] bytes = [1, 2, 3, 4, 5];
		var asked = new List<int>();
		var open = DrawnWebDrop.Opener(9,
			id => { asked.Add(id); return Task.FromResult(bytes.Length); },
			(id, into) => bytes.CopyTo(into));
		await using var first = await open();
		await using var second = await open();
		var read = new MemoryStream();
		await second.CopyToAsync(read);
		Assert.Equal(bytes, read.ToArray());
		Assert.Equal(5, first.Length);
		Assert.Equal([9, 9], asked);
	}
}
