using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Domain.Rvm;
using Vorespant.Api.IntegrationTests.Rvm;
using Xunit;

namespace Vorespant.Api.IntegrationTests.Cases;

/// <summary>
/// End-to-end integration tests for the <c>/api/v1/cases</c> route group.
/// </summary>
/// <remarks>
/// <para>Shares the <see cref="RvmTestFactory"/> fixture with the RVM tests
/// — the two modules both live under the RVM bounded context in the backend
/// and share repository ports and the DIS adapter. The factory's in-memory
/// <see cref="RvmTestFactory.InMemoryServiceCaseRepository"/> preserves case
/// state across calls so the escalate test can open-then-escalate inside a
/// single scenario.</para>
/// <para>Covers:</para>
/// <list type="number">
///   <item><description><b>Auth gate</b> — every case route rejects anonymous callers with 401.</description></item>
///   <item><description><b>Happy path</b> — POST creates a case with Tomra ticket mirrored, list returns it on the "open" tab, escalate transitions it and enqueues the state-changed event.</description></item>
///   <item><description><b>State machine</b> — escalating a closed case surfaces 409 with the <c>servicecase_invalid_transition_escalate</c> code from the domain.</description></item>
/// </list>
/// </remarks>
public static class CasesEndpointTests
{
    private static readonly Guid StoreId = Guid.Parse("0195c9a2-aaaa-7000-8000-0000000000c1");
    private static readonly Guid UserId = Guid.Parse("0195c9a2-bbbb-7000-8000-0000000000c2");

    // ------------------------------------------------------------------
    //  Auth gate
    // ------------------------------------------------------------------

    [Trait("Category", "Auth")]
    public sealed class AnonymousRejection : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;

        public AnonymousRejection(WebApplicationFactory<Program> factory)
        {
            Environment.SetEnvironmentVariable("SQL_CONNECTION", null);
            Environment.SetEnvironmentVariable("REDIS_CONNECTION", null);
            Environment.SetEnvironmentVariable("SERVICEBUS_FQNS", null);
            _client = factory.CreateClient();
        }

        [Theory]
        [InlineData("POST", "/api/v1/cases/")]
        [InlineData("GET", "/api/v1/cases/00000000-0000-0000-0000-000000000001")]
        [InlineData("GET", "/api/v1/cases/?storeId=00000000-0000-0000-0000-000000000001")]
        [InlineData("POST", "/api/v1/cases/00000000-0000-0000-0000-000000000001/escalate")]
        public async Task EveryRoute_without_token_returns_401(string method, string path)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (method != "GET")
            {
                request.Content = JsonContent.Create(new { });
            }

