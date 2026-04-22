using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Vorespant.Api.Auth;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Commands;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Visits;
using Vorespant.Messaging;
using Xunit;

namespace Vorespant.Api.IntegrationTests.Visits;

/// <summary>
/// End-to-end integration tests for the <c>/api/v1/visits</c> route group.
/// </summary>
/// <remarks>
/// <para>Two concerns are covered here:</para>
/// <list type="number">
///   <item>
///     <description>
///       <b>Auth gate</b> — every visit route (POST/GET/PATCH) must reject
///       anonymous callers with 401. The <see cref="AnonymousRejection"/>
///       test class reuses the stock <see cref="WebApplicationFactory{TEntryPoint}"/>
///       so the real JwtBearer pipeline runs — no test auth handler interferes.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Wired happy path</b> — with a test auth handler + in-memory
///       ports (visit repo, UoW, capacity, holidays, clock, outbox publisher),
///       the <see cref="WiredHappyPath"/> class verifies the full HTTP stack:
///       route ➜ MediatR ➜ FluentValidation ➜ handler ➜ outbox. No SQL is
///       touched — the infrastructure seam is fully substituted so the test
///       exercises exactly the application + API wiring.
///     </description>
///   </item>
/// </list>
/// </remarks>
public static class VisitsEndpointTests
{
    /// <summary>
    /// Shared anonymous StoreId/UserId used across tests. Kept deterministic
    /// so assertion messages are easy to read.
    /// </summary>
    private static readonly Guid StoreId = Guid.Parse("0195c9a2-aaaa-7000-8000-000000000001");

    private static readonly Guid UserId = Guid.Parse("0195c9a2-bbbb-7000-8000-000000000002");

    private static readonly DateTimeOffset FrozenNow =
        new(2026, 04, 21, 08, 00, 00, TimeSpan.Zero); // Tuesday — business day

    // ------------------------------------------------------------------
    //  Auth gate
    // ------------------------------------------------------------------

    /// <summary>
    /// Every visits route is expected to carry <c>.RequireAuthorization()</c>.
    /// Failing one of these tests means a new endpoint was added without
    /// locking it down.
    /// </summary>
    [Trait("Category", "Auth")]
    public sealed class AnonymousRejection : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;

        public AnonymousRejection(WebApplicationFactory<Program> factory)
        {
            // The full infra stack is expected to be offline in CI — clear the
            // relevant env vars so the container doesn't block on DI of SQL /
            // Redis / Service Bus clients.
            Environment.SetEnvironmentVariable("SQL_CONNECTION", null);
            Environment.SetEnvironmentVariable("REDIS_CONNECTION", null);
            Environment.SetEnvironmentVariable("SERVICEBUS_FQNS", null);
            _client = factory.CreateClient();
        }

        [Theory]
        [InlineData("POST", "/api/v1/visits/")]
        [InlineData("GET", "/api/v1/visits/00000000-0000-0000-0000-000000000001")]
        [InlineData("GET", "/api/v1/visits/?storeId=00000000-0000-0000-0000-000000000001")]
        [InlineData("GET", "/api/v1/visits/calendar?storeId=00000000-0000-0000-0000-000000000001&year=2026&month=5")]
        [InlineData("PATCH", "/api/v1/visits/00000000-0000-0000-0000-000000000001/reschedule")]
        [InlineData("POST", "/api/v1/visits/00000000-0000-0000-0000-000000000001/cancel")]
        [InlineData("POST", "/api/v1/visits/00000000-0000-0000-0000-000000000001/approve")]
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

    /// <summary>
    /// Full-stack happy path tests for POST /api/v1/visits with the infrastructure
    /// seam substituted. Proves the endpoint ➜ MediatR ➜ validator ➜ handler ➜
    /// outbox pipeline works end-to-end over real HTTP.
    /// </summary>
    [Trait("Category", "Visits")]
    public sealed class WiredHappyPath : IClassFixture<VisitsTestFactory>
    {
        private readonly VisitsTestFactory _factory;

        public WiredHappyPath(VisitsTestFactory factory)
        {
            _factory = factory;
            _factory.Reset(StoreId, UserId);
        }

        [Fact]
        public async Task POST_visit_long_lead_time_and_capacity_returns_201_autoapproved_and_writes_outbox()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(VisitsTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                ScheduledForUtc = FrozenNow.AddDays(5), // Sunday + 5 = business day; >48h
                RequestedByUserId = UserId,
                Notes = (string?)null,
            };

            var response = await client.PostAsJsonAsync("/api/v1/visits/", body);

            response.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto = await response.Content.ReadFromJsonAsync<VisitDto>();
            dto.Should().NotBeNull();
            dto!.Status.Should().Be("autoapproved");
            dto.AutoApprovedAt.Should().NotBeNull();
            _factory.Outbox.Should().HaveCount(2,
                because: "CreateVisit must enqueue Requested + AutoApproved events onto the outbox");
            _factory.Outbox.Should().OnlyContain(e => e.topic == CreateVisitCommandHandler.VisitEventsTopic);
        }

