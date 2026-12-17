using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Metadata.Notebook.Exceptions;
using SkyCD.Plugin.Metadata.Notebook.Export;
using SkyCD.Plugin.Metadata.Notebook.Models;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Properties;
using SkyCD.TestSupport;
using Xunit;

namespace SkyCD.Plugin.Metadata.Notebook.Tests;

public sealed class NotebookPreviewPluginTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void Descriptor_ClaimsTheSameSourcesAsMetadata()
    {
        var preview = new NotebookPreviewPlugin();
        var metadata = new NotebookMetadataPlugin(new RecordingTranslationService());

        Assert.Equal(NotebookSchema.Extensions, preview.SupportedExtensions);
        Assert.Equal(NotebookSchema.ContentTypes, preview.SupportedContentTypes);
        Assert.True(preview.GatheringPriority > metadata.GatheringPriority);
        Assert.False(preview.IsOptIn);
        Assert.IsAssignableFrom<IMetadataGatherer>(preview);
    }

    [Fact]
    public async Task Preview_RendersDeterministicPngForValidNotebook()
    {
        var content = NotebookFixtures.Bytes(NotebookFixtures.FullNotebook);
        var options = new NotebookPluginOptions(maxThumbnailDimension: 256);
        var first = await GatherPreviewAsync(new NotebookPreviewPlugin(options), content, "fixture.ipynb");
        var second = await GatherPreviewAsync(new NotebookPreviewPlugin(options), content, "fixture.ipynb");

        var firstPng = Assert.IsType<byte[]>(first[KnownPropertyKeys.Thumbnail]);
        var secondPng = Assert.IsType<byte[]>(second[KnownPropertyKeys.Thumbnail]);
        Assert.True(firstPng.Length > 8);
        Assert.Equal(PngSignature, firstPng.Take(8).ToArray());
        Assert.Equal(firstPng, secondPng);

        var metadata = await GatherMetadataAsync(content, "fixture.ipynb");
        Assert.True(Assert.IsType<bool>(metadata[NotebookSchema.Valid]));
        Assert.DoesNotContain(KnownPropertyKeys.Thumbnail, metadata.Keys);
    }

    [Fact]
    public async Task Preview_IsOmittedForInvalidEmptyAndTextlessNotebooks()
    {
        foreach (var source in new[]
                 {
                     NotebookFixtures.CorruptNotebook,
                     NotebookFixtures.NotANotebook,
                     NotebookFixtures.LegacyNotebook,
                     NotebookFixtures.TextlessNotebook,
                     string.Empty
                 })
        {
            var renderer = new RecordingRenderer();
            var result = await GatherPreviewAsync(
                new NotebookPreviewPlugin(NotebookPluginOptions.Default, renderer),
                NotebookFixtures.Bytes(source), "fixture.ipynb");

            Assert.DoesNotContain(KnownPropertyKeys.Thumbnail, result.Keys);
            Assert.Equal(0, renderer.CallCount);
        }

        var corrupt = await GatherMetadataAsync(NotebookFixtures.Bytes(NotebookFixtures.CorruptNotebook), "fixture.ipynb");
        Assert.False(Assert.IsType<bool>(corrupt[NotebookSchema.Valid]));
        Assert.Equal("invalid-json", corrupt[NotebookSchema.ErrorCode]);
    }

    [Fact]
    public async Task Preview_IsOmittedWhenRendererIsUnavailableAndNullRendererIsRejected()
    {
        var content = NotebookFixtures.Bytes(NotebookFixtures.FullNotebook);
        var unavailable = new UnavailableRenderer();
        var result = await GatherPreviewAsync(
            new NotebookPreviewPlugin(NotebookPluginOptions.Default, unavailable), content, "fixture.ipynb");

        Assert.DoesNotContain(KnownPropertyKeys.Thumbnail, result.Keys);
        Assert.Equal(0, unavailable.CallCount);
        Assert.Throws<ArgumentNullException>(() =>
            new NotebookPreviewPlugin(NotebookPluginOptions.Default, null!));
    }

    [Fact]
    public async Task Preview_PassesBoundedSummaryAndConfiguredDimensionToRenderer()
    {
        var renderer = new RecordingRenderer();
        var options = new NotebookPluginOptions(
            maxThumbnailDimension: 17,
            maxRenderedCharacters: 80,
            maxRenderedCells: 4,
            maxExcerptCharacters: 12);
        var content = NotebookFixtures.Bytes(NotebookFixtures.FullNotebook);

        var result = await GatherPreviewAsync(new NotebookPreviewPlugin(options, renderer), content, "analysis.ipynb");

        Assert.True(result.ContainsKey(KnownPropertyKeys.Thumbnail));
        Assert.Equal(17, renderer.MaxDimension);
        var lines = Assert.IsAssignableFrom<IReadOnlyList<NotebookPreviewLine>>(renderer.Lines);
        Assert.True(lines[0].IsHeading);
        Assert.Equal("analysis \u2014 ipynb", lines[0].Text);
        Assert.Contains(lines, line => line.Text == "Format: ipynb 4.5");
        Assert.Contains(lines, line => line.Text == "Language: python");
        Assert.Contains(lines, line => line.Text == "Revenue check" && line.IsHeading);
        Assert.Contains(lines, line => line.Text.StartsWith("Code: ", StringComparison.Ordinal));
        Assert.True(lines.Sum(line => line.Text.Length) <= options.MaxRenderedCharacters);
        Assert.All(lines.Where(line => !line.IsHeading), line => Assert.True(line.Text.Length <= 24));
    }

    [Fact]
    public async Task Preview_DoesNotRenderStoredOutputs()
    {
        var renderer = new RecordingRenderer();
        var content = NotebookFixtures.Bytes(NotebookFixtures.FullNotebook);

        var result = await GatherPreviewAsync(
            new NotebookPreviewPlugin(NotebookPluginOptions.Default, renderer), content, "fixture.ipynb");

        Assert.True(result.ContainsKey(KnownPropertyKeys.Thumbnail));
        var lines = Assert.IsAssignableFrom<IReadOnlyList<NotebookPreviewLine>>(renderer.Lines);
        Assert.Contains(lines, line => line.Text == "Code: print(6 * 7)");
        Assert.DoesNotContain(lines, line => line.Text.Contains("SENTINEL", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_HonoursRenderedCellLimit()
    {
        var renderer = new RecordingRenderer();
        var options = new NotebookPluginOptions(maxRenderedCells: 1);
        var content = NotebookFixtures.Bytes(NotebookFixtures.ManyCells(6));

        var result = await GatherPreviewAsync(new NotebookPreviewPlugin(options, renderer), content, "many.ipynb");

        Assert.True(result.ContainsKey(KnownPropertyKeys.Thumbnail));
        var lines = Assert.IsAssignableFrom<IReadOnlyList<NotebookPreviewLine>>(renderer.Lines);
        Assert.Contains(lines, line => line.Text == "Cell 0" && line.IsHeading);
        Assert.DoesNotContain(lines, line => line.Text == "Cell 1");
    }

    [Fact]
    public async Task Preview_IsOmittedForOversizedSourceWithoutChargingTheStream()
    {
        var source = new ByteArrayMetadataStream(NotebookFixtures.Bytes(NotebookFixtures.FullNotebook));
        var renderer = new RecordingRenderer();
        var options = new NotebookPluginOptions(maxSourceBytes: 4);

        using (source)
        using (var input = new MetadataGatheringInput("fixture.ipynb", source))
        {
            var properties = new Dictionary<string, object>();
            await new NotebookPreviewPlugin(options, renderer)
                .GatherAsync(MetadataTarget.FilePath("fixture.ipynb"), properties, input, CancellationToken.None);
            Assert.DoesNotContain(KnownPropertyKeys.Thumbnail, properties.Keys);
        }

        Assert.Equal(0, source.ChargedBytes);
        Assert.Equal(0, renderer.CallCount);
        var bytes = NotebookFixtures.Bytes(NotebookFixtures.FullNotebook);
        var metadata = new NotebookMetadataPlugin(new RecordingTranslationService(), options);
        await Assert.ThrowsAsync<NotebookSourceTooLargeException>(() =>
            GatherMetadataAsync(metadata, bytes, "fixture.ipynb"));
    }

    [Fact]
    public async Task Preview_Cancellation_IsHonoured()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var renderer = new RecordingRenderer();
        var content = NotebookFixtures.Bytes(NotebookFixtures.FullNotebook);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GatherWithTokenAsync(
            new NotebookPreviewPlugin(NotebookPluginOptions.Default, renderer), content, "fixture.ipynb", source.Token));
        Assert.Equal(0, renderer.CallCount);
    }

    [Fact]
    public async Task Preview_SkipsUnsupportedExtension()
    {
        var renderer = new RecordingRenderer();
        var result = await GatherPreviewAsync(
            new NotebookPreviewPlugin(NotebookPluginOptions.Default, renderer),
            NotebookFixtures.Bytes(NotebookFixtures.FullNotebook), "fixture.txt");

        Assert.DoesNotContain(KnownPropertyKeys.Thumbnail, result.Keys);
        Assert.Equal(0, renderer.CallCount);
    }

    private static async Task<Dictionary<string, object>> GatherPreviewAsync(
        NotebookPreviewPlugin plugin, byte[] content, string fileName)
    {
        using var source = new ByteArrayMetadataStream(content);
        using var input = new MetadataGatheringInput(fileName, source);
        var properties = new Dictionary<string, object>();
        await plugin.GatherAsync(MetadataTarget.FilePath(fileName), properties, input, CancellationToken.None);
        return properties;
    }

    private static async Task<Dictionary<string, object>> GatherWithTokenAsync(
        NotebookPreviewPlugin plugin, byte[] content, string fileName, CancellationToken token)
    {
        using var source = new ByteArrayMetadataStream(content);
        using var input = new MetadataGatheringInput(fileName, source);
        var properties = new Dictionary<string, object>();
        await plugin.GatherAsync(MetadataTarget.FilePath(fileName), properties, input, token);
        return properties;
    }

    private static async Task<Dictionary<string, object>> GatherMetadataAsync(byte[] content, string fileName)
    {
        return await GatherMetadataAsync(new NotebookMetadataPlugin(new RecordingTranslationService()), content, fileName);
    }

    private static async Task<Dictionary<string, object>> GatherMetadataAsync(
        NotebookMetadataPlugin plugin, byte[] content, string fileName)
    {
        using var source = new ByteArrayMetadataStream(content);
        using var input = new MetadataGatheringInput(fileName, source);
        var properties = new Dictionary<string, object>();
        await plugin.GatherAsync(MetadataTarget.FilePath(fileName), properties, input, CancellationToken.None);
        return properties;
    }

    private sealed class RecordingRenderer : INotebookThumbnailRenderer
    {
        public bool IsAvailable => true;
        public IReadOnlyList<NotebookPreviewLine>? Lines { get; private set; }
        public int MaxDimension { get; private set; }
        public int CallCount { get; private set; }

        public Task<byte[]?> RenderAsync(IReadOnlyList<NotebookPreviewLine> lines, int maxDimension,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            Lines = lines;
            MaxDimension = maxDimension;
            return Task.FromResult<byte[]?>([0x89, 0x50, 0x4E, 0x47]);
        }
    }

    private sealed class UnavailableRenderer : INotebookThumbnailRenderer
    {
        public bool IsAvailable => false;
        public int CallCount { get; private set; }

        public Task<byte[]?> RenderAsync(IReadOnlyList<NotebookPreviewLine> lines, int maxDimension,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult<byte[]?>(null);
        }
    }
}
