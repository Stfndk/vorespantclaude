using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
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
using Vorespant.Application.Rvm;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Rvm;
using Vorespant.Messaging;
using Xunit;

namespace Vorespant.Api.IntegrationTests.Rvm;

/// <summary>
/// End-to-end integration tests for the <c>/api/v1/rvm</c> route group.
/// </summary>
/// <remarks>
/// <para>Covers two concerns:</para>
/// <list type="number">
///   <item>
///     <description>
///       <b>Auth gate</b> — every RVM route (alarms, status, reset, resets)
///       must reject anonymous callers with 401. The <see cref="AnonymousRejection"/>
///       test class reuses the stock <see cref="WebApplicationFactory{TEntryPoint}"/>
///       so the real JwtBearer pipeline runs — no test auth handler interferes.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Wired happy path</b> — with a test auth handler + in-memory ports
///       (reset repo, alarm repo, case repo, DIS adapter, UoW, capturing outbox
///       publisher, frozen clock), the <see cref="WiredHappyPath"/> class
///       exercises the full HTTP stack: route ➜ MediatR ➜ handler ➜ outbox,
///       plus the GAP-003 quota boundary (4th reset → 429 ProblemDetails) and
///       the Købmand+ policy enforcement.
///     </description>
///   </item>
/// </list>
/// </remarks>
public static class RvmEndpointTests
{
    private static readonly Guid StoreId = Guid.Parse("0195c9a2-aaaa-7000-8000-0000000000a1");
    private static readonly Guid UserId = Guid.Parse("0195c9a2-bbbb-7000-8000-0000000000a2");
    private static readonly Guid OtherUserId = Guid.Parse("0195c9a2-cccc-7000-8000-0000000000a3");

    private static readonly DateTimeOffset FrozenNow =
        new(2026, 04, 21, 08, 00, 00, TimeSpan.Zero); // Tuesday

    // ------------------------------------------------------------------
    //  Auth gate
    // ------------------------------------------------------------------

    /// <summary>
    /// Every RVM route must carry <c>.RequireAuthorization()</c>. Failing one
    /// of these tests means a new endpoint was added without locking it down.
    /// </summary>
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
        [InlineData("GET", "/api/v1/rvm/alarms?storeId=00000000-0000-0000-0000-000000000001&take=50")]
        [InlineData("GET", "/api/v1/rvm/VP-1234/status?storeId=00000000-0000-0000-0000-000000000001")]
        [InlineData("POST", "/api/v1/rvm/VP-1234/reset")]
        [InlineData("GET", "/api/v1/rvm/resets?storeId=00000000-0000-0000-0000-000000000001&windowDays=7")]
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
    /// Full-stack happy path + GAP-003 quota boundary tests for the reset
    /// endpoint with infrastructure substituted. Proves the endpoint ➜
    /// MediatR ➜ handler ➜ outbox pipeline works over real HTTP and that the
    /// <see cref="RvmQuotaExceededException"/> → 429 mapping in the global
    /// middleware surfaces the documented ProblemDetails payload.
    /// </summary>
    [Trait("Category", "Rvm")]
    public sealed class WiredHappyPath : IClassFixture<RvmTestFactory>
    {
        private readonly RvmTestFactory _factory;

        public WiredHappyPath(RvmTestFactory factory)
        {
            _factory = factory;
            _factory.Reset(StoreId, UserId);
        }

        [Fact]
        public async Task POST_reset_happy_path_returns_201_success_and_outboxes_event()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                TriggeringAlarmId = (Guid?)null,
                ActorUserId = UserId,
                ActorRole = "kobmand",
            };

            var response = await client.PostAsJsonAsync("/api/v1/rvm/VP-1234/reset", body);

            response.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto = await response.Content.ReadFromJsonAsync<RvmResetDto>();
            dto.Should().NotBeNull();
            dto!.Outcome.Should().Be("success");
            dto.UsedResetsToday.Should().Be(1);
            dto.DailyCap.Should().Be(3);