        [Fact]
        public async Task POST_visit_with_past_scheduled_for_returns_400_validation_problem()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(VisitsTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                ScheduledForUtc = FrozenNow.AddHours(2), // under 12h lead time
                RequestedByUserId = UserId,
                Notes = (string?)null,
            };

            var response = await client.PostAsJsonAsync("/api/v1/visits/", body);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
            var payload = await response.Content.ReadAsStringAsync();
            payload.Should().Contain("validation");
            payload.Should().Contain("ScheduledForUtc");
            _factory.Outbox.Should().BeEmpty("no row must hit the outbox when validation rejects");
        }

        [Fact]
        public async Task POST_visit_to_store_caller_cannot_access_returns_401()
        {
            _factory.Reset(allowedStoreId: Guid.NewGuid(), UserId); // caller allowed a *different* store
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(VisitsTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                ScheduledForUtc = FrozenNow.AddDays(5),
                RequestedByUserId = UserId,
                Notes = (string?)null,
            };

            var response = await client.PostAsJsonAsync("/api/v1/visits/", body);

            // GlobalExceptionMiddleware maps UnauthorizedAccessException → 401
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }
}

// ----------------------------------------------------------------------
//  Test factory — swaps infra seam + auth for a deterministic test rig
// ----------------------------------------------------------------------

/// <summary>
/// <see cref="WebApplicationFactory{TEntryPoint}"/> derivation used by the
/// <see cref="VisitsEndpointTests.WiredHappyPath"/> tests.
/// </summary>
/// <remarks>
/// <para>Replaces:</para>
/// <list type="bullet">
///   <item><description>Authentication — a pass-through test scheme that mints a principal.</description></item>
///   <item><description><see cref="IUserContext"/> — in-memory stub reading from the factory's state.</description></item>
///   <item><description><see cref="IVisitRepository"/>, <see cref="IUnitOfWork"/>,
///   <see cref="IVisitCapacityService"/>, <see cref="IDanishHolidayService"/> — in-memory stubs.</description></item>
///   <item><description><see cref="IMessagePublisher"/> — capturing stub backing <see cref="Outbox"/>.</description></item>
///   <item><description><see cref="IClock"/> — frozen at 2026-04-21T08:00:00Z.</description></item>
/// </list>
/// </remarks>
public sealed class VisitsTestFactory : WebApplicationFactory<Program>
{
    public const string TestScheme = "IntegrationTest";
    private static readonly DateTimeOffset FrozenNow =
        new(2026, 04, 21, 08, 00, 00, TimeSpan.Zero);

    private Guid _allowedStoreId;
    private Guid _userId;

    public List<(string topic, object message)> Outbox { get; } = new();

