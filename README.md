[![License](https://img.shields.io/github/license/SkyCD/SkyCD.Plugin.Metadata.Notebook?style=flat-square)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/SkyCD/SkyCD.Plugin.Metadata.Notebook?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Notebook/releases)
[![Build status](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.Plugin.Metadata.Notebook/nuget.yml?branch=main&style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Notebook/actions/workflows/nuget.yml?branch=main)
[![Downloads](https://img.shields.io/github/downloads/SkyCD/SkyCD.Plugin.Metadata.Notebook/total?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Notebook/releases)
[![SkyCD v3.0+](https://img.shields.io/badge/SkyCD-v3.0%2B-blue?style=flat-square)](https://github.com/SkyCD/SkyCD/releases)

# Jupyter Notebook Metadata

A [Jupyter](https://jupyter.org) notebook is a single document that holds runnable code, the
results it produced and written notes side by side. Analysts and teachers use them to keep the
steps of an investigation together. Such files end in `.ipynb`. This plugin reads those files
during a SkyCD scan and records the notebook format version, the language the notebook runs in,
how many cells it holds and the headings of its note cells. The values land on the file entry and
are visible in the Properties pane (**Alt+Enter**). The plugin only reads: it never runs the code
in a notebook and never changes the file.

## What this plugin supports

The plugin recognizes `.ipynb` files, including files served as `application/x-ipynb+json`.

| Property | What you see |
| --- | --- |
| `NotebookFormat` | The text `ipynb`. Recorded for every file the plugin inspects. |
| `Valid` | `true` when the notebook was read, `false` when it was refused. |
| `ByteLength` | The size of the file that was read, in bytes. |
| `NbFormatVersion` | The notebook format version, for example `4.5`. Missing when the file names no version. |
| `Language` | The language the notebook runs in, for example `python` or `julia`. Taken from the notebook's kernel setting, or from its language information when no kernel is named. Missing when neither is present. |
| `CellCount` | How many cells the notebook holds, including empty ones. |
| `IncludedCellCount` | How many cells the reader inspected. Empty cells raise the total but are not inspected. |
| `CellTitles` | The first heading of each note cell, joined with commas, for example `Revenue check, Quarterly numbers`. Headings inside a code block are not picked up. Note cells without a heading contribute nothing. |

Text values are cut at 2,048 characters. Up to 8 cell titles are published, each up to 200
characters.

### Refused files

When a file cannot be read, `Valid` is `false` and an `ErrorCode` explains the outcome. The
refused file carries no format, language, cell or title values.

| `ErrorCode` | Meaning |
| --- | --- |
| `invalid-json` | The file is not well formed JSON. `ErrorLine` and `ErrorColumn` give the 1-based position of the problem. |
| `not-a-notebook` | The file is JSON but holds no cells. |
| `legacy-nbformat-unsupported` | The file uses notebook format version 3, which keeps its cells in a `worksheets` list instead of a cells list. |
| `empty` | The file holds no bytes. `ByteLength` is 0. |

## Limits

- Files above 16 MiB are refused before any byte is read, and SkyCD reports "The notebook exceeds
  the supported size limit."
- By default the reader inspects at most 10,000 cells and at most 1,000,000 characters of one
  cell. These are defaults in the plugin source (`NotebookPluginOptions`), not settings you can
  reach in a dialog.
- The code in a notebook is never executed, stored outputs are never decoded, and no kernel,
  widget or remote resource is contacted.
- The plugin adds properties only. It does not export, convert or save anything back to the file.
- Valid notebooks also get a bounded structure-page thumbnail showing the notebook name, format
  and language, followed by the leading note and code cell headings or short excerpts. The page
  is drawn from the bounded reader output only: code is never executed, stored outputs are never
  decoded or shown, and empty or text-less notebooks get no thumbnail. A host without a rasterizer
  simply omits the image, and the properties above are unaffected. The page width is 768 pixels by
  default and the drawn content is capped at 6,000 characters, 64 cells and 240 characters per
  heading or excerpt.

## Installation

### From the SkyCD marketplace (recommended)

1. Open SkyCD and go to **Options → Plugins**.
2. Search for "Jupyter Notebook Metadata" in the marketplace and choose **Install**.
3. SkyCD activates the plugin; restart is not required.

### Manual installation

1. Download the latest `SkyCD.Plugin.Metadata.Notebook.<version>.nupkg` from the
   [releases page](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Notebook/releases).
2. Extract it and copy the contents of `lib/net10.0` into a new folder under your SkyCD plugin
   folder (set under **Options → Plugins → Plugin folder**). That folder holds the plugin
   assembly together with the reader libraries it needs.
3. In **Options → Plugins**, rescan the plugin folder if SkyCD does not pick the plugin up.

## Seeing the values

Scan or rescan the folder that holds your `.ipynb` files. Select a notebook file and press
**Alt+Enter**: the Properties pane lists the values above. Recognized notebook entries show the
rendered first page as their thumbnail.

## Contributing

- Report bugs and request features through [GitHub Issues](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Notebook/issues).
- To fix a bug or add a feature, fork the repository and open a pull request against `main`.
- Development setup: the current .NET SDK; check out
  [SkyCD](https://github.com/SkyCD/SkyCD) at `main` under `.host/SkyCD` (or point the MSBuild
  property `SkyCDHostRoot` at that checkout); restore requires access to the SkyCD GitHub
  Packages feed.
- The repository holds two projects and no solution file, so build and test each project:
  - `dotnet build src/SkyCD.Plugin.Metadata.Notebook/SkyCD.Plugin.Metadata.Notebook.csproj -c Release`
  - `dotnet test tests/SkyCD.Plugin.Metadata.Notebook.Tests/SkyCD.Plugin.Metadata.Notebook.Tests.csproj -c Release`
  - `dotnet format src/SkyCD.Plugin.Metadata.Notebook/SkyCD.Plugin.Metadata.Notebook.csproj --verify-no-changes`
- The tests write their notebooks in memory, so there are no sample files to fetch.

## License

[MIT](LICENSE). Bundled dependencies retain their own licenses.