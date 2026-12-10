using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClusterJAM.Desktop.App;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.ViewModels.Dashboard;
using ClusterJAM.Desktop.App.ViewModels.Reports;
using ClusterJAM.Desktop.App.Views.Dashboard;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Reports;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class DashboardWorkspaceTests(WpfUiFixture wpf)
{
    [Fact]
    public Task LoadsOnlyFinancialAndOrdersKeepsExactLabelsAndRefreshesExplicitly() => wpf.RunAsync(async () =>
    {
        var fake = new FakeReportsClient();
        using var vm = Workspace(fake);
        Assert.False(vm.QueryCommand.CanExecute(null));
        await vm.OnActivatedAsync();
        Assert.Equal(new DateTime(2026, 11, 10), vm.FromDate);
        Assert.Equal(new DateTime(2026, 12, 9), vm.ToDate);
        Assert.Collection(fake.Requests,
            request => Assert.Equal("financial", request.Name),
            request => Assert.Equal("orders", request.Name));
        Assert.Equal(fake.Requests[0].Interval, fake.Requests[1].Interval);
        Assert.Equal("$123.45 MXN", vm.Payments);
        Assert.Equal("$200.00 MXN", vm.Refunds);
        Assert.Equal("-$76.55 MXN", vm.Net);
        Assert.Equal("6", vm.TotalOrders);
        Assert.Equal(30, vm.DailyChart!.Points.Count);
        Assert.Equal(30, vm.DailyRows.Count);
        Assert.Equal(6, vm.StatusRows.Count);
        Assert.Contains("2026-12-09 14:15:00", vm.FinancialStamp);
        Assert.Contains("$200.00 MXN", vm.Scale);
        await vm.OnActivatedAsync();
        Assert.Equal(2, fake.Requests.Count);
        await vm.QueryCommand.ExecuteAsync();
        Assert.Equal(4, fake.Requests.Count);
        Assert.False(vm.IsBusy);
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task FailedPanelsAreNotZeroAndRecoverIndependently(bool finance, bool orders) => wpf.RunAsync(async () =>
    {
        var fake = new FakeReportsClient();
        if (finance)
        {
            fake.FinancialHandler = (_, _) => throw new ApiException("HTTP_503", 503);
        }
        if (orders)
        {
            fake.OrdersHandler = (_, _) => throw new ApiException("HTTP_503", 503);
        }
        using var vm = Workspace(fake);
        await vm.OnActivatedAsync();
        Assert.Equal(finance, vm.DailyChart is null);
        Assert.Equal(orders, vm.StatusRows.Count == 0);
        Assert.Equal(finance, vm.Payments.Length == 0);
        Assert.Equal(orders, vm.TotalOrders.Length == 0);
        Assert.Equal(finance, vm.Financial.ErrorMessage.Length > 0);
        Assert.Equal(orders, vm.Orders.ErrorMessage.Length > 0);
        Assert.Empty(vm.FinancialEmpty);
        Assert.Empty(vm.OrdersEmpty);
        fake.FinancialHandler = null;
        fake.OrdersHandler = null;
        await vm.QueryCommand.ExecuteAsync();
        Assert.NotNull(vm.DailyChart);
        Assert.Equal(6, vm.StatusRows.Count);
        Assert.Empty(vm.Financial.ErrorMessage);
        Assert.Empty(vm.Orders.ErrorMessage);
    });

    [Theory]
    [InlineData("from")]
    [InlineData("to")]
    [InlineData("reversed")]
    [InlineData("long")]
    public Task ChangingToInvalidDatesClearsChartsBeforeAnyNewRead(string scenario) => wpf.RunAsync(async () =>
    {
        var fake = new FakeReportsClient();
        using var vm = Workspace(fake);
        await vm.OnActivatedAsync();
        fake.Requests.Clear();
        switch (scenario)
        {
            case "from":
                vm.FromDate = null;
                break;
            case "to":
                vm.ToDate = null;
                break;
            case "reversed":
                vm.FromDate = vm.ToDate!.Value.AddDays(1);
                break;
            default:
                vm.FromDate = new DateTime(2020, 1, 1);
                break;
        }
        Assert.Null(vm.DailyChart);
        Assert.Empty(vm.StatusRows);
        Assert.Empty(vm.Payments);
        Assert.Empty(vm.FinancialStamp);
        Assert.Empty(vm.OrdersStamp);
        await vm.QueryCommand.ExecuteAsync();
        Assert.Empty(fake.Requests);
        Assert.NotEmpty(vm.ValidationMessage);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task OldRequestsCannotRepopulateAfterDateChangeOrNewSession(bool logout, bool failLate) =>
        wpf.RunAsync(async () =>
    {
        var finance = new TaskCompletionSource<FinancialReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var orders = new TaskCompletionSource<OrderCountsReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tokens = new List<CancellationToken>();
        var fake = new FakeReportsClient
        {
            FinancialHandler = (_, token) => { tokens.Add(token); return finance.Task; },
            OrdersHandler = (_, token) => { tokens.Add(token); return orders.Task; }
        };
        using var vm = Workspace(fake);
        var old = vm.OnActivatedAsync();
        var interval = fake.Requests[0].Interval;
        Assert.True(vm.IsBusy);
        Assert.False(vm.QueryCommand.CanExecute(null));
        if (logout)
        {
            vm.OnSessionEnded();
            Assert.Null(vm.FromDate);
            Assert.False(vm.QueryCommand.CanExecute(null));
        }
        else
        {
            vm.FromDate = vm.ToDate;
        }
        Assert.Equal(2, tokens.Count);
        Assert.All(tokens, token => Assert.True(token.IsCancellationRequested));
        Assert.Null(vm.DailyChart);
        Assert.Empty(vm.StatusRows);
        fake.FinancialHandler = null;
        fake.OrdersHandler = null;
        if (logout)
        {
            await vm.OnActivatedAsync();
        }
        else
        {
            await vm.QueryCommand.ExecuteAsync();
        }
        var expectedChart = vm.DailyChart;
        if (failLate)
        {
            finance.SetException(new ApiException("HTTP_503", 503));
            orders.SetException(new ApiException("HTTP_503", 503));
        }
        else
        {
            finance.SetResult(FakeReportsClient.Financial(interval));
            orders.SetResult(FakeReportsClient.Orders(interval));
        }
        await old;
        Assert.Same(expectedChart, vm.DailyChart);
        Assert.Equal(logout ? 30 : 1, vm.DailyRows.Count);
        Assert.Empty(vm.Financial.ErrorMessage);
        Assert.Empty(vm.Orders.ErrorMessage);
        Assert.False(vm.IsBusy);
    });

    [Fact]
    public Task LogoutDuringFirstRequestCancelsTheSecondAndDisposeIsIdempotent() => wpf.RunAsync(async () =>
    {
        DashboardWorkspaceViewModel? vm = null;
        var fake = new FakeReportsClient
        {
            FinancialHandler = (interval, _) =>
            {
                vm!.OnSessionEnded();
                return Task.FromResult(FakeReportsClient.Financial(interval));
            }
        };
        using (vm = Workspace(fake))
        {
            await vm.OnActivatedAsync();
            Assert.Single(fake.Requests);
            Assert.Null(vm.DailyChart);
            Assert.Empty(vm.StatusRows);
            Assert.Empty(vm.ValidationMessage);
            Assert.False(vm.IsBusy);
            vm.Dispose();
            vm.Dispose();
            await vm.OnActivatedAsync();
            Assert.Single(fake.Requests);
        }
    });

    [Fact]
    public Task PendingReportsDoNotBlockCatalogOrOrdersNavigationAndHaveSeparateFilters() => wpf.RunAsync(async () =>
    {
        var release = new TaskCompletionSource<FinancialReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeReportsClient { FinancialHandler = (_, _) => release.Task };
        var auth = new AuthenticationService(new FakeAuthClient());
        await auth.LoginAsync("admin@example.com", "Password123!");
        var catalog = new TestWorkspace("Catálogo");
        var orders = new TestWorkspace("Pedidos");
        using var vm = Workspace(fake);
        using var reports = new ReportsWorkspaceViewModel(new ReportsService(new FakeReportsClient()));
        using var shell = new ShellViewModel(auth, catalog, orders, reportsWorkspace: reports, dashboardWorkspace: vm);
        var pending = vm.OnActivatedAsync();
        shell.SelectModuleCommand.Execute("Dashboard");
        Assert.Equal(AdminModule.Dashboard, shell.SelectedModule);
        Assert.Equal("Resumen", shell.ActiveSectionTitle);
        Assert.Equal("Active", shell.DashboardNavTag);
        shell.SelectModuleCommand.Execute("Orders");
        Assert.Same(orders, shell.ActiveWorkspace);
        Assert.Equal(1, orders.Activations);
        shell.SelectModuleCommand.Execute("Catalog");
        Assert.Same(catalog, shell.ActiveWorkspace);
        Assert.Equal(1, catalog.Activations);
        Assert.False(shell.IsBusy);
        Assert.True(shell.SelectModuleCommand.CanExecute(null));
        await reports.OnActivatedAsync();
        var reportDate = reports.FromDate;
        vm.FromDate = vm.ToDate;
        Assert.Equal(reportDate, reports.FromDate);
        Assert.NotNull(reports.Financial.Value);
        await shell.LogoutCommand.ExecuteAsync();
        release.SetResult(FakeReportsClient.Financial(fake.Requests[0].Interval));
        await pending;
        Assert.Null(vm.DailyChart);
        Assert.Empty(vm.StatusRows);
        Assert.True(shell.ShowAuthentication);
        Assert.Equal(1, catalog.Resets);
        Assert.Equal(1, orders.Resets);
    });

    [Fact]
    public Task MissingDashboardAndUnauthenticatedNavigationDoNotActivateIt() => wpf.RunAsync(async () =>
    {
        var auth = new AuthenticationService(new FakeAuthClient());
        using var shell = new ShellViewModel(auth);
        Assert.False(shell.HasDashboardModule);
        Assert.False(shell.SelectModuleCommand.CanExecute(null));
        await auth.LoginAsync("admin@example.com", "Password123!");
        shell.SelectModuleCommand.Execute("Dashboard");
        Assert.Equal(AdminModule.Catalog, shell.SelectedModule);
        Assert.Empty(shell.DashboardNavTag);
    });

    [Fact]
    public Task NativeChartRespondsToResizeAndClearedDataWithoutRetainingOldDrawing() => wpf.RunAsync(async () =>
    {
        var chart = new DailyPaymentsChart();
        chart.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/ClusterJAM.Desktop.App;component/Styles/Theme.xaml", UriKind.Relative)
        });
        var day = new DateOnly(2026, 12, 9);
        void Layout(double width)
        {
            chart.Measure(new Size(width, 200));
            chart.Arrange(new Rect(0, 0, width, 200));
            chart.UpdateLayout();
        }
        Layout(320);
        Assert.Null(VisualTreeHelper.GetDrawing(chart));
        chart.Points = [new DailyChartPoint(day.AddDays(-1), 0, 1), new DailyChartPoint(day, 1, 0)];
        Layout(320);
        await Dispatcher.Yield(DispatcherPriority.Background);
        var small = VisualTreeHelper.GetDrawing(chart)!.Bounds;
        Layout(640);
        await Dispatcher.Yield(DispatcherPriority.Background);
        var large = VisualTreeHelper.GetDrawing(chart)!.Bounds;
        Assert.True(large.Width > small.Width);
        Assert.InRange(large.Right, 0, 640);
        chart.Points = [];
        Layout(640);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Null(VisualTreeHelper.GetDrawing(chart));
    });

    [Theory]
    [InlineData("loaded", 1180, 780)]
    [InlineData("loaded", 820, 620)]
    [InlineData("empty", 820, 620)]
    [InlineData("partial", 820, 620)]
    [InlineData("loading", 820, 620)]
    [InlineData("single", 820, 620)]
    [InlineData("year", 820, 620)]
    [InlineData("huge", 820, 620)]
    public Task NativeChartsRenderWithAccessibleValuesAndClearOnLogout(string scenario, int width, int height) =>
        wpf.RunAsync(async () =>
    {
        using var errors = new BindingListener();
        var trace = PresentationTraceSources.DataBindingSource;
        var previous = trace.Switch.Level;
        trace.Switch.Level = SourceLevels.Error;
        trace.Listeners.Add(errors);
        var release = new TaskCompletionSource<FinancialReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = Fixture(scenario);
        if (scenario == "loading")
        {
            fake.FinancialHandler = (_, _) => release.Task;
        }
        var auth = new AuthenticationService(new FakeAuthClient());
        await auth.LoginAsync("admin@example.com", "Password123!");
        using var vm = Workspace(fake);
        using var shell = new ShellViewModel(auth, ordersWorkspace: new TestWorkspace("Pedidos"),
            printsWorkspace: new TestWorkspace("Estampados"),
            templatesWorkspace: new TestWorkspace("Plantillas y zonas"),
            reportsWorkspace: new TestWorkspace("Reportes"), dashboardWorkspace: vm);
        var pending = vm.OnActivatedAsync();
        var window = new MainWindow(shell);
        try
        {
            shell.SelectModuleCommand.Execute("Dashboard");
            if (scenario != "loading")
            {
                await pending;
            }
            if (scenario is "single" or "year")
            {
                vm.FromDate = scenario == "single" ? vm.ToDate : new DateTime(2024, 1, 1);
                if (scenario == "year")
                {
                    vm.ToDate = new DateTime(2024, 12, 31);
                }
                await vm.QueryCommand.ExecuteAsync();
                Assert.Equal(scenario == "single" ? 1 : 366, vm.DailyChart!.Points.Count);
            }
            if (scenario == "empty")
            {
                Assert.Equal("$0.00 MXN", vm.Payments);
                Assert.Contains("Sin movimientos", vm.FinancialEmpty);
                Assert.Contains("Sin pedidos", vm.OrdersEmpty);
                Assert.All(vm.StatusRows, row => Assert.Equal(0, row.Proportion));
            }
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Background);
            var view = Find<DashboardWorkspaceView>(content)!;
            Assert.NotNull(view);
            var picker = (DatePicker)view.FindName("FromPicker");
            Assert.True(KeyboardNavigation.GetIsTabStop(picker));
            var chart = (DailyPaymentsChart)view.FindName("DailyChart");
            Assert.Contains("Valores exactos", AutomationProperties.GetName(chart));
            Assert.NotNull(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(chart));
            if (scenario is not ("partial" or "loading"))
            {
                Assert.Equal(vm.DailyRows.Count, chart.Points!.Count);
                var expander = Find<Expander>(view)!;
                expander.IsExpanded = true;
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);
                content.UpdateLayout();
                var table = Find<DataGrid>(view)!;
                Assert.Equal(vm.DailyRows.Count, table.Items.Count);
                Assert.All(table.Columns, column => Assert.True(column.ActualWidth >= 80));
            }
            Save(content, $"Dashboard-{scenario}-{width}-top", width, height);
            var scroll = (ScrollViewer)view.FindName("DashboardScroll");
            scroll.ScrollToEnd();
            content.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Background);
            Save(content, $"Dashboard-{scenario}-{width}-bottom", width, height);
            Assert.Equal(0, scroll.ScrollableWidth);
            Assert.Equal(vm.StatusRows.Count, ((ItemsControl)view.FindName("StatusChart")).Items.Count);
            Assert.Empty(errors.Errors);
            await shell.LogoutCommand.ExecuteAsync();
            release.TrySetResult(FakeReportsClient.Financial(fake.Requests[0].Interval));
            await pending;
            await Dispatcher.Yield(DispatcherPriority.Background);
            Assert.Null(vm.DailyChart);
            Assert.Empty(vm.StatusRows);
            Assert.Empty(vm.Net);
            Assert.Empty(errors.Errors);
        }
        finally
        {
            vm.OnSessionEnded();
            release.TrySetResult(FakeReportsClient.Financial(fake.Requests[0].Interval));
            await pending;
            window.Close();
            trace.Listeners.Remove(errors);
            trace.Switch.Level = previous;
        }
    });

    private static DashboardWorkspaceViewModel Workspace(FakeReportsClient fake) =>
        new(new ReportsService(fake, new FixedReportTime(FakeReportsClient.Generated)));

    private static FakeReportsClient Fixture(string scenario) => new()
    {
        FinancialHandler = (interval, _) =>
        {
            if (scenario == "partial")
            {
                throw new ApiException("HTTP_503", 503);
            }
            var report = FakeReportsClient.Financial(interval, scenario == "empty");
            if (scenario is not ("empty" or "huge"))
            {
                var daily = report.Daily.Select((day, index) => day with
                {
                    Flow = new CashFlow((index % 7 + 1) * 1000, index % 5 == 0 ? 3500 : 0,
                        (index % 7 + 1) * 1000 - (index % 5 == 0 ? 3500 : 0), 1, index % 5 == 0 ? 1 : 0)
                }).ToArray();
                report = report with
                {
                    Daily = daily,
                    Totals = new CashFlow(
                        daily.Aggregate(BigInteger.Zero, (sum, day) => sum + day.Flow.ConfirmedPaymentsCents),
                        daily.Aggregate(BigInteger.Zero, (sum, day) => sum + day.Flow.CompletedRefundsCents),
                        daily.Aggregate(BigInteger.Zero, (sum, day) => sum + day.Flow.NetCashFlowCents),
                        daily.Length, daily.Sum(day => day.Flow.RefundCount))
                };
            }
            if (scenario == "huge")
            {
                var flow = new CashFlow(BigInteger.Pow(10, 100), BigInteger.Pow(10, 99), 0, 1, 1);
                report = report with
                {
                    Totals = flow,
                    Daily = report.Daily.Select(day => day with { Flow = flow }).ToArray()
                };
            }
            return Task.FromResult(report);
        },
        OrdersHandler = (interval, _) =>
        {
            var report = FakeReportsClient.Orders(interval, scenario == "empty");
            if (scenario != "empty")
            {
                long[] counts = [2, 5, 8, 3, 13, 1];
                report = report with
                {
                    TotalOrders = counts.Sum(),
                    ByStatus = report.ByStatus.Select((row, index) =>
                    row with
                    {
                        Count = counts[index]
                    }).ToArray()
                };
            }
            return Task.FromResult(report);
        }
    };

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T result)
        {
            return result;
        }
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            if (Find<T>(VisualTreeHelper.GetChild(parent, index)) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static void Save(FrameworkElement content, string name, int width, int height)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory("artifacts/screenshots");
        using var output = File.Create($"artifacts/screenshots/{name}.png");
        encoder.Save(output);
    }

    private sealed class TestWorkspace(string title) : IAdminWorkspace
    {
        public string SectionTitle => title;
        public int Activations
        {
            get; private set;
        }
        public int Resets
        {
            get; private set;
        }
        public Task OnActivatedAsync()
        {
            Activations++;
            return Task.CompletedTask;
        }
        public void OnSessionEnded() => Resets++;
    }

    private sealed class BindingListener : TraceListener
    {
        public List<string> Errors { get; } = [];
        public override void Write(string? message)
        {
            if (message is not null)
            {
                Errors.Add(message);
            }
        }
        public override void WriteLine(string? message) => Write(message);
    }
}