            var response = await _client.SendAsync(request);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized,
                because: $"{method} {path} must be behind RequireAuthorization()");
        }
    }

    // ------------------------------------------------------------------
    //  Wired happy path — test auth + in-memory ports
    // ------------------------------------------------------------------

    [Trait("Category", "Cases")]
    public sealed class WiredHappyPath : IClassFixture<RvmTestFactory>
    {
        private readonly RvmTestFactory _factory;

        public WiredHappyPath(RvmTestFactory factory)
        {
            _factory = factory;
            _factory.Reset(StoreId, UserId);
        }

        [Fact]
        public async Task POST_create_happy_path_returns_201_attaches_ticket_and_outboxes_event()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                RvmSerial = "VP-5555",
                Description = "Machine stuck on reboot loop",
                OpenedByUserId = UserId,
                ActorRole = "kobmand",
            };

            var response = await client.PostAsJsonAsync("/api/v1/cases/", body);

            response.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto = await response.Content.ReadFromJsonAsync<ServiceCaseDto>();
            dto.Should().NotBeNull();
            dto!.Status.Should().Be("open");
            dto.RvmSerial.Should().Be("VP-5555");
            dto.TomraTicketId.Should().StartWith("TOMRA-",
                because: "the stub DIS adapter mints a deterministic ticket id");

            _factory.Outbox.Should().ContainSingle(e =>
                e.topic == CreateServiceCaseCommandHandler.RvmEventsTopic,
                because: "opening a case must enqueue one ServiceCaseStateChangedEvent");
            _factory.Outbox[0].message.Should().BeOfType<ServiceCaseStateChangedEvent>();
        }

        [Fact]
        public async Task POST_create_when_DIS_rejects_softly_still_persists_case_without_ticket()
        {
            _factory.Dis.IssueTickets = false; // DIS soft-rejects: duplicate
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                RvmSerial = "VP-5556",
                Description = "Coin slot jammed",
                OpenedByUserId = UserId,
                ActorRole = "kobmand",
            };

            var response = await client.PostAsJsonAsync("/api/v1/cases/", body);

            response.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto = await response.Content.ReadFromJsonAsync<ServiceCaseDto>();
            dto!.Status.Should().Be("open");
            dto.TomraTicketId.Should().BeNull(
                because: "DIS rejection must not block the local case — mirror worker retries later");
        }

        [Fact]
        public async Task GET_list_by_open_tab_returns_newly_created_case()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var createBody = new
            {
                StoreId,
                RvmSerial = "VP-LIST",
                Description = "Belt stuck",
                OpenedByUserId = UserId,
                ActorRole = "kobmand",
            };
            var created = await client.PostAsJsonAsync("/api/v1/cases/", createBody);
            created.EnsureSuccessStatusCode();

            var listResponse = await client.GetAsync($"/api/v1/cases/?storeId={StoreId}&tab=open&take=50");
            listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var items = await listResponse.Content.ReadFromJsonAsync<IReadOnlyList<ServiceCaseDto>>();
            items.Should().NotBeNull().And.Contain(c => c.RvmSerial == "VP-LIST" && c.Status == "open");
        }

        [Fact]
        public async Task POST_escalate_on_open_case_transitions_to_escalated_and_outboxes_event()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var createBody = new
            {
                StoreId,
                RvmSerial = "VP-ESCL",
                Description = "No progress for 24h",
                OpenedByUserId = UserId,
                ActorRole = "kobmand",
            };
            var created = await client.PostAsJsonAsync("/api/v1/cases/", createBody);
            created.EnsureSuccessStatusCode();
            var createdDto = await created.Content.ReadFromJsonAsync<ServiceCaseDto>();
            _factory.Outbox.Clear(); // drop the create event so we only assert the escalate one

            var escalateBody = new
            {
                ActorUserId = UserId,
                ActorRole = "kobmand",
                Reason = "store escalated — no response",
            };
            var response = await client.PostAsJsonAsync(
                $"/api/v1/cases/{createdDto!.Id}/escalate", escalateBody);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var dto = await response.Content.ReadFromJsonAsync<ServiceCaseDto>();
            dto!.Status.Should().Be("escalated");

            _factory.Outbox.Should().ContainSingle(e =>
                e.topic == EscalateServiceCaseCommandHandler.RvmEventsTopic,
                because: "escalate must enqueue one ServiceCaseStateChangedEvent");
        }

        [Fact]
        public async Task POST_escalate_on_closed_case_returns_409_with_invalid_transition_code()
        {
            // Seed a Closed case directly so we can hit the invalid-transition
            // branch without having to drive the aggregate through its whole
            // lifecycle over HTTP.
            var caseId = Guid.NewGuid();
            var closedCase = ServiceCase.Hydrate(
                id: caseId,
                storeId: StoreId,
                rvmSerial: "VP-CLSD",
                status: ServiceCaseStatus.Closed,
                description: "Old case",
                openedByUserId: UserId,
                assignedToUserId: null,
                tomraTicketId: "TOMRA-7",
                reason: "fixed",
                openedAt: DateTimeOffset.UtcNow.AddDays(-7),
                closedAt: DateTimeOffset.UtcNow.AddDays(-1),
                rowVersion: new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 });
            _factory.CaseRepo.Seed(closedCase);

            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var escalateBody = new
            {
                ActorUserId = UserId,
                ActorRole = "kobmand",
                Reason = "out of patience",
            };

            var response = await client.PostAsJsonAsync(
                $"/api/v1/cases/{caseId}/escalate", escalateBody);

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
            var payload = await response.Content.ReadAsStringAsync();
            payload.Should().Contain("servicecase_invalid_transition_escalate",
                because: "the domain's ServiceCaseStateException.Code must surface in ProblemDetails");
        }

        [Fact]
        public async Task POST_create_to_store_caller_cannot_access_returns_401()
        {
            _factory.Reset(allowedStoreId: Guid.NewGuid(), UserId); // different store
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                RvmSerial = "VP-NOPE",
                Description = "should be blocked",
                OpenedByUserId = UserId,
                ActorRole = "kobmand",
            };

            var response = await client.PostAsJsonAsync("/api/v1/cases/", body);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            _factory.Outbox.Should().BeEmpty();
        }
    }
}
