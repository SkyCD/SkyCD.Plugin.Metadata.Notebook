using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading;
using OfficeIMO.Reader;
using OfficeIMO.Reader.Notebook;
using SkyCD.Plugin.Metadata.Notebook.Models;

namespace SkyCD.Plugin.Metadata.Notebook.Parsing;

/// <summary>
/// Reads a notebook through the bounded OfficeIMO reader and collects the facts the reader exposes:
/// notebook format version, kernel language, cell counts and the first Markdown heading of each leading
/// Markdown cell.
/// </summary>
internal static class NotebookDocumentReader
{
    private const string InvalidJsonCode = "invalid-json";
    private const string NotANotebookCode = "not-a-notebook";
    private const string LegacyNbFormatCode = "legacy-nbformat-unsupported";
    private const string EmptyCode = "empty";

    private const string NbFormatMetadataId = "notebook-nbformat";
    private const string NbFormatMinorMetadataId = "notebook-nbformat-minor";
    private const string LanguageMetadataId = "notebook-language";
    private const string CellCountMetadataId = "notebook-cell-count";
    private const string IncludedCellCountMetadataId = "notebook-included-cell-count";

    private const string MarkdownCellKind = "notebook-markdown-cell";
    private const string CodeCellKind = "notebook-code-cell";
    private const string NotebookSourceName = "notebook.ipynb";