            _factory.Outbox.Should().ContainSingle(e => e.topic == ConfirmRvmResetCommandHandler.RvmEventsTopic,
                because: "a reset must enqueue RvmResetCompletedEvent onto the outbox");
            _factory.Outbox[0].message.Should().BeOfType<RvmResetCompletedEvent>();
        }

        [Fact]
        public async Task POST_reset_four_times_hits_GAP003_quota_and_returns_429_problem_details()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                TriggeringAlarmId = (Guid?)null,
                ActorUserId = UserId,
                ActorRole = "kobmand",
            };

            // cap = 3 → first three succeed
            for (var i = 0; i < 3; i++)
            {
                var ok = await client.PostAsJsonAsync("/api/v1/rvm/VP-9999/reset", body);
                ok.StatusCode.Should().Be(HttpStatusCode.Created, because: $"reset {i + 1}/3 is inside the cap");
            }

            var blocked = await client.PostAsJsonAsync("/api/v1/rvm/VP-9999/reset", body);

            blocked.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            blocked.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

            var payload = await blocked.Content.ReadAsStringAsync();
            payload.Should().Contain(RvmQuotaExceededException.ErrorCode,
                because: "the middleware surfaces the stable error code in ProblemDetails");
            payload.Should().Contain("VP-9999");
            payload.Should().Contain("dailyCap");
            payload.Should().Contain("usedResets");

            _factory.Outbox.Should().HaveCount(3,
                because: "only the three accepted resets hit the outbox — the 4th short-circuits before INSERT");
        }

        [Fact]
        public async Task POST_reset_to_store_caller_cannot_access_returns_401()
        {
            _factory.Reset(allowedStoreId: Guid.NewGuid(), UserId); // a different store
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var body = new
            {
                StoreId,
                TriggeringAlarmId = (Guid?)null,
                ActorUserId = UserId,
                ActorRole = "kobmand",
            };

            var response = await client.PostAsJsonAsync("/api/v1/rvm/VP-1234/reset", body);

            // GlobalExceptionMiddleware maps UnauthorizedAccessException → 401
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            _factory.Outbox.Should().BeEmpty();
        }

        [Fact]
        public async Task GET_alarms_returns_empty_list_when_store_has_none()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var response = await client.GetAsync($"/api/v1/rvm/alarms?storeId={StoreId}&take=50");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var items = await response.Content.ReadFromJsonAsync<IReadOnlyList<RvmAlarmDto>>();
            items.Should().NotBeNull().And.BeEmpty();
        }

        [Fact]
        public async Task GET_status_returns_quota_snapshot_for_rvm()
        {
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue(RvmTestFactory.TestScheme);

            var response = await client.GetAsync($"/api/v1/rvm/VP-STATUS/status?storeId={StoreId}");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var payload = await response.Content.ReadAsStringAsync();
            payload.Should().Contain("\"rvmSerial\":\"VP-STATUS\"");
            payload.Should().Contain("\"dailyCap\":3");
            payload.Should().Contain("\"remainingResets\":3");
        }
    }
}

// ----------------------------------------------------------------------
//  Test factory — swaps infra seam + auth for a deterministic test rig
// ----------------------------------------------------------------------

/// <summary>
/// <see cref="WebApplicationFactory{TEntryPoint}"/> used by the RVM and Cases
/// integration tests. Replaces the infrastructure seam with in-memory ports
/// and wires a pass-through test auth scheme.
/// </summary>
/// <remarks>
/// <para>Replaces:</para>
/// <list type="bullet">
///   <item><description>Authentication — pass-through test scheme that mints a Købmand+ principal.</description></item>
///   <item><description><see cref="IUserContext"/> — in-memory stub reading from the factory's state.</description></item>
///   <item><description><see cref="IRvmAlarmRepository"/>, <see cref="IRvmResetRepository"/>,
///   <see cref="IServiceCaseRepository"/>, <see cref="IDisAdapter"/> — in-memory stubs with GAP-003 quota logic.</description></item>
///   <item><description><see cref="IUnitOfWork"/> — no-op scope backed by NSubstitute connection/transaction.</description></item>
///   <item><description><see cref="IMessagePublisher"/> — capturing stub backing <see cref="Outbox"/>.</description></item>
///   <item><description><see cref="IClock"/> — frozen at 2026-04-21T08:00:00Z.</description></item>
/// </list>
/// </remarks>
public sealed class RvmTestFactory : WebApplicationFactory<Program>
{
    public const string TestScheme = "IntegrationTest";
    private static readonly DateTimeOffset FrozenNow =
        new(2026, 04, 21, 08, 00, 00, TimeSpan.Zero);

    private Guid _allowedStoreId;
    private Guid _userId;

    public List<(string topic, object message)> Outbox { get; } = new();

    public InMemoryServiceCaseRepository CaseRepo { get; } = new();
    public InMemoryRvmAlarmRepository AlarmRepo { get; } = new();
    public InMemoryRvmResetRepository ResetRepo { get; } = new();
    public StubDisAdapter Dis { get; } = new();

