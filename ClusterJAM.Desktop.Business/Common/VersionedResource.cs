namespace ClusterJAM.Desktop.Business.Common;

public sealed record VersionedResource<T>(T Value, string ETag);
