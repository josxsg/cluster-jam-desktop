namespace ClusterJAM.Desktop.Business.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, Guid? NextCursor);

public sealed record VersionedHistory<T>(IReadOnlyList<T> Items, int? NextAfterVersion);
