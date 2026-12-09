using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace MauiApkRunner.Apk;

/// <summary>
/// Converts Apple's "CgBI" PNGs (what Xcode's PNG crushing puts in an app bundle) back to standard PNGs, which
/// browsers can decode: a CgBI chunk before IHDR, raw deflate without the zlib wrapper, BGRA byte order and
/// premultiplied alpha.
/// </summary>
static class CgbiPng
{
	static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	public static bool IsCgbi(byte[] png) =>
		png.Length > 16 && png.AsSpan(0, 8).SequenceEqual(Signature) && Encoding.ASCII.GetString(png, 12, 4) == "CgBI";

	public static byte[] ToStandard(byte[] png)
	{
		var chunks = ReadChunks(png);
		var ihdr = chunks.First(c => c.Type == "IHDR").Data;
		var width = BinaryPrimitives.ReadInt32BigEndian(ihdr);
		var height = BinaryPrimitives.ReadInt32BigEndian(ihdr.AsSpan(4));
		var bitDepth = ihdr[8];
		var colorType = ihdr[9];
		var interlace = ihdr[12];
		// Xcode only writes 8-bit RGB / RGBA, non-interlaced: anything else is passed through untouched.
		if (bitDepth != 8 || colorType is not (2 or 6) || interlace != 0)
			return png;

		var channels = colorType == 6 ? 4 : 3;
		var stride = width * channels;

		using var idat = new MemoryStream();
		chunks.Where(c => c.Type == "IDAT").ToList().ForEach(c => idat.Write(c.Data));
		idat.Position = 0;
		var filtered = new byte[(stride + 1) * height];
		using (var inflate = new DeflateStream(idat, CompressionMode.Decompress))
			inflate.ReadExactly(filtered);

		var pixels = Unfilter(filtered, width, height, channels);
		for (var i = 0; i < pixels.Length; i += channels)
		{
			(pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]); // BGR(A) -> RGB(A)
			if (channels == 4)
				Unpremultiply(pixels.AsSpan(i, 4));
		}

		// Re-encoded with filter "None" on every row, zlib-wrapped.
		var raw = new byte[(stride + 1) * height];
		for (var y = 0; y < height; y++)
			pixels.AsSpan(y * stride, stride).CopyTo(raw.AsSpan(y * (stride + 1) + 1));
		using var compressed = new MemoryStream();
		using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
			zlib.Write(raw);

		using var output = new MemoryStream();
		output.Write(Signature);
		chunks
			.Where(c => c.Type is not ("CgBI" or "IDAT" or "IEND"))
			.ToList()
			.ForEach(c => WriteChunk(output, c.Type, c.Data));
		WriteChunk(output, "IDAT", compressed.ToArray());
		WriteChunk(output, "IEND", []);
		return output.ToArray();
	}

	static void Unpremultiply(Span<byte> rgba)
	{
		var a = rgba[3];
		if (a is 0 or 255)
			return;
		rgba[0] = (byte)Math.Min(255, rgba[0] * 255 / a);
		rgba[1] = (byte)Math.Min(255, rgba[1] * 255 / a);
		rgba[2] = (byte)Math.Min(255, rgba[2] * 255 / a);
	}

	static byte[] Unfilter(byte[] data, int width, int height, int bpp)
	{
		var stride = width * bpp;
		var output = new byte[stride * height];
		for (var y = 0; y < height; y++)
		{
			var filter = data[y * (stride + 1)];
			var src = data.AsSpan(y * (stride + 1) + 1, stride);
			var row = output.AsSpan(y * stride, stride);
			var prior = y > 0 ? output.AsSpan((y - 1) * stride, stride) : Span<byte>.Empty;
			for (var x = 0; x < stride; x++)
			{
				int a = x >= bpp ? row[x - bpp] : 0;
				int b = y > 0 ? prior[x] : 0;
				int c = x >= bpp && y > 0 ? prior[x - bpp] : 0;
				var predictor = filter switch
				{
					1 => a,
					2 => b,
					3 => (a + b) / 2,
					4 => Paeth(a, b, c),
					_ => 0,
				};
				row[x] = (byte)(src[x] + predictor);
			}
		}
		return output;
	}

	static int Paeth(int a, int b, int c)
	{
		var p = a + b - c;
		int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
		return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
	}

	static readonly uint[] CrcTable = Enumerable.Range(0, 256)
		.Select(n => Enumerable.Range(0, 8).Aggregate((uint)n, (c, _) => (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1))
		.ToArray();

	static uint Crc32(uint crc, ReadOnlySpan<byte> data)
	{
		foreach (var b in data)
			crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
		return crc;
	}

	static List<(string Type, byte[] Data)> ReadChunks(byte[] png)
	{
		var chunks = new List<(string, byte[])>();
		var offset = 8;
		while (offset + 12 <= png.Length)
		{
			var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
			var type = Encoding.ASCII.GetString(png, offset + 4, 4);
			chunks.Add((type, png.AsSpan(offset + 8, length).ToArray()));
			offset += 12 + length;
		}
		return chunks;
	}

	static void WriteChunk(Stream output, string type, byte[] data)
	{
		Span<byte> header = stackalloc byte[8];
		BinaryPrimitives.WriteInt32BigEndian(header, data.Length);
		Encoding.ASCII.GetBytes(type, header[4..]);
		output.Write(header);
		output.Write(data);

		var crc = Crc32(Crc32(0xFFFFFFFF, header[4..]), data) ^ 0xFFFFFFFF;
		Span<byte> crcBytes = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
		output.Write(crcBytes);
	}
}
