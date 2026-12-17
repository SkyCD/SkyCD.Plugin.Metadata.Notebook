using System;

namespace SkyCD.Plugin.Metadata.Notebook.Models;

/// <summary>Bounds the notebook plugin applies on top of the host's own limits.</summary>
public sealed record NotebookPluginOptions
{
    public NotebookPluginOptions(
        long maxSourceBytes = 16 * 1024 * 1024,
        int maxCells = 10_000,
        int maxCellCharacters = 1_000_000,
        int maxMetadataValueCharacters = 2048,
        int maxCellTitles = 8,
        int maxTitleCharacters = 200,
        int maxThumbnailDimension = 768,
        int maxRenderedCharacters = 6000,
        int maxRenderedCells = 64,
        int maxExcerptCharacters = 240)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSourceBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCells, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxCells, 100_000);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCellCharacters, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxCellCharacters, 16_000_000);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxMetadataValueCharacters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCellTitles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTitleCharacters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxThumbnailDimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRenderedCharacters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRenderedCells);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExcerptCharacters);

        MaxSourceBytes = maxSourceBytes;
        MaxCells = maxCells;
        MaxCellCharacters = maxCellCharacters;
        MaxMetadataValueCharacters = maxMetadataValueCharacters;
        MaxCellTitles = maxCellTitles;
        MaxTitleCharacters = maxTitleCharacters;
        MaxThumbnailDimension = maxThumbnailDimension;
        MaxRenderedCharacters = maxRenderedCharacters;
        MaxRenderedCells = maxRenderedCells;
        MaxExcerptCharacters = maxExcerptCharacters;
    }

    /// <summary>Sources larger than this are rejected before any byte is read.</summary>
    public long MaxSourceBytes { get; }

    /// <summary>Cells inspected before the reader stops, matching the reader's own cell budget.</summary>
    public int MaxCells { get; }

    /// <summary>Source characters retained per cell before the reader truncates it.</summary>
    public int MaxCellCharacters { get; }

    /// <summary>Upper bound applied to each published text value.</summary>
    public int MaxMetadataValueCharacters { get; }

    /// <summary>Upper bound of the cell titles published as one list.</summary>
    public int MaxCellTitles { get; }

    /// <summary>Upper bound of a single published cell title.</summary>
    public int MaxTitleCharacters { get; }

    /// <summary>Page width in pixels of the rendered preview thumbnail.</summary>
    public int MaxThumbnailDimension { get; }

    /// <summary>Upper bound of the characters drawn on the rendered page.</summary>
    public int MaxRenderedCharacters { get; }

    /// <summary>Upper bound of the leading cells drawn on the rendered page.</summary>
    public int MaxRenderedCells { get; }

    /// <summary>Upper bound of a single cell heading or excerpt drawn on the rendered page.</summary>
    public int MaxExcerptCharacters { get; }

    public static NotebookPluginOptions Default { get; } = new();
}
