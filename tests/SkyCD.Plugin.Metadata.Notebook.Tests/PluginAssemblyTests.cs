using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Attributes;
using Xunit;

namespace SkyCD.Plugin.Metadata.Notebook.Tests;

public sealed class PluginAssemblyTests
{
    [Fact]
    public void AssemblyExposesPluginCapabilities()
    {
        var capability = typeof(NotebookMetadataPlugin);
        Assert.True(typeof(IMetadataGatherer).IsAssignableFrom(capability));
        Assert.IsAssignableFrom<IMetadataGatherer>(new NotebookPreviewPlugin());
        Assert.Contains(capability.Assembly.GetCustomAttributesData(),
            attribute => attribute.AttributeType == typeof(PluginIdAttribute));
    }
}
