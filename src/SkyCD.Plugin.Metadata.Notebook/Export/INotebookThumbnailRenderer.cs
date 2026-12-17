using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Metadata.Notebook.Models;

namespace SkyCD.Plugin.Metadata.Notebook.Export;

/// <summary>Renders the bounded leading content of a notebook to an encoded PNG thumbnail.</summary>
public interface INotebookThumbnailRenderer
{
    /// <summary>False when the host has no usable rasterizer, so no page image can be produced.</summary>
    bool IsAvailable { get; }

    /// <summary>Returns encoded PNG bytes, or null when no image can be produced.</summary>
    Task<byte[]?> RenderAsync(
        IReadOnlyList<NotebookPreviewLine> lines,
        int maxDimension,
        CancellationToken cancellationToken);
}