    public static NotebookFacts Read(byte[] bytes, NotebookPluginOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        if (bytes.Length == 0)
        {
            return Invalid(EmptyCode, null, null, byteLength: 0);
        }

        OfficeDocumentReadResult? document;
        try
        {
            document = ReadDocument(bytes, options, cancellationToken);
        }
        catch (JsonException exception)
        {
            return Invalid(
                InvalidJsonCode,
                ToPosition(exception.LineNumber),
                ToPosition(exception.BytePositionInLine),
                bytes.Length);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (document is null)
        {
            return Invalid(
                ContainsLegacyWorksheets(bytes) ? LegacyNbFormatCode : NotANotebookCode,
                null,
                null,
                bytes.Length);
        }

        return new NotebookFacts
        {
            Valid = true,
            ByteLength = bytes.Length,
            NbFormatVersion = ReadFormatVersion(document),
            Language = ReadText(document, LanguageMetadataId),
            CellCount = ReadInteger(document, CellCountMetadataId),
            IncludedCellCount = ReadInteger(document, IncludedCellCountMetadataId),
            CellTitles = ReadCellTitles(document, options, cancellationToken),
            PreviewLines = ReadPreviewLines(document, options, cancellationToken)
        };
    }

    /// <summary>Returns the parsed document, or <c>null</c> when the reader rejects the structure.</summary>
    private static OfficeDocumentReadResult? ReadDocument(
        byte[] bytes,
        NotebookPluginOptions options,
        CancellationToken cancellationToken)
    {
        var reader = new OfficeDocumentReaderBuilder()
            .AddNotebookHandler(new ReaderNotebookOptions
            {
                IncludeCodeCells = true,
                IncludeOutputs = false,
                MaxCells = options.MaxCells,
                MaxCellCharacters = options.MaxCellCharacters
            })
            .Build();

        try
        {
            return reader.ReadDocument(
                bytes,
                NotebookSourceName,
                new ReaderOptions
                {
                    ComputeHashes = false,
                    MaxInputBytes = options.MaxSourceBytes
                },
                cancellationToken);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string? ReadFormatVersion(OfficeDocumentReadResult document)
    {
        var major = ReadInteger(document, NbFormatMetadataId);
        if (major is not { } version)
        {
            return null;
        }

        var minor = ReadInteger(document, NbFormatMinorMetadataId);
        return minor is { } minorVersion
            ? version.ToString(CultureInfo.InvariantCulture) + "." + minorVersion.ToString(CultureInfo.InvariantCulture)
            : version.ToString(CultureInfo.InvariantCulture);
    }

    private static IReadOnlyList<string> ReadCellTitles(
        OfficeDocumentReadResult document,
        NotebookPluginOptions options,
        CancellationToken cancellationToken)
    {
        var titles = new List<string>(options.MaxCellTitles);
        var seenCells = new HashSet<int>();
        foreach (var chunk in document.Chunks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var location = chunk.Location;
            if (location is null ||
                !string.Equals(location.SourceBlockKind, MarkdownCellKind, StringComparison.Ordinal) ||
                location.SourceBlockIndex is not { } cellIndex ||
                !seenCells.Add(cellIndex))
            {
                continue;
            }

            var title = ReadHeading(chunk.Text);
            if (title is null)
            {
                continue;
            }

            titles.Add(title.Length > options.MaxTitleCharacters ? title[..options.MaxTitleCharacters] : title);
            if (titles.Count >= options.MaxCellTitles)
            {
                break;
            }
        }

        return titles;
    }

    /// <summary>Returns the first ATX heading of a Markdown cell, ignoring fenced code.</summary>
    private static string? ReadHeading(string source) =>
        TryReadHeading(source, out var title, out _) ? title : null;

    private static bool TryReadHeading(string source, out string title, out int headingLineIndex)
    {
        title = string.Empty;
        headingLineIndex = -1;
        var inFence = false;
        var lines = source.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r').Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            var hashes = 0;
            while (hashes < line.Length && line[hashes] == '#')
            {
                hashes++;
            }

            if (hashes is >= 1 and <= 6 && (hashes == line.Length || line[hashes] == ' '))
            {
                var heading = line[hashes..].Trim();
                if (heading.Length == 0)
                {
                    return false;
                }

                title = heading;
                headingLineIndex = index;
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<NotebookPreviewLine> ReadPreviewLines(
        OfficeDocumentReadResult document,
        NotebookPluginOptions options,
        CancellationToken cancellationToken)
    {
        var lines = new List<NotebookPreviewLine>();
        var seenCells = new HashSet<int>();
        var renderedCells = 0;
        foreach (var chunk in document.Chunks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var location = chunk.Location;
            if (location is null ||
                location.SourceBlockIndex is not { } cellIndex ||
                !seenCells.Add(cellIndex))
            {
                continue;
            }

            var isMarkdown = string.Equals(location.SourceBlockKind, MarkdownCellKind, StringComparison.Ordinal);
            var isCode = string.Equals(location.SourceBlockKind, CodeCellKind, StringComparison.Ordinal);
            if (!isMarkdown && !isCode)
            {
                continue;
            }

            var text = chunk.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (renderedCells >= options.MaxRenderedCells)
            {
                break;
            }

            renderedCells++;
            if (isMarkdown)
            {
                if (TryReadHeading(text, out var title, out var headingLine))
                {
                    var clippedTitle = Clip(title, options.MaxTitleCharacters);
                    if (clippedTitle.Length > 0)
                    {
                        lines.Add(new NotebookPreviewLine(clippedTitle, true));
                    }

                    var excerpt = BuildExcerpt(StripLine(text, headingLine), options.MaxExcerptCharacters);
                    if (excerpt.Length > 0)
                    {
                        lines.Add(new NotebookPreviewLine(excerpt, false));
                    }

                    continue;
                }
            }

            var body = BuildExcerpt(text, options.MaxExcerptCharacters);
            if (body.Length == 0)
            {
                continue;
            }

            lines.Add(isCode
                ? new NotebookPreviewLine("Code: " + body, false)
                : new NotebookPreviewLine(body, false));
        }

        return lines;
    }

    private static string BuildExcerpt(string text, int maxCharacters)
    {
        if (maxCharacters <= 0 || string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(text.Length, maxCharacters));
        var pendingSpace = false;
        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                if (builder.Length >= maxCharacters)
                {
                    break;
                }

                builder.Append(' ');
                pendingSpace = false;
            }

            if (builder.Length >= maxCharacters)
            {
                break;
            }

            builder.Append(character);
        }

        return builder.ToString().Trim();
    }

    private static string StripLine(string source, int lineIndex)
    {
        var lines = source.Split('\n');
        if (lineIndex < 0 || lineIndex >= lines.Length)
        {
            return source;
        }

        var builder = new StringBuilder(source.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            if (index == lineIndex)
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            builder.Append(lines[index]);
        }

        return builder.ToString();
    }

    private static string Clip(string text, int maxCharacters) =>
        text.Length > maxCharacters ? text[..maxCharacters] : text;

    private static string? ReadText(OfficeDocumentReadResult document, string id)
    {
        foreach (var entry in document.Metadata)
        {
            if (string.Equals(entry.Id, id, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(entry.Value))
            {
                return entry.Value;
            }
        }

        return null;
    }

    private static int? ReadInteger(OfficeDocumentReadResult document, string id)
    {
        var text = ReadText(document, id);
        return text is not null && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static bool ContainsLegacyWorksheets(byte[] bytes)
    {
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 128 });
            return json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("worksheets", out var worksheets) &&
                worksheets.ValueKind == JsonValueKind.Array;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static int? ToPosition(long? zeroBasedPosition) =>
        zeroBasedPosition is { } value ? checked((int)value + 1) : null;

    private static NotebookFacts Invalid(string code, int? line, int? column, long byteLength) =>
        new()
        {
            Valid = false,
            ByteLength = byteLength,
            ErrorCode = code,
            ErrorLine = line,
            ErrorColumn = column
        };
}
