# Jupyter Notebook Metadata for SkyCD

See the notebook format version, kernel language, cell counts and leading cell titles.

## Install and use

Open **Options → Plugins → Browse** in SkyCD 3. Search for **Jupyter Notebook Metadata**, install it, and restart SkyCD. Scan or rescan the media you want the plugin to inspect.

## Supported formats

- [Jupyter Notebook (`.ipynb`)](https://nbformat.readthedocs.io/en/latest/format_description.html)

## Run the tests

With the .NET 10 SDK and read access to the SkyCD GitHub Packages NuGet source, run:

    dotnet test tests/SkyCD.Plugin.Metadata.Notebook.Tests/SkyCD.Plugin.Metadata.Notebook.Tests.csproj -c Release

## License

[MIT](LICENSE). The [original SkyCD notice](NOTICE-SkyCD-BSD-2-Clause.txt) applies to code extracted from SkyCD. Bundled dependencies retain their own licenses.
