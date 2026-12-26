using System.Text.Json;
using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static class NativeReviewChecks
{
    // One disposable PostgreSQL instance; real CRM/Portal migrations and
    // existing runtime role. The fixture supplies the upstream authenticated
    // customer-access and order observations, not a new product authority.
    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync(ct);
            await using var setup = new NpgsqlCommand("""
                -- Match the bootstrap attributes. No password or runtime
                -- connection is provisioned by this isolated SET ROLE fixture.
                CREATE ROLE craftos_host_runtime LOGIN NOINHERIT PASSWORD NULL;
                CREATE ROLE craftos_crm_owner NOLOGIN;
                CREATE ROLE craftos_portal_owner NOLOGIN NOINHERIT;
                CREATE ROLE craftos_host_migrator LOGIN NOINHERIT PASSWORD NULL;
                GRANT craftos_portal_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
                CREATE SCHEMA crm AUTHORIZATION craftos_crm_owner;
                CREATE SCHEMA portal AUTHORIZATION craftos_portal_owner;
                GRANT USAGE ON SCHEMA crm, portal TO craftos_host_runtime;
                ALTER DEFAULT PRIVILEGES FOR ROLE craftos_portal_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
                SET ROLE craftos_crm_owner;
                """, connection);
            await setup.ExecuteNonQueryAsync(ct);
            var crmOptions = new DbContextOptionsBuilder<CrmDbContext>();
            CrmDbContext.Configure(crmOptions, connection);
            await using var crmMigration = new CrmDbContext(crmOptions.Options);
            Assert.False(crmMigration.Database.HasPendingModelChanges());
            await crmMigration.Database.MigrateAsync(ct);
            await crmMigration.Database.MigrateAsync(ct);
            await crmMigration.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_portal_owner", ct);

            var portalOptions = new DbContextOptionsBuilder<CustomerPortalDbContext>();
            CustomerPortalDbContext.Configure(portalOptions, connection);
            await using var portalMigration = new CustomerPortalDbContext(portalOptions.Options);
            Assert.False(portalMigration.Database.HasPendingModelChanges());
            await portalMigration.Database.MigrateAsync(ct);
            await portalMigration.Database.MigrateAsync(ct);
            await portalMigration.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        }

        // Separate connections for the real CRM link transaction and the
        // nested, independently scoped Portal results transaction.
        var crmOpts = new DbContextOptionsBuilder<CrmDbContext>();
        CrmDbContext.Configure(crmOpts, connectionString);
        await using var crm = new CrmDbContext(crmOpts.Options);
        await crm.Database.OpenConnectionAsync(ct);
        await crm.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        var portalOpts = new DbContextOptionsBuilder<CustomerPortalDbContext>();
        CustomerPortalDbContext.Configure(portalOpts, connectionString);
        await using var portal = new CustomerPortalDbContext(portalOpts.Options);
        await portal.Database.OpenConnectionAsync(ct);
        await portal.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        await new Fixture(crm, portal).Exercise(ct);
    }

    private sealed class Fixture : ICustomerAccess, ICreditAdapter, IPortalPrincipal, IOrderRegister
    {
        private readonly Guid _tenantA = Guid.NewGuid(), _tenantB = Guid.NewGuid();
        private readonly Guid _companyA = Guid.NewGuid(), _companyB = Guid.NewGuid(), _companyOtherTenant = Guid.NewGuid();
        private readonly Guid _actor = Guid.NewGuid(), _memberA = Guid.NewGuid(), _memberB = Guid.NewGuid();
        private readonly HashSet<Guid> _users = [];
        private readonly Dictionary<(Guid Tenant, Guid Customer, Guid Order), OrderEntry> _orders = [];
        private readonly CustomerService _customers;
        private readonly CaseService _cases;
        private readonly CustomerPortalDbContext _portal;
        private Guid _sessionUser;
        private Guid? _overrideActor, _overrideMember;
        private bool _readCustomers = true, _readFeedback = true, _readOrders = true, _editCustomers = true;
        private bool _companyAVisible = true, _duplicateCompanyA, _orderReadsAllowed = true;
        private int _orderReads;
        private static readonly DateTime FixedTime = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        internal Fixture(CrmDbContext crm, CustomerPortalDbContext portal)
        {
            _customers = new CustomerService(crm, this, this);
            _portal = portal;
            // Documents/printer are deliberately unavailable to these paths.
            _cases = new CaseService(portal, this, _customers, this, null!, null!);
        }

        public Task<T> WithAccess<T>(Guid tenantId, Func<CustomerScope, Task<T>> action, CancellationToken ct)
        {
            // Models the existing upstream ReadCustomers gate. Production
            // CustomerAccess checks that permission before supplying a scope.
            if (!_readCustomers || (tenantId != _tenantA && tenantId != _tenantB))
                throw new CustomerException(CustomerError.Forbidden);
            var activity = JsonSerializer.Deserialize<ActivityRights>("{}")! with
            { ReadFeedback = _readFeedback, ReadOrders = _readOrders, ShareCase = true };
            CustomerCompany[] companies = tenantId == _tenantB ? [new(_companyOtherTenant, "Synthetisch C")] :
                _duplicateCompanyA ? [new(_companyA, "Synthetisch A"), new(_companyA, "Synthetisch A")] :
                _companyAVisible ? [new(_companyA, "Synthetisch A"), new(_companyB, "Synthetisch B")] :
                [new(_companyB, "Synthetisch B")];
            var rights = new CustomerRights(_editCustomers, false, false, false, false,
                new(false, false, false, false), activity);
            return action(new(tenantId, _overrideActor ?? _actor,
                _overrideMember ?? (tenantId == _tenantA ? _memberA : _memberB), rights, companies, false));
        }

        public bool Available => false;
        public Task<CheckReceipt> Send(TestQuery query, CancellationToken ct) => throw new InvalidOperationException();
        public Guid SessionUser => _sessionUser;
        public Task<bool> IsEnabled(Guid userId, CancellationToken ct) => Task.FromResult(_users.Contains(userId));
        public Task<OrderEntry> Register(Guid tenantId, Guid customerId, RegisterOrder input, CancellationToken ct) =>
            throw new InvalidOperationException();
        public Task<OrderHistory> History(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, CancellationToken ct) =>
            throw new InvalidOperationException();
        public Task<OrderEntry> Read(Guid tenantId, Guid customerId, Guid id, CancellationToken ct)
        {
            _orderReads++;
            if (!_orderReadsAllowed) throw new InvalidOperationException();
            return Task.FromResult(_orders.TryGetValue((tenantId, customerId, id), out var order)
                ? order : throw new CustomerException(CustomerError.NotFound));
        }

        private async Task<Guid> Customer(Guid tenant, string number, CancellationToken ct) =>
            (await _customers.Create(tenant, Guid.NewGuid(), new(number, "private", "Synthetischer Kunde", null), ct)).Customer.Id;

        private Guid Order(Guid tenant, Guid customer, Guid company)
        {
            var id = Guid.NewGuid();
            _orders.Add((tenant, customer, id), new(id, customer, company, "SYNTH", "Synthetischer Auftrag", FixedTime));
            return id;
        }

        private async Task<CaseLink> Share(Guid tenant, Guid customer, Guid order, CancellationToken ct, Guid? recipient = null)
        {
            var user = recipient ?? Guid.NewGuid();
            _users.Add(user);
            return await _cases.Share(tenant, customer, order, new(user, "Synthetische Freigabe"), ct);
        }

        private async Task Rate(Guid tenant, CaseLink grant, int score, CancellationToken ct)
        {
            _sessionUser = grant.UserId;
            await _cases.Rate(tenant, grant.Id, new(score, "SYNTH-COMMENT"), ct);
        }

        private async Task<CaseLink> Submit(Guid tenant, Guid customer, Guid order, int score, CancellationToken ct)
        {
            var grant = await Share(tenant, customer, order, ct);
            await Rate(tenant, grant, score, ct);
            return grant;
        }

        private async Task FixedRating(Guid tenant, CaseLink grant, DateTime at, CancellationToken ct)
        {
            // Deliberately equal database timestamps in a synthetic fixture.
            // Existing runtime INSERT/RLS in own mode is exercised; no new
            // role/grant, production clock override or actual customer data.
            await CaseService.InTransaction(_portal, tenant, grant.UserId, "own", [], async () =>
            {
                _portal.Add(new CaseRating(tenant, grant.Id, 4, "SYNTH-FIXED-COMMENT", at));
                await _portal.SaveChangesAsync(ct);
                return true;
            }, ct, grant.Id);
        }

        private static async Task Refused(CustomerError expected, Func<Task> action) =>
            Assert.Equal(expected, (await Assert.ThrowsAsync<CustomerException>(action)).Error);

        internal async Task Exercise(CancellationToken ct)
        {
            var customerA = await Customer(_tenantA, "SYNTH-A", ct);
            var otherCustomerA = await Customer(_tenantA, "SYNTH-B", ct);
            var customerB = await Customer(_tenantB, "SYNTH-C", ct);
            var orderA = Order(_tenantA, customerA, _companyA);
            var orderA2 = Order(_tenantA, customerA, _companyA);
            var orderB = Order(_tenantA, customerA, _companyB);
            var orderOtherCustomer = Order(_tenantA, otherCustomerA, _companyA);
            var orderOtherTenant = Order(_tenantB, customerB, _companyOtherTenant);

            var empty = await _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, null, ct);
            Assert.Equal(0L, empty.Count);
            Assert.Empty(empty.Items);
            Assert.Null(empty.Next);

            var original = await Submit(_tenantA, customerA, orderA, 5, ct);
            await _cases.Revoke(_tenantA, customerA, orderA, original.Id, ct);
            _sessionUser = original.UserId;
            Assert.Empty((await _cases.List(_tenantA, null, ct)).Items);
            await Refused(CustomerError.NotFound, () => _cases.Rate(_tenantA, original.Id, new(5, null), ct));
            var reshared = await Share(_tenantA, customerA, orderA, ct, original.UserId);
            await Rate(_tenantA, reshared, 5, ct);
            Assert.True(reshared.Id != original.Id);
            Assert.Equal(reshared.Id, Assert.Single((await _cases.List(_tenantA, null, ct)).Items).Id);
            await Refused(CustomerError.Conflict, () => Rate(_tenantA, reshared, 5, ct));

            var twin1 = await Share(_tenantA, customerA, orderA, ct);
            var twin2 = await Share(_tenantA, customerA, orderA, ct);
            var equalTime = (twin1.SharedAt > twin2.SharedAt ? twin1.SharedAt : twin2.SharedAt).AddTicks(10);
            await FixedRating(_tenantA, twin1, equalTime, ct);
            await FixedRating(_tenantA, twin2, equalTime, ct);
            for (var index = 0; index < 22; index++)
                await Submit(_tenantA, customerA, orderA2, 3, ct);
            await Submit(_tenantA, customerA, orderB, 2, ct);
            await Submit(_tenantA, otherCustomerA, orderOtherCustomer, 4, ct);
            await Submit(_tenantB, customerB, orderOtherTenant, 1, ct);

            // No per-order lookup in the historical native read path.
            var reads = _orderReads;
            _orderReadsAllowed = false;
            _editCustomers = false;
            var oldResults = await _cases.Results(_tenantA, customerA, null, ct);
            Assert.Equal(27L, oldResults.Count);
            Assert.Equal(86L, oldResults.Stars);
            Assert.NotNull(oldResults.Next);
            Assert.True(oldResults.Items.All(row => row.Comment is "SYNTH-COMMENT" or "SYNTH-FIXED-COMMENT"));

            var first = await _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, null, ct);
            Assert.Equal(26L, first.Count);
            Assert.Equal(25, first.Items.Length);
            var cursor = first.Next ?? throw new InvalidOperationException();
            var second = await _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, cursor, ct);
            Assert.Equal(26L, second.Count);
            Assert.Single(second.Items);
            Assert.Null(second.Next);
            var rows = first.Items.AddRange(second.Items);
            Assert.Equal(26, rows.Select(row => row.Key).Distinct().Count());
            Assert.Equal(84, rows.Sum(row => row.Score));
            Assert.True(rows.All(row => row.OrderId == orderA || row.OrderId == orderA2));
            Assert.All(rows, row => Assert.Equal(NativeReviewOrigin.AccountSession, row.Origin));
            // The future channel is represented without author identity but is
            // deliberately impossible in the inert reader. No database guard is
            // disabled to fabricate a link rating in this fixture.
            Assert.Equal(NativeReviewOrigin.AccountSession, NativeReviewOriginRules.FromInertStorage("account-session"));
            Assert.NotEqual(NativeReviewOrigin.AccountSession, NativeReviewOrigin.FeedbackLink);
            foreach (var invalid in new string?[] { null, "", "feedback-link", "ACCOUNT-SESSION", "account-session ", "unknown" })
            {
                var denied = Assert.Throws<CustomerException>(() => { _ = NativeReviewOriginRules.FromInertStorage(invalid); });
                Assert.Equal(CustomerError.Conflict, denied.Error);
            }
            var invalidRow = Assert.Throws<CustomerException>(() =>
            {
                _ = new NativeReviewRow(rows[0].Key, rows[0].OrderId, rows[0].Score, rows[0].SubmittedAtUtc,
                    NativeReviewOrigin.FeedbackLink);
            });
            Assert.Equal(CustomerError.Conflict, invalidRow.Error);

            // Historical revoked rating and re-share remain separate, even
            // the two rows with identical order, score and timestamp.
            var originalKey = new NativeReviewKey(_tenantA, customerA, _companyA, original.Id);
            var resharedKey = new NativeReviewKey(_tenantA, customerA, _companyA, reshared.Id);
            Assert.NotEqual(originalKey, resharedKey);
            Assert.Contains(rows, row => row.Key.Equals(originalKey));
            Assert.Contains(rows, row => row.Key.Equals(resharedKey));
            var twins = rows.Where(row => row.OrderId == orderA && row.Score == 4 && row.SubmittedAtUtc == equalTime).ToArray();
            Assert.Equal(2, twins.Length);
            Assert.NotEqual(twins[0].Key, twins[1].Key);
            Assert.Contains(twins, row => row.Key.Equals(new NativeReviewKey(_tenantA, customerA, _companyA, twin1.Id)));
            Assert.Contains(twins, row => row.Key.Equals(new NativeReviewKey(_tenantA, customerA, _companyA, twin2.Id)));
            Assert.NotEqual(originalKey, new NativeReviewKey(_tenantB, customerA, _companyA, original.Id));
            Assert.NotEqual(originalKey, new NativeReviewKey(_tenantA, otherCustomerA, _companyA, original.Id));
            Assert.NotEqual(originalKey, new NativeReviewKey(_tenantA, customerA, _companyB, original.Id));

            var again = await _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, null, ct);
            Assert.Equal(first.Items.Select(row => row.Key), again.Items.Select(row => row.Key));
            Assert.Equal(first.Items.Select(row => row.Key.GetHashCode()), again.Items.Select(row => row.Key.GetHashCode()));
            Assert.True(first.Items.Select(row => row.SubmittedAtUtc).SequenceEqual(again.Items.Select(row => row.SubmittedAtUtc)));
            Assert.Equal(first.Items.Select(row => row.Origin), again.Items.Select(row => row.Origin));
            var publicJson = JsonSerializer.SerializeToElement(oldResults, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.Equal(new[] { "count", "items", "next", "stars" },
                publicJson.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal(new[] { "comment", "companyId", "orderId", "score", "submittedAt" },
                publicJson.GetProperty("items")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());

            // No regular JSON DTO/diagnostic exposes the internal source key,
            // cursor, scope, rating text or even the internal row.
            Assert.Equal("{}", JsonSerializer.Serialize(first));
            Assert.Equal("{}", JsonSerializer.Serialize(cursor));
            Assert.Equal("{}", JsonSerializer.Serialize(first.Items[0]));
            Assert.Equal("{}", JsonSerializer.Serialize(first.Items[0].Key));
            Assert.Equal("NativeReviewPage", first.ToString());
            Assert.Equal("NativeReviewCursor", cursor.ToString());
            Assert.Equal("NativeReviewRow", first.Items[0].ToString());
            Assert.Equal("NativeReviewKey", first.Items[0].Key.ToString());

            var companyB = await _cases.ReadNativeReviewPage(_tenantA, customerA, _companyB, null, ct);
            Assert.Equal(1L, companyB.Count);
            Assert.Equal(orderB, Assert.Single(companyB.Items).OrderId);
            Assert.Equal(NativeReviewOrigin.AccountSession, companyB.Items[0].Origin);
            var otherCustomer = await _cases.ReadNativeReviewPage(_tenantA, otherCustomerA, _companyA, null, ct);
            Assert.Equal(1L, otherCustomer.Count);
            Assert.Equal(orderOtherCustomer, Assert.Single(otherCustomer.Items).OrderId);
            Assert.Equal(NativeReviewOrigin.AccountSession, otherCustomer.Items[0].Origin);
            var otherTenant = await _cases.ReadNativeReviewPage(_tenantB, customerB, _companyOtherTenant, null, ct);
            Assert.Equal(1L, otherTenant.Count);
            Assert.Equal(orderOtherTenant, Assert.Single(otherTenant.Items).OrderId);
            Assert.Equal(NativeReviewOrigin.AccountSession, otherTenant.Items[0].Origin);
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyB, cursor, ct));
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantA, otherCustomerA, _companyA, cursor, ct));
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantB, customerB, _companyOtherTenant, cursor, ct));
            await Refused(CustomerError.NotFound, () => _cases.ReadNativeReviewPage(_tenantB, customerA, _companyOtherTenant, null, ct));
            await Refused(CustomerError.Forbidden, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyOtherTenant, null, ct));
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(Guid.Empty, customerA, _companyA, null, ct));
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantA, Guid.Empty, _companyA, null, ct));
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantA, customerA, Guid.Empty, null, ct));
            var invalidCursor = new NativeReviewCursor(_tenantA, customerA, _companyA, _actor, _memberA, Guid.Empty);
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, invalidCursor, ct));

            // Current authorization precedes cursor use on every read.
            _companyAVisible = false;
            await Refused(CustomerError.Forbidden, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, cursor, ct));
            Assert.Equal(1L, (await _cases.Results(_tenantA, customerA, null, ct)).Count);
            _companyAVisible = true;
            _duplicateCompanyA = true;
            await Refused(CustomerError.Forbidden, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, null, ct));
            _duplicateCompanyA = false;
            _readCustomers = false;
            await Refused(CustomerError.Forbidden, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, cursor, ct));
            _readCustomers = true;
            _readFeedback = false;
            await Refused(CustomerError.Forbidden, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, cursor, ct));
            _readFeedback = true;
            _readOrders = false;
            await Refused(CustomerError.Forbidden, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, cursor, ct));
            _readOrders = true;
            _overrideActor = Guid.NewGuid();
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, cursor, ct));
            var freshActor = await _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, null, ct);
            Assert.Equal(first.Items.Select(row => row.Key), freshActor.Items.Select(row => row.Key));
            Assert.All(freshActor.Items, row => Assert.Equal(NativeReviewOrigin.AccountSession, row.Origin));
            _overrideActor = null;
            _overrideMember = Guid.NewGuid();
            await Refused(CustomerError.Invalid, () => _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, cursor, ct));
            _overrideMember = null;

            // Existing Results and history stay unchanged; no additional
            // order lookup, source write or unscoped RLS visibility.
            var publicAgain = await _cases.Results(_tenantA, customerA, null, ct);
            Assert.Equal(oldResults.Count, publicAgain.Count);
            Assert.Equal(oldResults.Stars, publicAgain.Stars);
            Assert.Equal(oldResults.Next, publicAgain.Next);
            Assert.Equal(oldResults.Items, publicAgain.Items);
            Assert.Equal(reads, _orderReads);
            Assert.Equal(0, await _portal.Set<CaseGrant>().CountAsync(ct));
            Assert.Equal(0, await _portal.Set<CaseRating>().CountAsync(ct));
            _editCustomers = true;
            await _customers.SetArchived(_tenantA, customerA, 1, true, ct);
            _editCustomers = false;
            var archived = await _cases.ReadNativeReviewPage(_tenantA, customerA, _companyA, null, ct);
            Assert.Equal(26L, archived.Count);
            Assert.Equal(first.Items.Select(row => row.Key), archived.Items.Select(row => row.Key));
            Assert.All(archived.Items, row => Assert.Equal(NativeReviewOrigin.AccountSession, row.Origin));
        }
    }
}
