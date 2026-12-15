using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ClusterJAM.Desktop.App.Converters;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class ShellAndValidationTests
{
    [Fact]
    public void ValidatableObjectTracksInlineAndServerValidationErrors()
    {
        var form = new SampleFormViewModel();
        var changedFields = new List<string?>();
        form.ErrorsChanged += (_, args) => changedFields.Add(args.PropertyName);

        Assert.False(form.HasErrors);
        Assert.Equal("", form.GetFirstError(nameof(SampleFormViewModel.Name)));

        form.SetFieldError(nameof(SampleFormViewModel.Name), "El nombre es obligatorio.");
        Assert.True(form.HasErrors);
        Assert.Equal("El nombre es obligatorio.", form.GetFirstError(nameof(SampleFormViewModel.Name)));
        Assert.Contains(nameof(SampleFormViewModel.Name), changedFields);

        var unmatched = form.ApplyServerErrors(
            [
                "sku: invalid value",
                "basePriceCents: invalid value",
                "Invalid request parameters."
            ],
            new Dictionary<string, string>
            {
                ["sku"] = nameof(SampleFormViewModel.Sku),
                ["basePriceCents"] = nameof(SampleFormViewModel.PriceText)
            });

        Assert.Equal("Valor no válido para sku.", form.GetFirstError(nameof(SampleFormViewModel.Sku)));
        Assert.Equal("Valor no válido para basePriceCents.", form.GetFirstError(nameof(SampleFormViewModel.PriceText)));
        Assert.Equal(["Invalid request parameters."], unmatched);

        form.ResetErrors();
        Assert.False(form.HasErrors);
        Assert.Empty(form.GetErrors(null).Cast<string>());
    }

    [Fact]
    public void SharedConvertersFormatMxnStatusesVisibilityAndValidationErrors()
    {
        var culture = CultureInfo.InvariantCulture;

        var centsConverter = new CentsToMxnConverter();
        Assert.Equal("$249.50 MXN", centsConverter.Convert(24950L, typeof(string), null, culture));
        Assert.Equal("$0.00 MXN", centsConverter.Convert(0, typeof(string), null, culture));
        Assert.Equal("", centsConverter.Convert(null, typeof(string), null, culture));

        var statusText = new CatalogStatusToTextConverter();
        Assert.Equal("Borrador", statusText.Convert("DRAFT", typeof(string), null, culture));
        Assert.Equal("Publicado", statusText.Convert("PUBLISHED", typeof(string), null, culture));
        Assert.Equal("Retirado", statusText.Convert("RETIRED", typeof(string), null, culture));

        var statusBg = new CatalogStatusToBackgroundConverter();
        var statusFg = new CatalogStatusToForegroundConverter();
        Assert.IsType<SolidColorBrush>(statusBg.Convert("PUBLISHED", typeof(Brush), null, culture));
        Assert.IsType<SolidColorBrush>(statusFg.Convert("DRAFT", typeof(Brush), null, culture));

        var inverseBool = new InverseBooleanConverter();
        Assert.Equal(false, inverseBool.Convert(true, typeof(bool), null, culture));
        Assert.Equal(true, inverseBool.Convert(false, typeof(bool), null, culture));

        var inverseVisibility = new InverseBooleanToVisibilityConverter();
        Assert.Equal(Visibility.Collapsed, inverseVisibility.Convert(true, typeof(Visibility), null, culture));
        Assert.Equal(Visibility.Visible, inverseVisibility.Convert(false, typeof(Visibility), null, culture));

        var stringVisibility = new StringNotEmptyToVisibilityConverter();
        Assert.Equal(Visibility.Collapsed, stringVisibility.Convert("   ", typeof(Visibility), null, culture));
        Assert.Equal(Visibility.Visible, stringVisibility.Convert("Aviso", typeof(Visibility), null, culture));

        var validationConverter = new FirstValidationErrorConverter();
        var errors = new[] { new ValidationError(new DataErrorValidationRule(), new object(), "Error de campo", null) };
        Assert.Equal("Error de campo", validationConverter.Convert(errors, typeof(string), null, culture));
        Assert.Equal("", validationConverter.Convert(Array.Empty<ValidationError>(), typeof(string), null, culture));
    }

    [Fact]
    public async Task ShellTransitionsBetweenAuthAndAdminWorkspaceAndResetsOnLogout()
    {
        var fake = new FakeAuthClient();
        var workspace = new CatalogModulePlaceholderViewModel();
        using var shell = new ShellViewModel(new AuthenticationService(fake), workspace);

        Assert.True(shell.ShowAuthentication);
        Assert.False(shell.IsAuthenticatedAdmin);
        Assert.Same(shell.Authentication, shell.ActiveRoot);

        shell.Authentication.Email = "admin@example.com";
        shell.Authentication.Password = "Password123!";
        await shell.Authentication.SubmitCommand.ExecuteAsync();

        Assert.True(shell.IsAuthenticatedAdmin);
        Assert.False(shell.ShowAuthentication);
        Assert.Same(shell, shell.ActiveRoot);
        Assert.Equal("admin@example.com", shell.SignedInEmail);
        Assert.Equal(AdminModule.Catalog, shell.SelectedModule);
        Assert.Equal("Active", shell.CatalogNavTag);
        Assert.Equal("Catálogo", shell.ActiveSectionTitle);

        await shell.LogoutCommand.ExecuteAsync();
        Assert.False(shell.IsAuthenticatedAdmin);
        Assert.True(shell.ShowAuthentication);
        Assert.Equal(1, workspace.SessionResets);
        Assert.Equal(AuthScreen.Login, shell.Authentication.Screen);
        Assert.Equal("Sesión cerrada.", shell.Authentication.Message);
    }

    [Fact]
    public async Task ShellSwitchesBetweenCatalogAndOrdersAndResetsAllWorkspacesOnLogout()
    {
        var fake = new FakeAuthClient();
        var catalogWorkspace = new CatalogModulePlaceholderViewModel();
        var ordersWorkspace = new FakeAdminWorkspace("Pedidos");
        using var shell = new ShellViewModel(new AuthenticationService(fake), catalogWorkspace, ordersWorkspace);

        Assert.True(shell.HasOrdersModule);

        shell.Authentication.Email = "admin@example.com";
        shell.Authentication.Password = "Password123!";
        await shell.Authentication.SubmitCommand.ExecuteAsync();

        Assert.Equal(AdminModule.Catalog, shell.SelectedModule);
        Assert.Equal("Active", shell.CatalogNavTag);
        Assert.Equal("", shell.OrdersNavTag);

        shell.SelectModuleCommand.Execute("Orders");

        Assert.Equal(AdminModule.Orders, shell.SelectedModule);
        Assert.Equal("", shell.CatalogNavTag);
        Assert.Equal("Active", shell.OrdersNavTag);
        Assert.Equal("Pedidos", shell.ActiveSectionTitle);
        Assert.Same(ordersWorkspace, shell.ActiveWorkspace);
        Assert.Equal(1, ordersWorkspace.Activations);

        await shell.LogoutCommand.ExecuteAsync();

        Assert.Equal(1, catalogWorkspace.SessionResets);
        Assert.Equal(1, ordersWorkspace.SessionResets);

        shell.SelectModuleCommand.Execute("Catalog");
        shell.Dispose();
        Assert.True(ordersWorkspace.Disposed);
    }

    [Fact]
    public async Task ShellIgnoresOrdersSelectionWhenModuleIsNotConfigured()
    {
        var fake = new FakeAuthClient();
        var catalogWorkspace = new CatalogModulePlaceholderViewModel();
        using var shell = new ShellViewModel(new AuthenticationService(fake), catalogWorkspace);

        Assert.False(shell.HasOrdersModule);

        shell.Authentication.Email = "admin@example.com";
        shell.Authentication.Password = "Password123!";
        await shell.Authentication.SubmitCommand.ExecuteAsync();

        shell.SelectModuleCommand.Execute("Orders");
        shell.SelectModuleCommand.Execute("Templates");
        shell.SelectModuleCommand.Execute("Dashboard");
        shell.SelectModuleCommand.Execute("UnknownModule");

        Assert.DoesNotContain("Templates", Enum.GetNames<AdminModule>());
        Assert.DoesNotContain("Dashboard", Enum.GetNames<AdminModule>());
        Assert.Equal(AdminModule.Catalog, shell.SelectedModule);
        Assert.Same(catalogWorkspace, shell.ActiveWorkspace);
    }

    [Fact]
    public async Task ShellRemainsAuthenticatedWithoutUserActivity()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 27, 14, 0, 0, TimeSpan.Zero));
        var fake = new FakeAuthClient(clock) { Expiration = clock.GetUtcNow().AddMinutes(45) };
        var workspace = new CatalogModulePlaceholderViewModel();
        var service = new AuthenticationService(fake, clock);
        using var shell = new ShellViewModel(service, workspace);

        shell.Authentication.Email = "admin@example.com";
        shell.Authentication.Password = "Password123!";
        await shell.Authentication.SubmitCommand.ExecuteAsync();
        Assert.True(shell.IsAuthenticatedAdmin);

        clock.Advance(TimeSpan.FromHours(8));
        await shell.MaintainSessionAsync();

        Assert.True(shell.IsAuthenticatedAdmin);
        Assert.False(shell.ShowAuthentication);
        Assert.Equal(0, workspace.SessionResets);
        Assert.Equal(AuthScreen.Administration, shell.Authentication.Screen);
        Assert.False(shell.Authentication.IsError);
        Assert.Equal(1, fake.RenewalCount);
    }

    [Fact]
    public async Task ShellHandlesRoleDowngradeAndTransientRenewalErrorsCleanly()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 27, 14, 0, 0, TimeSpan.Zero));
        var fake = new FakeAuthClient(clock) { Expiration = clock.GetUtcNow().AddSeconds(20) };
        var workspace = new CatalogModulePlaceholderViewModel();
        var service = new AuthenticationService(fake, clock);
        using var shell = new ShellViewModel(service, workspace);

        shell.Authentication.Email = "admin@example.com";
        shell.Authentication.Password = "Password123!";
        await shell.Authentication.SubmitCommand.ExecuteAsync();
        Assert.True(shell.IsAuthenticatedAdmin);

        fake.Failure = new ApiException("SERVICE_UNAVAILABLE", 503);
        await shell.MaintainSessionAsync();
        Assert.True(shell.IsAuthenticatedAdmin);
        Assert.True(shell.IsStatusError);
        Assert.NotEmpty(shell.StatusMessage);

        fake.Failure = null;
        fake.Role = "cliente";
        service.ClearTransientRenewalFailure();
        await shell.MaintainSessionAsync();
        Assert.False(shell.IsAuthenticatedAdmin);
        Assert.True(shell.ShowAuthentication);
        Assert.Equal(AuthScreen.Restricted, shell.Authentication.Screen);
        Assert.Equal(1, workspace.SessionResets);
    }

    private sealed class FakeAdminWorkspace(string title) : IAdminWorkspace, IDisposable
    {
        public string SectionTitle => title;

        public int Activations
        {
            get; private set;
        }

        public int SessionResets
        {
            get; private set;
        }

        public bool Disposed
        {
            get; private set;
        }

        public Task OnActivatedAsync()
        {
            Activations++;
            return Task.CompletedTask;
        }

        public void OnSessionEnded() => SessionResets++;

        public void Dispose() => Disposed = true;
    }

    private sealed class SampleFormViewModel : ValidatableObservableObject
    {
        public string Name { get; set; } = "";
        public string Sku { get; set; } = "";
        public string PriceText { get; set; } = "";

        public void SetFieldError(string property, string message) => SetError(property, message);

        public IReadOnlyList<string> ApplyServerErrors(
            IReadOnlyList<string> errors,
            IReadOnlyDictionary<string, string> map) =>
            ApplyServerValidationErrors(errors, map, (field, _) => $"Valor no válido para {field}.");

        public void ResetErrors() => ClearErrors();
    }

    private sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
