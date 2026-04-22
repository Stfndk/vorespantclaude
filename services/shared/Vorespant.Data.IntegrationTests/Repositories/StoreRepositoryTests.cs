using FluentAssertions;
using Vorespant.Data.Entities;
using Vorespant.Data.IntegrationTests.Fixtures;
using Vorespant.Data.Repositories;

namespace Vorespant.Data.IntegrationTests.Repositories;

/// <summary>
/// End-to-end smoke coverage for <see cref="StoreRepository"/> against a real
/// SQL database. Runs only when the fixture reports <c>IsAvailable</c>; skips
/// gracefully in environments without a database reachable.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class StoreRepositoryTests : IAsyncLifetime
{
    private readonly TestDatabaseFixture _fixture;

    public StoreRepositoryTests(TestDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        if (_fixture.IsAvailable)
        {
            await _fixture.ResetAsync();
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [SkippableFact]
    public async Task insert_then_get_by_id_returns_the_same_store()
    {
        Skip.IfNot(_fixture.IsAvailable, "TEST_SQL_CONNECTION not set — integration tests skipped.");

        var repo = _fixture.GetRepository<StoreRepository>();
        var store = new Store
        {
            ExternalStoreCode = "DK-CPH-9001",
            DisplayName       = "Integration Test Store",
            AddressLine1      = "Teststrasse 1",
            PostalCode        = "2100",
            City              = "København Ø",
            CountryCode       = "DK",
            IsActive          = true,
        };

        var id = await repo.InsertAsync(store);
        id.Should().NotBeEmpty();

        var fetched = await repo.GetByIdAsync(id);
        fetched.Should().NotBeNull();
        fetched!.ExternalStoreCode.Should().Be("DK-CPH-9001");
        fetched.DisplayName.Should().Be("Integration Test Store");
        fetched.CreatedAt.Should().NotBe(default);
        fetched.UpdatedAt.Should().NotBe(default);
        fetched.DeletedAt.Should().BeNull();
        fetched.RowVersion.Should().NotBeEmpty();
    }

    [SkippableFact]
    public async Task soft_delete_hides_the_row_from_get_by_id()
    {
        Skip.IfNot(_fixture.IsAvailable, "TEST_SQL_CONNECTION not set — integration tests skipped.");

        var repo = _fixture.GetRepository<StoreRepository>();
        var id = await repo.InsertAsync(new Store
        {
            ExternalStoreCode = "DK-CPH-9002",
            DisplayName       = "Soft-delete target",
            AddressLine1      = "Borgergade 12",
            PostalCode        = "1300",
            City              = "København K",
        });

        (await repo.SoftDeleteAsync(id)).Should().BeTrue();
        (await repo.GetByIdAsync(id)).Should().BeNull("soft-deleted rows must not appear in default reads");

        // Soft-delete is idempotent — calling again returns false.
        (await repo.SoftDeleteAsync(id)).Should().BeFalse();
    }

    [SkippableFact]
    public async Task get_by_external_code_returns_only_live_rows()
    {
        Skip.IfNot(_fixture.IsAvailable, "TEST_SQL_CONNECTION not set — integration tests skipped.");

        var repo = _fixture.GetRepository<StoreRepository>();
        const string code = "DK-CPH-9003";
        var id = await repo.InsertAsync(new Store
        {
            ExternalStoreCode = code,
            DisplayName       = "Code lookup target",
            AddressLine1      = "Nørrebrogade 5",
            PostalCode        = "2200",
            City              = "København N",
        });

        var found = await repo.GetByExternalCodeAsync(code);
        found.Should().NotBeNull();
        found!.Id.Should().Be(id);

        await repo.SoftDeleteAsync(id);
        (await repo.GetByExternalCodeAsync(code)).Should().BeNull();
    }
}
