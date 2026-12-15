using SkyCD.SDK.Services;
using SkyCD.SDK.Localization;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Metadata.Notebook.Models;
using SkyCD.Plugin.Metadata.Notebook.Parsing;
using SkyCD.SDK.Capabilities.Media;

namespace SkyCD.Plugin.Metadata.Notebook;

/// <summary>
/// Publishes the format version, kernel language, cell counts and leading cell titles of a Jupyter
/// notebook. Invalid input is <c>Valid = false</c> with an error code and position.
/// </summary>
/// <remarks>
/// The notebook is read through the bounded OfficeIMO reader from the caller's bytes: no kernel runs,
/// stored output payloads are not decoded, and widgets and remote resources are never loaded. Facts the
/// reader does not expose are omitted rather than guessed.
/// </remarks>
public sealed class NotebookMetadataPlugin : IMetadataGatherer
{
    public string SourceId => NotebookSchema.MetadataSchemaId;
    public string DisplayName => "Notebook Metadata";
    public bool IsSupported(MetadataGatheringInput input) =>
        input.MatchesFile(Extensions, ContentTypes);

    Task<MetadataGatheringResult> IMetadataGatherer.GatherAsync(MetadataTarget target,
        IDictionary<string, object> properties, CancellationToken cancellationToken) =>
        Task.FromResult(MetadataGatheringResult.Skip(SourceId));

    private const string IpynbFormat = "ipynb";

    private readonly NotebookPluginOptions options;

    public NotebookMetadataPlugin(ITranslationService registry, NotebookPluginOptions? options = null)
    {
        this.options = options ?? NotebookPluginOptions.Default;
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterCatalog(new EmbeddedTranslationCatalog(typeof(NotebookMetadataPlugin).Assembly,
            "SkyCD.Plugin.Metadata.Notebook.Translations."));
    }

    private static IReadOnlyList<string> Extensions => NotebookSchema.Extensions;
    private static IReadOnlyList<string> ContentTypes => NotebookSchema.ContentTypes;
    public int GatheringPriority => 0;
    public bool IsOptIn => false;

    public async Task<MetadataGatheringResult> GatherAsync(MetadataTarget target,
        IDictionary<string, object> properties, MetadataGatheringInput input, CancellationToken cancellationToken)
    {
        if (!IsSupported(input))
            return MetadataGatheringResult.Skip(SourceId);

        var bytes = await NotebookSourceReader
            .ReadAsync(input, properties, options.MaxSourceBytes, cancellationToken)
            .ConfigureAwait(false);
        input.Progress?.Report(new MediaProgress(0.4));

        var facts = NotebookDocumentReader.Read(bytes, options, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        input.Progress?.Report(new MediaProgress(1));
        WriteProperties(properties, facts);
        return MetadataGatheringResult.Success(SourceId);
    }

    private void WriteProperties(IDictionary<string, object> properties, NotebookFacts facts)
    {
        properties[NotebookSchema.NotebookFormat] = IpynbFormat;
        properties[NotebookSchema.Valid] = facts.Valid;
        properties[NotebookSchema.ByteLength] = facts.ByteLength;

        if (!facts.Valid)
        {
            AddText(properties, NotebookSchema.ErrorCode, facts.ErrorCode);
            AddInteger(properties, NotebookSchema.ErrorLine, facts.ErrorLine);
            AddInteger(properties, NotebookSchema.ErrorColumn, facts.ErrorColumn);
            return;
        }

        AddText(properties, NotebookSchema.NbFormatVersion, facts.NbFormatVersion);
        AddText(properties, NotebookSchema.Language, facts.Language);
        AddInteger(properties, NotebookSchema.CellCount, facts.CellCount);
        AddInteger(properties, NotebookSchema.IncludedCellCount, facts.IncludedCellCount);
        AddText(properties, NotebookSchema.CellTitles, Join(facts.CellTitles));
    }

    private void AddText(IDictionary<string, object> properties, string key, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var value = text.Trim();
        if (value.Length > options.MaxMetadataValueCharacters)
        {
            value = value[..options.MaxMetadataValueCharacters];
        }

        properties[key] = value;
    }

    private static void AddInteger(IDictionary<string, object> properties, string key, int? number)
    {
        if (number is { } value)
        {
            properties[key] = value;
        }
    }

    private static string? Join(IReadOnlyList<string> titles) =>
        titles.Count == 0 ? null : string.Join(", ", titles);
}
