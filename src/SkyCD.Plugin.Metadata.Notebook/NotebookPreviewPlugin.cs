using SkyCD.SDK.Properties;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.Plugin.Metadata.Notebook.Exceptions;
using SkyCD.Plugin.Metadata.Notebook.Export;
using SkyCD.Plugin.Metadata.Notebook.Models;
using SkyCD.Plugin.Metadata.Notebook.Parsing;

namespace SkyCD.Plugin.Metadata.Notebook;

/// <summary>
/// Draws a bounded first page for a notebook: its name, format and language, followed by the leading note
/// and code cell headings or short excerpts. Notebook code is never executed and stored outputs are not
/// decoded; an invalid, empty or text-less notebook gets no page and the metadata result is unaffected.
/// </summary>
public sealed class NotebookPreviewPlugin : IMetadataGatherer
{
    public string SourceId => NotebookSchema.PreviewSchemaId;
    public string DisplayName => "Notebook Preview";
    public IReadOnlyList<string> SupportedExtensions => NotebookSchema.Extensions;
    public IReadOnlyList<string> SupportedContentTypes => NotebookSchema.ContentTypes;
    public bool IsSupported(MetadataGatheringInput input) =>
        input.MatchesFile(SupportedExtensions, SupportedContentTypes);

    Task<MetadataGatheringResult> IMetadataGatherer.GatherAsync(MetadataTarget target,
        IDictionary<string, object> properties, CancellationToken cancellationToken) =>
        Task.FromResult(MetadataGatheringResult.Skip(SourceId));

    /// <summary>Above the metadata plugin's priority, so this page wins the list thumbnail.</summary>
    internal const int PreviewPriority = 10;

    private readonly NotebookPluginOptions options;
    private readonly INotebookThumbnailRenderer renderer;
    public NotebookPreviewPlugin()
        : this(NotebookPluginOptions.Default, new SkiaNotebookThumbnailRenderer())
    {
    }

    public NotebookPreviewPlugin(NotebookPluginOptions options)
        : this(options, new SkiaNotebookThumbnailRenderer())
    {
    }

    /// <summary>Hosts and tests may supply their own renderer.</summary>
    public NotebookPreviewPlugin(NotebookPluginOptions options, INotebookThumbnailRenderer renderer)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        this.renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
    }

    public int GatheringPriority => PreviewPriority;
    public bool IsOptIn => false;
    public async Task<MetadataGatheringResult> GatherAsync(MetadataTarget target,
        IDictionary<string, object> properties, MetadataGatheringInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsSupported(input))
            return MetadataGatheringResult.Skip(SourceId);

        byte[] bytes;
        try
        {
            bytes = await NotebookSourceReader
                .ReadAsync(input, properties, options.MaxSourceBytes, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (NotebookSourceTooLargeException)
        {
            input.Progress?.Report(new MediaProgress(1));
            return MetadataGatheringResult.Skip(SourceId);
        }

        if (bytes.Length == 0)
        {
            input.Progress?.Report(new MediaProgress(1));
            return MetadataGatheringResult.Skip(SourceId);
        }

        input.Progress?.Report(new MediaProgress(0.4));
        var facts = NotebookDocumentReader.Read(bytes, options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (!facts.Valid || facts.PreviewLines.Count == 0 || !renderer.IsAvailable)
        {
            input.Progress?.Report(new MediaProgress(1));
            return MetadataGatheringResult.Skip(SourceId);
        }

        var lines = BuildLines(input.FileName, facts, options);
        if (lines.Count == 0)
        {
            input.Progress?.Report(new MediaProgress(1));
            return MetadataGatheringResult.Skip(SourceId);
        }

        input.Progress?.Report(new MediaProgress(0.8));
        var png = await renderer.RenderAsync(lines, options.MaxThumbnailDimension, cancellationToken)
            .ConfigureAwait(false);
        input.Progress?.Report(new MediaProgress(1));

        if (png is null || png.Length == 0)
            return MetadataGatheringResult.Skip(SourceId);

        properties[KnownPropertyKeys.Thumbnail] = png;
        return MetadataGatheringResult.Success(SourceId);
    }

    /// <summary>Builds the bounded page lines from the file name and the already-collected facts.</summary>
    internal static IReadOnlyList<NotebookPreviewLine> BuildLines(
        string? fileName, NotebookFacts facts, NotebookPluginOptions options)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(options);

        if (facts.PreviewLines.Count == 0)
            return [];

        var lines = new List<NotebookPreviewLine>();
        var used = 0;

        void Add(string text, bool isHeading)
        {
            if (string.IsNullOrEmpty(text))
                return;

            var remaining = options.MaxRenderedCharacters - used;
            if (remaining <= 0)
                return;

            if (text.Length > remaining)
                text = text[..remaining];
            if (text.Length == 0)
                return;

            lines.Add(new NotebookPreviewLine(text, isHeading));
            used += text.Length;
        }

        var name = string.IsNullOrWhiteSpace(fileName)
            ? "Notebook"
            : Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(name))
            name = "Notebook";

        Add(name + " \u2014 ipynb", true);
        Add(string.IsNullOrWhiteSpace(facts.NbFormatVersion)
            ? "Format: ipynb"
            : "Format: ipynb " + facts.NbFormatVersion, false);
        if (!string.IsNullOrWhiteSpace(facts.Language))
            Add("Language: " + facts.Language, false);

        foreach (var line in facts.PreviewLines)
        {
            if (used >= options.MaxRenderedCharacters)
                break;

            Add(line.Text, line.IsHeading);
        }

        return lines;
    }
}
