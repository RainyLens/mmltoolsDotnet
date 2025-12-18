namespace mml.tests;

using System.IO.Compression;

public sealed class MmlZipPackageLoaderTests
{
	[Fact]
	public void Strict_parser_ignores_prefix_metadata_before_MML_at()
	{
		string text = "Title: Foo\nComposer: Bar\n\nMML@c,d,e;\n";
		Assert.True(MmlThreeChannelParser.TryParseStrict(text, out var mml, out var err), err.ToString());
		Assert.Equal("c", mml.Channel1);
		Assert.Equal("d", mml.Channel2);
		Assert.Equal("e", mml.Channel3);
	}

	[Fact]
	public void Strict_parser_rejects_trailing_non_whitespace_after_semicolon()
	{
		string text = "meta\nMML@c,d,e;NOT_ALLOWED";
		Assert.False(MmlThreeChannelParser.TryParseStrict(text, out _, out var err));
		Assert.Equal("trailing_garbage", err.Code);
	}

	[Fact]
	public void LoadFromZipStream_accepts_txt_entries()
	{
		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			WriteEntry(zip, "piano1.txt", "MML@c,c,c;");
			WriteEntry(zip, "piano2.txt", "MML@d,d,d;");
			WriteEntry(zip, "piano3.txt", "MML@e,e,e;");
		}

		ms.Position = 0;
		var result = MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "mem.zip");

		Assert.True(result.Success, string.Join("\n", result.Diagnostics));
		Assert.Equal(3, result.Parts.Count);
		Assert.Equal(new[] { "piano1", "piano2", "piano3" }, result.Parts.Select(p => p.Name).OrderBy(n => n).ToArray());
	}

	[Fact]
	public void LoadFromZipStream_accepts_3mle_style_txt_entries()
	{
		const string text = "Title: Foo\n[Channel1]\no4 cdef\n[Channel2]\no4 efg\n[Channel3]\no4 gab\n";

		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			WriteEntry(zip, "guitar.txt", text);
		}

		ms.Position = 0;
		var result = MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "mem.zip");
		Assert.True(result.Success, string.Join("\n", result.Diagnostics));
		var p = Assert.Single(result.Parts);
		Assert.Equal("guitar", p.Name);
		Assert.Contains("cdef", p.Mml.Channel1, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("efg", p.Mml.Channel2, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("gab", p.Mml.Channel3, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void LoadFromZipStream_accepts_realistic_3mle_with_settings_and_extension_block()
	{
		// Real-world 3MLE files often include a [Settings] section and a trailing [3MLE EXTENSION] block.
		// The loader should:
		// - ignore settings/metadata before channels
		// - concatenate channel lines
		// - stop reading at [3MLE EXTENSION]
		const string text = "[Settings]\nEncoding=ks_c_5601-1987\nTitle=THIS_HAS_A_T\n\n[Channel1]\n"
			+ "t90 o4 cdef\n"
			+ "ga>b<\n"
			+ "[Channel2]\n"
			+ "v15l8<c-f+bf+\n"
			+ "[Channel3]\n"
			+ "r1\n"
			+ "\n[3MLE EXTENSION]\n"
			+ "/* DO NOT EDIT!! */\n"
			+ "c=123\n";

		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			WriteEntry(zip, "piano1.txt", text);
		}

		ms.Position = 0;
		var result = MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "mem.zip");
		Assert.True(result.Success, string.Join("\n", result.Diagnostics));
		var p = Assert.Single(result.Parts);
		Assert.Equal("piano1", p.Name);

		Assert.Contains("t90", p.Mml.Channel1, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("cdef", p.Mml.Channel1, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("ga>b<", p.Mml.Channel1, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("DO NOT EDIT", p.Mml.Channel1, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("v15", p.Mml.Channel2, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("r1", p.Mml.Channel3, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void LoadFromZipStream_allows_mml_entries_without_MML_at()
	{
		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			// Legacy combined MML: 3 tracks, optional ';'
			WriteEntry(zip, "piano1.mml", "c,d,e;");
			// Single-track score: mapped to ch1
			WriteEntry(zip, "piano2.mml", "o4 cdefgab");
			// Two tracks: mapped to ch1/ch2
			WriteEntry(zip, "piano3.mml", "cdef, gabr;");
		}

		ms.Position = 0;
		var result = MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "mem.zip");
		Assert.True(result.Success, string.Join("\n", result.Diagnostics));
		Assert.Equal(3, result.Parts.Count);

		var p1 = result.Parts.Single(p => p.Name.Equals("piano1", StringComparison.OrdinalIgnoreCase));
		Assert.Equal("c", p1.Mml.Channel1);
		Assert.Equal("d", p1.Mml.Channel2);
		Assert.Equal("e", p1.Mml.Channel3);

		var p2 = result.Parts.Single(p => p.Name.Equals("piano2", StringComparison.OrdinalIgnoreCase));
		Assert.Contains("c", p2.Mml.Channel1, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(string.Empty, p2.Mml.Channel2);
		Assert.Equal(string.Empty, p2.Mml.Channel3);
	}

	[Fact]
	public void LoadFromZipStream_reports_when_no_mml_or_txt_entries()
	{
		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			WriteEntry(zip, "piano1.mid", "dummy");
		}

		ms.Position = 0;
		var result = MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "mem.zip");

		Assert.False(result.Success);
		Assert.Contains(result.Diagnostics, d => d.Contains("No .mml or .txt files found", StringComparison.OrdinalIgnoreCase));
	}

	private static void WriteEntry(ZipArchive zip, string name, string text)
	{
		var entry = zip.CreateEntry(name);
		using var stream = entry.Open();
		using var writer = new StreamWriter(stream);
		writer.Write(text);
	}
}
