using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class VariantInventoryViewModelTests
{
    private static readonly Guid Movement2Id = Guid.Parse("33333333-3333-4333-8333-333333333399");

    [Fact]
    public async Task InventoryLoadsBalancePaginatesMovementsByVersionAndComputesPreview()
    {
        var page1 = new VersionedHistory<InventoryMovement>(
            [
                new InventoryMovement(
                    FakeCatalogClient.MovementId, FakeCatalogClient.VariantId, 1, "ADMIN_ADJUSTMENT", 20,
                    0, 20, 0, 20, "Ingreso inicial", FakeCatalogClient.ActorId,
                    new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero))
            ],
            1);
        var page2 = new VersionedHistory<InventoryMovement>(
            [
                new InventoryMovement(
                    Movement2Id, FakeCatalogClient.VariantId, 2, "ADMIN_ADJUSTMENT", -5,
                    20, 15, 3, 12, "Merma", FakeCatalogClient.ActorId,
                    new DateTimeOffset(2026, 11, 28, 11, 0, 0, TimeSpan.Zero))
            ],
            null);

        var afterVersionsSeen = new List<int>();
        var fake = new FakeCatalogClient
        {
            GetInventoryBalanceHandler = id => new InventoryBalance(id, 15, 3, 12, 2),
            ListInventoryMovementsHandler = (_, afterVersion, _) =>
            {
                afterVersionsSeen.Add(afterVersion);
                return afterVersion == 0 ? page1 : page2;
            }
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var refs = await service.GetReferencesAsync();
        using var variantsVm = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, refs);
        using var inventoryVm = new VariantInventoryViewModel(service, variantsVm);

        await inventoryVm.EnsureInitializedAsync();

        Assert.Equal("15", inventoryVm.PhysicalQuantityText);
        Assert.Equal("3", inventoryVm.ReservedQuantityText);
        Assert.Equal("12", inventoryVm.AvailableQuantityText);
        Assert.Equal("v2", inventoryVm.VersionText);
        Assert.Single(inventoryVm.Movements);
        Assert.True(inventoryVm.HasMoreMovements);
        Assert.Equal([0], afterVersionsSeen);

        // Live preview shows projected stock and flags physical < reserved.
        inventoryVm.DeltaText = "+5";
        Assert.False(inventoryVm.IsPreviewWarning);
        Assert.Contains("Físico 20", inventoryVm.PreviewSummary);
        Assert.Contains("Disponible 17", inventoryVm.PreviewSummary);

        inventoryVm.DeltaText = "-13";
        Assert.True(inventoryVm.IsPreviewWarning);
        Assert.Contains("Stock insuficiente", inventoryVm.PreviewSummary);

        await inventoryVm.LoadMoreMovementsCommand.ExecuteAsync();
        Assert.Equal([0, 1], afterVersionsSeen);
        Assert.Equal(2, inventoryVm.Movements.Count);
        Assert.False(inventoryVm.HasMoreMovements);
    }

    [Fact]
    public async Task IdempotencyKeyIsPreservedOnTransientFailureReplayedAndRegeneratedOnInputEdit()
    {
        var keysToIssue = new Queue<Guid>([
            Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1"),
            Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2")
        ]);
        var seenKeys = new List<Guid>();
        var currentBalance = new InventoryBalance(FakeCatalogClient.VariantId, 15, 3, 12, 4);
        var attempt = 0;

        var fake = new FakeCatalogClient
        {
            GetInventoryBalanceHandler = _ => currentBalance,
            AdjustInventoryHandler = (variantId, key, input) =>
            {
                seenKeys.Add(key);
                attempt++;
                if (attempt == 1)
                {
                    throw new ApiException("SERVICE_UNAVAILABLE", 503);
                }
                if (attempt == 2)
                {
                    currentBalance = new InventoryBalance(
                        variantId, 15 + input.QuantityDelta, 3, 12 + input.QuantityDelta, 5);
                    var movement = new InventoryMovement(
                        Guid.Parse("33333333-3333-4333-8333-333333333311"),
                        variantId, 5, "ADMIN_ADJUSTMENT", input.QuantityDelta,
                        15, currentBalance.PhysicalQuantity, 3, currentBalance.AvailableQuantity,
                        input.Reason, FakeCatalogClient.ActorId,
                        new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
                    return new InventoryAdjustmentResult(movement, IdempotencyReplayed: true, Location: null);
                }
                throw new ApiException("REQUEST_TIMEOUT", 0);
            }
        };

        var service = new CatalogService(fake, new FakeMediaDownloader());
        var refs = await service.GetReferencesAsync();
        using var variantsVm = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, refs);
        using var inventoryVm = new VariantInventoryViewModel(service, variantsVm, () => keysToIssue.Dequeue());
        await inventoryVm.EnsureInitializedAsync();

        // Attempt 1 fails transiently with 503 -> key #1 MUST be preserved for safe retry.
        inventoryVm.DeltaText = "+10";
        inventoryVm.Reason = "Recepción de proveedor";
        await inventoryVm.SubmitAdjustmentCommand.ExecuteAsync();

        Assert.True(inventoryVm.HasPendingRetryKey);
        Assert.Equal("Reintentar ajuste", inventoryVm.SubmitLabel);
        Assert.Equal(Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1"), inventoryVm.PendingIdempotencyKey);
        Assert.Contains("sin duplicar el movimiento", inventoryVm.PendingRetryNotice);

        // Attempt 2 retries unchanged payload -> reuses key #1 and handles Idempotency-Replayed: true.
        await inventoryVm.SubmitAdjustmentCommand.ExecuteAsync();

        Assert.Equal([
            Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1"),
            Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1")
        ], seenKeys);
        Assert.False(inventoryVm.HasPendingRetryKey);
        Assert.Contains("ya estaba registrado", inventoryVm.SuccessMessage);
        Assert.Equal("25", inventoryVm.PhysicalQuantityText);
        Assert.Equal("22", inventoryVm.AvailableQuantityText);
        Assert.Empty(inventoryVm.DeltaText);
        Assert.Empty(inventoryVm.Reason);

        // Attempt 3 fails with timeout -> editing Reason MUST clear pending key so next attempt generates a new key.
        inventoryVm.DeltaText = "-2";
        inventoryVm.Reason = "Merma inicial";
        await inventoryVm.SubmitAdjustmentCommand.ExecuteAsync();
        Assert.True(inventoryVm.HasPendingRetryKey);
        Assert.Equal(Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2"), inventoryVm.PendingIdempotencyKey);

        inventoryVm.Reason = "Merma corregida";
        Assert.False(inventoryVm.HasPendingRetryKey);
        Assert.Null(inventoryVm.PendingIdempotencyKey);
    }

    [Fact]
    public async Task InventoryValidatesClientInputsHandles409ReservedStockAndMaps422Inline()
    {
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var refs = await service.GetReferencesAsync();
        using var variantsVm = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, refs);
        using var inventoryVm = new VariantInventoryViewModel(service, variantsVm);
        await inventoryVm.EnsureInitializedAsync();

        // Client validation rejects zero delta and blank reason.
        inventoryVm.DeltaText = "0";
        inventoryVm.Reason = "   ";
        await inventoryVm.SubmitAdjustmentCommand.ExecuteAsync();
        Assert.True(inventoryVm.HasErrors);
        Assert.NotEmpty(inventoryVm.GetFirstError(nameof(VariantInventoryViewModel.DeltaText)));
        Assert.NotEmpty(inventoryVm.GetFirstError(nameof(VariantInventoryViewModel.Reason)));
        Assert.Null(inventoryVm.PendingIdempotencyKey);

        // 409 Conflict (insufficient unreserved stock) clears pending key and shows contextual message.
        fake.AdjustInventoryHandler = (_, _, _) => throw new ApiException("CONFLICT", 409);
        inventoryVm.DeltaText = "-14";
        inventoryVm.Reason = "Ajuste de conteo";
        await inventoryVm.SubmitAdjustmentCommand.ExecuteAsync();
        Assert.False(inventoryVm.HasPendingRetryKey);
        Assert.Contains("reservado", inventoryVm.ErrorMessage);

        // 422 Unprocessable Entity maps field errors inline and clears pending key.
        fake.AdjustInventoryHandler = (_, _, _) => throw new ApiException(
            "UNPROCESSABLE_ENTITY",
            422,
            validationErrors: ["quantityDelta: invalid value", "reason: invalid value"]);
        inventoryVm.DeltaText = "+5";
        inventoryVm.Reason = "Reposición";
        await inventoryVm.SubmitAdjustmentCommand.ExecuteAsync();
        Assert.False(inventoryVm.HasPendingRetryKey);
        Assert.True(inventoryVm.HasErrors);
        Assert.Contains("entero", inventoryVm.GetFirstError(nameof(VariantInventoryViewModel.DeltaText)));
        Assert.Contains("motivo", inventoryVm.GetFirstError(nameof(VariantInventoryViewModel.Reason)));
    }

    [Fact]
    public async Task ProductDetailNavigatesDirectlyFromVariantsToVariantInventoryTab()
    {
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var refs = await service.GetReferencesAsync();
        var product = new CatalogProduct(FakeCatalogClient.ProductId, 1, "Playera", null, CatalogStatus.Draft);
        using var detail = new ProductDetailViewModel(service, refs, product, "\"p-1\"");
        await detail.InitializeAsync();

        var variantRow = detail.Variants.Variants[0];
        await detail.OpenVariantInventoryAsync(variantRow);

        Assert.Equal(2, detail.SelectedTabIndex);
        Assert.Equal(variantRow.Id, detail.Inventory.SelectedVariant?.Id);
        Assert.Equal("15", detail.Inventory.PhysicalQuantityText);
    }
}