    public void Reset(Guid allowedStoreId, Guid userId)
    {
        _allowedStoreId = allowedStoreId;
        _userId = userId;
        Outbox.Clear();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Environment.SetEnvironmentVariable("SQL_CONNECTION", null);
        Environment.SetEnvironmentVariable("REDIS_CONNECTION", null);
        Environment.SetEnvironmentVariable("SERVICEBUS_FQNS", null);

        builder.ConfigureTestServices(services =>
        {
            // ---- auth: replace the dual JwtBearer scheme with a test scheme ----
            services.AddAuthentication(defaultScheme: TestScheme)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestScheme, _ => { });

            services.PostConfigure<AuthenticationOptions>(opts =>
            {
                opts.DefaultAuthenticateScheme = TestScheme;
                opts.DefaultChallengeScheme = TestScheme;
                opts.DefaultScheme = TestScheme;
            });

            services.AddAuthorization(opts =>
            {
                opts.DefaultPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder(TestScheme)
                    .RequireAuthenticatedUser()
                    .Build();
                opts.FallbackPolicy = opts.DefaultPolicy;
                opts.AddPolicy(AuthRegistration.RequireStorePolicy, p => p
                    .AddAuthenticationSchemes(TestScheme).RequireAuthenticatedUser());
                opts.AddPolicy(AuthRegistration.RequireDrsStaffPolicy, p => p
                    .AddAuthenticationSchemes(TestScheme).RequireAuthenticatedUser());
                opts.AddPolicy(AuthRegistration.RequireKobmandOrAbovePolicy, p => p
                    .AddAuthenticationSchemes(TestScheme).RequireAuthenticatedUser());
            });

            // ---- ports: in-memory stubs ----
            services.RemoveAll<IUserContext>();
            services.AddScoped<IUserContext>(_ => new StubUserContext(
                userId: _userId,
                allowedStoreIds: new[] { _allowedStoreId.ToString() }));

            services.RemoveAll<IVisitRepository>();
            services.AddSingleton<IVisitRepository, InMemoryVisitRepository>();

            services.RemoveAll<IUnitOfWork>();
            services.AddSingleton<IUnitOfWork, NoopUnitOfWork>();

            services.RemoveAll<IVisitCapacityService>();
            services.AddSingleton<IVisitCapacityService>(new AlwaysHasCapacityService());

            services.RemoveAll<IDanishHolidayService>();
            services.AddSingleton<IDanishHolidayService>(new AlwaysBusinessDayService());

            services.RemoveAll<IMessagePublisher>();
            services.AddSingleton<IMessagePublisher>(new CapturingPublisher(Outbox));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(new FrozenClock(FrozenNow));
        });
    }

    // ---- stubs ----

    private sealed class StubUserContext : IUserContext
    {
        public StubUserContext(Guid userId, IReadOnlyList<string> allowedStoreIds)
        {
            UserId = userId.ToString();
            StoreIds = allowedStoreIds;
        }

        public string UserId { get; }
        public string? DisplayName => "Integration Test";
        public VoresPantRole Role => VoresPantRole.Kobmand;
        public string Persona => "store";
        public IReadOnlyList<string> StoreIds { get; }
        public string? ChainId => null;
        public bool IsDrsStaff => false;
        public bool IsAuthenticated => true;

        public bool CanAccessStore(string storeId) =>
            StoreIds.Contains(storeId, StringComparer.OrdinalIgnoreCase);
    }

    private sealed class InMemoryVisitRepository : IVisitRepository
    {
        private readonly Dictionary<Guid, Visit> _visits = new();

        public Task<Visit?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_visits.TryGetValue(id, out var v) ? v : null);

        public Task<IReadOnlyList<Visit>> GetForStoreByRangeAsync(
            Guid storeId, DateTimeOffset fromUtc, DateTimeOffset untilUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Visit>>(
                _visits.Values.Where(v =>
                    v.StoreId == storeId &&
                    v.ScheduledFor >= fromUtc &&
                    v.ScheduledFor < untilUtc).ToList());

        public Task<IReadOnlyList<Visit>> GetUpcomingForStoreAsync(
            Guid storeId, int windowDays, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Visit>>(
                _visits.Values.Where(v => v.StoreId == storeId).ToList());

        public Task<int> CountForStoreOnDayAsync(
            Guid storeId, DateTimeOffset dayStartUtc, CancellationToken ct = default) =>
            Task.FromResult(0);

        public Task<Guid> InsertAsync(
            Visit visit, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            var id = Guid.NewGuid();
            _visits[id] = visit;
            return Task.FromResult(id);
        }

        public Task<bool> UpdateAsync(
            Visit visit, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            _visits[visit.Id] = visit;
            return Task.FromResult(true);
        }
    }

    private sealed class NoopUnitOfWork : IUnitOfWork
    {
        public Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct = default) =>
            Task.FromResult<IUnitOfWorkScope>(new Scope());

        private sealed class Scope : IUnitOfWorkScope
        {
            public IDbConnection Connection { get; } = Substitute.For<IDbConnection>();
            public IDbTransaction Transaction { get; } = Substitute.For<IDbTransaction>();
            public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class AlwaysHasCapacityService : IVisitCapacityService
    {
        public Task<bool> HasCapacityAsync(Guid storeId, DateTimeOffset dayStartUtc, CancellationToken ct = default) =>
            Task.FromResult(true);
    }

    private sealed class AlwaysBusinessDayService : IDanishHolidayService
    {
        public Task<bool> IsHolidayAsync(DateOnly localDate, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<bool> IsBusinessDayAsync(DateOnly localDate, CancellationToken ct = default) =>
            Task.FromResult(true);
    }

    private sealed class CapturingPublisher : IMessagePublisher
    {
        private readonly List<(string topic, object message)> _sink;

        public CapturingPublisher(List<(string topic, object message)> sink) => _sink = sink;

        public Task EnqueueAsync<T>(
            string topic, T message, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
            where T : class
        {
            _sink.Add((topic, message));
            return Task.CompletedTask;
        }

        public Task PublishAsync<T>(string topic, T message, CancellationToken ct = default) where T : class
        {
            _sink.Add((topic, message));
            return Task.CompletedTask;
        }
    }

    private sealed class FrozenClock : IClock
    {
        public FrozenClock(DateTimeOffset frozenAt)
        {
            UtcNow = frozenAt;
            CopenhagenTz = TimeZoneInfo.Utc;
            CopenhagenNow = frozenAt;
        }

        public DateTimeOffset UtcNow { get; }
        public DateTimeOffset CopenhagenNow { get; }
        public TimeZoneInfo CopenhagenTz { get; }
    }
}

/// <summary>
/// Pass-through authentication handler used by <see cref="VisitsTestFactory"/>.
/// Always authenticates as a test user — the real authorisation is enforced by
/// <see cref="IUserContext.CanAccessStore"/> inside the visit handlers.
/// </summary>
internal sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : base(options, logger, encoder) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Only authenticate when the caller presents the expected test header;
        // anonymous requests still fall through to the 401 path.
        if (!Request.Headers.TryGetValue("Authorization", out var header) ||
            !header.ToString().StartsWith(VisitsTestFactory.TestScheme, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "integration-test-user"),
            new Claim("sub", "integration-test-user"),
            new Claim("name", "Integration Test"),
        };
        var identity = new ClaimsIdentity(claims, VisitsTestFactory.TestScheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, VisitsTestFactory.TestScheme);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

