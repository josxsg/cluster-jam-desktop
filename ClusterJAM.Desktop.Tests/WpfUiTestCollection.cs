using Xunit;

namespace ClusterJAM.Desktop.Tests;

// WPF Application.LoadComponent shares a non-thread-safe PackagePart stream list across STA threads.
[CollectionDefinition("WpfUi", DisableParallelization = true)]
public sealed class WpfUiTestCollection
{
}
