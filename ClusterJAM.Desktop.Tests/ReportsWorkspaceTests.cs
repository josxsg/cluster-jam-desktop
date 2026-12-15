using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClusterJAM.Desktop.App;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.ViewModels.Reports;
using ClusterJAM.Desktop.App.Views.Reports;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Reports;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class ReportsWorkspaceTests(WpfUiFixture wpf)
{
    [Fact]
    public Task LoadsThreeReportsWithTheSameCalendarRangeAndExplicitRefresh() => wpf.RunAsync(async () =>
    {
        var fake = new FakeReportsClient();
        using var vm = Workspace(fake);
        Assert.False(vm.QueryCommand.CanExecute(null));
        await vm.OnActivatedAsync();
        Assert.Equal(3, fake.Requests.Count);
        Assert.All(fake.Requests, request => Assert.Equal(fake.Requests[0].Interval, request.Interval));
        Assert.Equal(10, fake.Requests[2].Limit);
        Assert.Equal(30, vm.DailyRows.Count);
        Assert.Equal(30, vm.DailyChart!.Points.Count);
        Assert.Contains("$200.00 MXN", vm.FinancialChartScale);
        Assert.Equal(6, vm.StatusRows.Count);
        Assert.Equal(6, vm.StatusChartRows.Count);
        Assert.Single(vm.GarmentRows);
        Assert.Contains("-$76.55", vm.FinancialSummary);
        Assert.Equal("-$76.55 MXN", vm.FinancialTotals!.Net);
        Assert.Equal("6", vm.OrdersTotal);
        Assert.Contains("Ciudad de México", vm.FinancialMetadata!.Generated);
        Assert.Contains("6", vm.OrdersSummary);
        Assert.NotEmpty(vm.FinancialStamp);
        Assert.NotEmpty(vm.OrdersStamp);
        Assert.NotEmpty(vm.GarmentsStamp);
        Assert.Empty(vm.ValidationMessage);
        await vm.OnActivatedAsync();
        Assert.Equal(3, fake.Requests.Count);
        await vm.QueryCommand.ExecuteAsync();
        Assert.Equal(6, fake.Requests.Count);
        Assert.False(vm.IsBusy);
    });

    [Fact]
    public Task PartialFailureLeavesOtherReportsAvailableAndCanRecover() => wpf.RunAsync(async () =>
    {
        var fake = new FakeReportsClient
        {
            FinancialHandler = (_, _) => throw new ApiException("HTTP_503", 503)
        };
        using var vm = Workspace(fake);
        await vm.OnActivatedAsync();
        Assert.Null(vm.Financial.Value);
        Assert.NotEmpty(vm.Financial.ErrorMessage);
        Assert.Empty(vm.FinancialSummary);
        Assert.NotNull(vm.Orders.Value);
        Assert.NotNull(vm.Garments.Value);
        fake.FinancialHandler = null;
        await vm.QueryCommand.ExecuteAsync();
        Assert.NotNull(vm.Financial.Value);
        Assert.Empty(vm.Financial.ErrorMessage);
    });

    [Theory]
    [InlineData("missingFrom")]
    [InlineData("missingTo")]
    [InlineData("reversed")]
    [InlineData("long")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("101")]
    public Task InvalidFiltersClearOldResultsAndDoNotCallTheServer(string scenario) => wpf.RunAsync(async () =>
    {
        var fake = new FakeReportsClient();
        using var vm = Workspace(fake);
        await vm.OnActivatedAsync();
        fake.Requests.Clear();
        if (scenario == "missingFrom")
        {
            vm.FromDate = null;
        }
        else if (scenario == "missingTo")
        {
            vm.ToDate = null;
        }
        else if (scenario is "reversed" or "long")
        {
            vm.FromDate = scenario == "long" ? new DateTime(2020, 1, 1) : vm.ToDate!.Value.AddDays(1);
        }
        else
        {
            vm.LimitText = scenario;
        }
        await vm.QueryCommand.ExecuteAsync();
        Assert.Empty(fake.Requests);
        Assert.NotEmpty(vm.ValidationMessage);
        if (scenario is "abc" or "0" or "101")
        {
            Assert.Equal("El límite de prendas debe ser un entero entre 1 y 100.", vm.ValidationMessage);
        }
        Assert.Empty(vm.DailyRows);
        Assert.Null(vm.DailyChart);
        Assert.Empty(vm.FinancialChartScale);
        Assert.Empty(vm.StatusRows);
        Assert.Empty(vm.StatusChartRows);
        Assert.Empty(vm.GarmentRows);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LateResponsesCannotReplaceNewerFiltersOrRestoreLoggedOutData(bool logout) => wpf.RunAsync(async () =>
    {
        var late = new TaskCompletionSource<FinancialReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeReportsClient { FinancialHandler = (_, _) => late.Task };
        using var vm = Workspace(fake);
        var old = vm.OnActivatedAsync();
        var firstInterval = fake.Requests[0].Interval;
        Assert.True(vm.IsBusy);
        Assert.True(vm.Financial.IsLoading);
        if (logout)
        {
            vm.OnSessionEnded();
        }
        else
        {
            vm.FromDate = vm.ToDate;
            fake.FinancialHandler = null;
            await vm.QueryCommand.ExecuteAsync();
            Assert.Single(vm.DailyRows);
        }
        late.SetResult(FakeReportsClient.Financial(firstInterval));
        await old;
        Assert.False(vm.IsBusy);
        if (logout)
        {
            Assert.Null(vm.Financial.Value);
            Assert.Null(vm.Orders.Value);
            Assert.Null(vm.Garments.Value);
            Assert.Null(vm.FromDate);
            Assert.Null(vm.ToDate);
            Assert.Empty(vm.ValidationMessage);
            Assert.False(vm.QueryCommand.CanExecute(null));
            fake.FinancialHandler = null;
            await vm.OnActivatedAsync();
            Assert.NotNull(vm.Financial.Value);
        }
        else
        {
            Assert.Single(vm.DailyRows);
            Assert.Equal(1, vm.Financial.Value!.Metadata.Interval.Days);
        }
    });

    [Fact]
    public Task SynchronousSessionEndDuringFirstReadDoesNotStartTheRemainingRequests() => wpf.RunAsync(async () =>
    {
        ReportsWorkspaceViewModel? vm = null;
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
            Assert.Empty(vm.ValidationMessage);
            Assert.Null(vm.Orders.Value);
            Assert.False(vm.IsBusy);
        }
    });

    [Fact]
    public Task ZeroValuesAreDistinctFromUnavailableReportsAndDisposeClearsEverything() => wpf.RunAsync(async () =>
    {
        var fake = Empty();
        using var vm = Workspace(fake);
        await vm.OnActivatedAsync();
        Assert.Contains("Sin movimientos", vm.FinancialEmpty);
        Assert.Contains("Sin pedidos", vm.OrdersEmpty);
        Assert.Contains("Sin prendas", vm.GarmentsEmpty);
        Assert.Contains("$0.00", vm.FinancialSummary);
        Assert.Empty(vm.Financial.ErrorMessage);
        vm.Dispose();
        vm.Dispose();
        await vm.OnActivatedAsync();
        Assert.Empty(vm.FinancialSummary);
        Assert.Empty(vm.OrdersSummary);
        Assert.Empty(vm.GarmentsStamp);
        Assert.Null(vm.FinancialTotals);
        Assert.Null(vm.FinancialMetadata);
        Assert.Null(vm.OrdersMetadata);
        Assert.Null(vm.GarmentsMetadata);
        Assert.Null(vm.DailyChart);
        Assert.Empty(vm.FinancialChartScale);
        Assert.Empty(vm.StatusChartRows);
        Assert.Empty(vm.OrdersTotal);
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
    [InlineData("empty", 1180, 780)]
    [InlineData("empty", 820, 620)]
    [InlineData("partial", 820, 620)]
    [InlineData("loading", 820, 620)]
    public Task ReportsRenderAtBothSizesWithoutBindingErrorsAndClearOnShellLogout(
        string scenario, int width, int height) => wpf.RunAsync(async () =>
    {
        using var errors = new BindingListener();
        var trace = PresentationTraceSources.DataBindingSource;
        var previous = trace.Switch.Level;
        trace.Switch.Level = SourceLevels.Error;
        trace.Listeners.Add(errors);
        var release = new TaskCompletionSource<FinancialReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = scenario == "empty" ? Empty() : new FakeReportsClient();
        if (scenario == "partial")
        {
            fake.FinancialHandler = (_, _) => throw new ApiException("HTTP_503", 503);
        }
        if (scenario == "loading")
        {
            fake.FinancialHandler = (_, _) => release.Task;
        }
        var auth = new AuthenticationService(new FakeAuthClient());
        await auth.LoginAsync("admin@example.com", "Password123!");
        using var vm = Workspace(fake);
        using var shell = new ShellViewModel(auth, reportsWorkspace: vm);
        var pending = vm.OnActivatedAsync();
        var window = new MainWindow(shell);
        try
        {
            Assert.True(shell.HasReportsModule);
            Assert.Equal("", shell.ReportsNavTag);
            shell.SelectModuleCommand.Execute("Reports");
            Assert.Equal(AdminModule.Reports, shell.SelectedModule);
            Assert.Equal("Active", shell.ReportsNavTag);
            Assert.Equal("Reportes", shell.ActiveSectionTitle);
            if (scenario != "loading")
            {
                await pending;
            }
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Background);
            var view = Find<ReportsWorkspaceView>(content);
            Assert.NotNull(view);
            var picker = (DatePicker)view.FindName("FromPicker");
            Assert.True(picker.Focusable);
            Assert.True(KeyboardNavigation.GetIsTabStop(picker));
            var tabs = (TabControl)view.FindName("ReportTabs");
            var scroll = (ScrollViewer)view.FindName("ReportsScroll");
            Assert.Equal(3, tabs.Items.Count);
            Assert.Equal(0, tabs.SelectedIndex);
            var requestsBeforeSwitching = fake.Requests.Count;
            var grids = new[] { "FinancialGrid", "OrdersGrid", "GarmentsGrid" };
            for (var index = 0; index < tabs.Items.Count; index++)
            {
                tabs.SelectedIndex = index;
                scroll.ScrollToTop();
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);
                Assert.Same(view.FindName(grids[index]), Find<DataGrid>(tabs));
                Save(content, $"Reports-{scenario}-{width}-tab-{index}", width, height);
                if (index == 0)
                {
                    var dailyChart = (DailyPaymentsChart)view.FindName("DailyChart");
                    Assert.Contains("Valores exactos", AutomationProperties.GetName(dailyChart));
                    Assert.NotNull(UIElementAutomationPeer.CreatePeerForElement(dailyChart));
                    if (scenario is not ("partial" or "loading"))
                    {
                        Assert.Equal(vm.DailyRows.Count, dailyChart.Points!.Count);
                    }
                    scroll.ScrollToEnd();
                    content.UpdateLayout();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Save(content, $"Reports-{scenario}-{width}-tab-{index}-bottom", width, height);
                }
                else if (index == 1)
                {
                    var statusChart = (ItemsControl)view.FindName("StatusChart");
                    Assert.Equal(vm.StatusChartRows.Count, statusChart.Items.Count);
                    scroll.ScrollToEnd();
                    content.UpdateLayout();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Save(content, $"Reports-{scenario}-{width}-tab-{index}-bottom", width, height);
                }
            }
            Assert.Equal(requestsBeforeSwitching, fake.Requests.Count);
            Assert.Empty(errors.Errors);
            await shell.LogoutCommand.ExecuteAsync();
            release.TrySetResult(FakeReportsClient.Financial(fake.Requests[0].Interval));
            await pending;
            await Dispatcher.Yield(DispatcherPriority.Background);
            Assert.Empty(errors.Errors);
            Assert.Null(vm.Financial.Value);
            Assert.Null(vm.DailyChart);
            Assert.Empty(vm.StatusChartRows);
            Assert.Null(vm.Garments.Value);
            Assert.True(shell.ShowAuthentication);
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

    private static ReportsWorkspaceViewModel Workspace(FakeReportsClient fake) =>
        new(new ReportsService(fake, new FixedReportTime(FakeReportsClient.Generated)));

    private static FakeReportsClient Empty() => new()
    {
        FinancialHandler = (interval, _) => Task.FromResult(FakeReportsClient.Financial(interval, true)),
        OrdersHandler = (interval, _) => Task.FromResult(FakeReportsClient.Orders(interval, true)),
        GarmentsHandler = (interval, limit, _) => Task.FromResult(FakeReportsClient.Garments(interval, limit, true))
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