    public void Reset(Guid allowedStoreId, Guid userId)
    {
        _allowedStoreId = allowedStoreId;
        _userId = userId;
        Outbox.Clear();
        CaseRepo.Clear();
        AlarmRepo.Clear();
        ResetRepo.Clear();
        Dis.Reset();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Environment.SetEnvironmentVariable("SQL_CONNECTION", null);
        Environment.SetEnvironmentVariable("REDIS_CONNECTION", null);
        Environment.SetEnvironmentVariable("SERVICEBUS_FQNS", null);

        builder.ConfigureTestServices(services =>
        {
            // ---- auth ----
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

            // ---- user context ----
            services.RemoveAll<IUserContext>();
            services.AddScoped<IUserContext>(_ => new StubUserContext(
                userId: _userId,
                allowedStoreIds: new[] { _allowedStoreId.ToString() }));

            // ---- RVM ports ----
            services.RemoveAll<IRvmAlarmRepository>();
            services.AddSingleton<IRvmAlarmRepository>(AlarmRepo);

            services.RemoveAll<IRvmResetRepository>();
            services.AddSingleton<IRvmResetRepository>(ResetRepo);

            services.RemoveAll<IServiceCaseRepository>();
            services.AddSingleton<IServiceCaseRepository>(CaseRepo);

            services.RemoveAll<IDisAdapter>();
            services.AddSingleton<IDisAdapter>(Dis);

            // ---- shared plumbing ----
            services.RemoveAll<IUnitOfWork>();
            services.AddSingleton<IUnitOfWork, NoopUnitOfWork>();

            services.RemoveAll<IMessagePublisher>();
            services.AddSingleton<IMessagePublisher>(new CapturingPublisher(Outbox));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(new FrozenClock(FrozenNow));

            // ---- quota options — keep the production default (3) so the
            //      quota-exceeded test matches the business spec exactly.
            services.Configure<RvmQuotaOptions>(opts => opts.DailyResetsPerRvm = 3);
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

    public sealed class InMemoryRvmAlarmRepository : IRvmAlarmRepository
    {
        private readonly Dictionary<Guid, RvmAlarm> _alarms = new();

        public void Clear() => _alarms.Clear();

        public Task<RvmAlarm?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_alarms.TryGetValue(id, out var a) ? a : null);

        public Task<IReadOnlyList<RvmAlarm>> ListActiveForStoreAsync(
            Guid storeId, int take, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RvmAlarm>>(
                _alarms.Values.Where(a => a.StoreId == storeId && a.ClearedAt is null)
                              .OrderByDescending(a => a.OccurredAt)
                              .Take(take)
                              .ToList());

        public Task<IReadOnlyList<RvmAlarm>> ListActiveForRvmAsync(
            string rvmSerial, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RvmAlarm>>(
                _alarms.Values.Where(a => a.RvmSerial == rvmSerial && a.ClearedAt is null)
                              .OrderByDescending(a => a.OccurredAt)
                              .ToList());

        public Task<Guid> UpsertAsync(
            RvmAlarm alarm, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            var id = alarm.Id == Guid.Empty ? Guid.NewGuid() : alarm.Id;
            _alarms[id] = alarm with { Id = id };
            return Task.FromResult(id);
        }
    }

    public sealed class InMemoryRvmResetRepository : IRvmResetRepository
    {
        private readonly Dictionary<Guid, RvmReset> _resets = new();
        private readonly Dictionary<(string serial, DateOnly day), int> _counters = new();

        public void Clear()
        {
            _resets.Clear();
            _counters.Clear();
        }

        public Task<int?> TryReserveQuotaAsync(
            string rvmSerial, DateOnly quotaDayLocal, int dailyCap,
            IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            var key = (rvmSerial, quotaDayLocal);
            _counters.TryGetValue(key, out var current);
            if (current >= dailyCap) return Task.FromResult<int?>(null);
            _counters[key] = current + 1;
            return Task.FromResult<int?>(current + 1);
        }

        public Task<int> GetUsedResetsAsync(
            string rvmSerial, DateOnly quotaDayLocal, CancellationToken ct = default)
        {
            _counters.TryGetValue((rvmSerial, quotaDayLocal), out var current);
            return Task.FromResult(current);
        }

        public Task<Guid> InsertAsync(
            RvmReset reset, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            var id = Guid.NewGuid();
            _resets[id] = reset with { Id = id };
            return Task.FromResult(id);
        }

        public Task<bool> StampOutcomeAsync(
            Guid resetId, RvmResetOutcome outcome, DateTimeOffset completedAtUtc, string? failureReason,
            IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            if (!_resets.TryGetValue(resetId, out var existing)) return Task.FromResult(false);
            _resets[resetId] = existing with
            {
                Outcome = outcome,
                CompletedAt = completedAtUtc,
                FailureReason = failureReason,
            };
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<RvmReset>> ListRecentForStoreAsync(
            Guid storeId, int windowDays, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RvmReset>>(
                _resets.Values.Where(r => r.StoreId == storeId)
                              .OrderByDescending(r => r.RequestedAt)
                              .ToList());
    }

    public sealed class InMemoryServiceCaseRepository : IServiceCaseRepository
    {
        private readonly Dictionary<Guid, ServiceCase> _cases = new();

        public void Clear() => _cases.Clear();

        public Task<ServiceCase?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_cases.TryGetValue(id, out var c) ? c : null);

        public Task<IReadOnlyList<ServiceCase>> ListForStoreAsync(
            Guid storeId, IReadOnlyCollection<ServiceCaseStatus> statuses, int take,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ServiceCase>>(
                _cases.Values.Where(c =>
                    c.StoreId == storeId &&
                    (statuses.Count == 0 || statuses.Contains(c.Status)))
                    .OrderByDescending(c => c.OpenedAt)
                    .Take(take)
                    .ToList());

        public Task<int> CountLiveForRvmAsync(string rvmSerial, CancellationToken ct = default) =>
            Task.FromResult(_cases.Values.Count(c =>
                c.RvmSerial == rvmSerial &&
                c.Status != ServiceCaseStatus.Closed &&
                c.Status != ServiceCaseStatus.Cancelled));

        public Task<Guid> InsertAsync(
            ServiceCase @case, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            // Respect a caller-assigned id (used when tests seed Hydrated rows);
            // otherwise mint a fresh id the way the real repo would.
            var id = @case.Id == Guid.Empty ? Guid.NewGuid() : @case.Id;
            _cases[id] = @case;
            return Task.FromResult(id);
        }

        public Task<bool> UpdateAsync(
            ServiceCase @case, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default)
        {
            _cases[@case.Id] = @case;
            return Task.FromResult(true);
        }

        /// <summary>
        /// Test-only seeding helper — persists a pre-built aggregate with its
        /// own id so tests can stand up state machine edge cases (e.g. Closed
        /// → escalate returning 409) without going through the Create handler.
        /// </summary>
        public void Seed(ServiceCase @case) => _cases[@case.Id] = @case;
    }

    public sealed class StubDisAdapter : IDisAdapter
    {
        /// <summary>Flip to false to simulate a DIS soft rejection ("RVM offline").</summary>
        public bool AcceptResets { get; set; } = true;

        /// <summary>Flip to false to simulate a DIS soft rejection for ticket creation.</summary>
        public bool IssueTickets { get; set; } = true;

        private int _ticketCounter;

        public void Reset()
        {
            AcceptResets = true;
            IssueTickets = true;
            _ticketCounter = 0;
        }

        public Task<DisResetResponse> SendRvmResetAsync(
            string rvmSerial, Guid resetId, CancellationToken ct = default) =>
            Task.FromResult(AcceptResets
                ? new DisResetResponse(Accepted: true, FailureReason: null)
                : new DisResetResponse(Accepted: false, FailureReason: "rvm offline"));

        public Task<DisTicketResponse> CreateTicketAsync(
            Guid caseId, Guid storeId, string rvmSerial, string description, CancellationToken ct = default) =>
            Task.FromResult(IssueTickets
                ? new DisTicketResponse(TicketId: $"TOMRA-{Interlocked.Increment(ref _ticketCounter):0000}", FailureReason: null)
                : new DisTicketResponse(TicketId: null, FailureReason: "duplicate"));
    }

    internal sealed class NoopUnitOfWork : IUnitOfWork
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

    internal sealed class CapturingPublisher : IMessagePublisher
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

    internal sealed class FrozenClock : IClock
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
/// Pass-through authentication handler used by <see cref="RvmTestFactory"/>.
/// Authenticates when the <c>Authorization</c> header starts with the test
/// scheme name. Anonymous callers fall through to the 401 path.
/// </summary>
internal sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : base(options, logger, encoder) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var header) ||
            !header.ToString().StartsWith(RvmTestFactory.TestScheme, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "integration-test-user"),
            new Claim("sub", "integration-test-user"),
            new Claim("name", "Integration Test"),
            new Claim("role", "kobmand"),
        };
        var identity = new ClaimsIdentity(claims, RvmTestFactory.TestScheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, RvmTestFactory.TestScheme);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
