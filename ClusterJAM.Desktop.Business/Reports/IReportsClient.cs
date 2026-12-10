namespace ClusterJAM.Desktop.Business.Reports;

public interface IReportsClient
{
    Task<FinancialReport> GetFinancialAsync(ReportInterval interval, CancellationToken cancellationToken = default);
    Task<OrderCountsReport> GetOrdersAsync(ReportInterval interval, CancellationToken cancellationToken = default);
    Task<GarmentRankingReport> GetGarmentsAsync(ReportInterval interval, int limit,
        CancellationToken cancellationToken = default);
}
