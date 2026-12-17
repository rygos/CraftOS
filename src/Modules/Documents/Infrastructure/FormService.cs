using System.Globalization;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

public sealed class FormService(DocumentsDbContext db, ITenantGate gate, IFormSources companies,
    IFormRules rules, IPdfPrinter printer, TimeProvider time) : IForms
{
    private Task<T> Scope<T>(Guid tenant, Guid company, string operation, Func<ModuleActor, Task<T>> action,
        CancellationToken ct) =>
        db.RunScoped(gate, tenant, operation, a => company != Guid.Empty && a.Can("documents.templates.read") &&
            (operation switch
            {
                "forms.publish" => a.Owner,
                "forms.print" => a.Can("documents.templates.print"),
                "forms.view" => true,
                _ => false
            }), async actor =>
            {
                var admin = actor.Owner ? "yes" : "no";
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.company_id', {company.ToString()}, true),
                           set_config('craftos.forms_owner', {admin}, true)
                    """, ct);
                return await action(actor);
            }, ct);

    private async Task<FormSource> Source(Guid tenant, Guid company, string operation, Guid? header, CancellationToken ct)
    {
        await Scope(tenant, company, operation, _ => Task.FromResult(true), ct);
        var source = await companies.Company(tenant, company, header, ct);
        if (source.Id != company) throw Missing();
        if (operation != "forms.view" && !source.Enabled) throw Forbidden();
        return source;
    }

    private IQueryable<FormEdition> Editions(Guid tenant, Guid company) =>
        db.Set<FormEdition>().AsNoTracking().Where(e => e.TenantId == tenant && e.CompanyId == company);

    private IQueryable<FormField> Fields(Guid tenant, Guid company) =>
        db.Set<FormField>().AsNoTracking().Where(f => f.TenantId == tenant && f.CompanyId == company);

    private async Task<FieldOption[]> Options(ModuleActor actor, Guid company, CancellationToken ct)
    {
        var fields = Fields(actor.TenantId, company);
        var owner = actor.Owner;
        var restricted = actor.Can("documents.templates.fields");
        // Resolve the latest edition before checking visibility. A withdrawal must suppress earlier values.
        return await fields.Where(f => !fields.Any(other => other.Code == f.Code && other.Edition > f.Edition))
            .Where(f => owner || f.Access == "released" || restricted && f.Access == "restricted")
            .OrderBy(f => f.Code).Select(f => new FieldOption(f.Code, f.Edition, f.Label, f.Value, f.Access))
            .ToArrayAsync(ct);
    }

    private static Dictionary<string, string> Available(FormSource source, FieldOption[] fields)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal) { ["firma"] = source.Name };
        if (!string.IsNullOrWhiteSpace(source.LegalForm)) data["rechtsform"] = source.LegalForm;
        if (!string.IsNullOrWhiteSpace(source.Seat)) data["sitz"] = source.Seat;
        foreach (var field in fields.Where(f => f.Access is "released" or "restricted"))
            data["feld." + field.Code] = field.Value;
        return data;
    }

    private FormDetails Details(FormEdition item, IReadOnlyDictionary<string, string> data)
    {
        var variables = rules.Variables(item.Body);
        var permitted = variables.All(key => key is "empfaenger" or "datum" or "betreff" or "text" || data.ContainsKey(key));
        return new(item.Id, item.Edition, item.Name, item.LetterheadId, item.Brand, item.Color, item.Body,
            variables.Contains("text"), permitted, item.Logo);
    }

    public async Task<FormPage> List(Guid tenantId, Guid companyId, Guid? after, CancellationToken ct)
    {
        var company = await Source(tenantId, companyId, "forms.view", null, ct);
        return await Scope(tenantId, companyId, "forms.view", async actor =>
        {
            if (!company.Enabled) return new FormPage(false, actor.Owner, false, [], null, [], []);
            var fields = await Options(actor, companyId, ct);
            var data = Available(company, fields);
            var items = new List<FormSummary>();
            var editions = Editions(tenantId, companyId);
            var current = editions.Where(e => !editions.Any(other => other.Id == e.Id && other.Edition > e.Edition));
            while (items.Count <= 25)
            {
                var query = after is Guid cursor ? current.Where(e => e.Id.CompareTo(cursor) > 0) : current;
                var batch = await query.OrderBy(e => e.Id).Take(32).ToArrayAsync(ct);
                foreach (var item in batch)
                {
                    var detail = Details(item, data);
                    if (actor.Owner || detail.Available)
                        items.Add(new(item.Id, item.Edition, item.Name, item.Brand, item.Color, detail.Available));
                    if (items.Count > 25) break;
                }
                if (batch.Length < 32) break;
                after = batch[^1].Id;
            }
            return new FormPage(true, actor.Owner, actor.Can("documents.templates.print"), items.Take(25).ToArray(),
                items.Count > 25 ? items[24].Id : null, actor.Owner ? company.Headers : [], actor.Owner ? fields : []);
        }, ct);
    }

    private async Task<FormEdition> Current(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        await Editions(tenant, company).Where(e => e.Id == id).OrderByDescending(e => e.Edition)
            .FirstOrDefaultAsync(ct) ?? throw Missing();

    public async Task<FormDetails> Read(Guid tenantId, Guid companyId, Guid id, CancellationToken ct)
    {
        var company = await Source(tenantId, companyId, "forms.view", null, ct);
        if (!company.Enabled) throw Forbidden();
        return await Scope(tenantId, companyId, "forms.view", async actor =>
        {
            var item = await Current(tenantId, companyId, id, ct);
            var detail = Details(item, Available(company, await Options(actor, companyId, ct)));
            return actor.Owner || detail.Available ? detail : throw Missing();
        }, ct);
    }

    internal static string Clean(string? value, int limit, int lines = 1)
    {
        var text = value?.Replace("\r\n", "\n");
        if (string.IsNullOrWhiteSpace(text) || text.Length > limit || text.Count(c => c == '\n') >= lines ||
            text.Any(c => char.IsControl(c) && c != '\n' || char.GetUnicodeCategory(c) == UnicodeCategory.Format))
            throw Invalid();
        return text.Trim().Normalize();
    }

    public async Task<FieldOption> Field(Guid tenantId, Guid companyId, PublishField input, CancellationToken ct)
    {
        var code = Clean(input.Code, 30).ToUpperInvariant();
        if (!char.IsAsciiLetterUpper(code[0]) || code.Any(c => !char.IsAsciiLetterUpper(c) && !char.IsAsciiDigit(c) && c != '_')
            || input.Access is not ("released" or "restricted" or "blocked") || input.Edition < 0) throw Invalid();
        var label = Clean(input.Label, 80);
        var value = Clean(input.Value, 240);
        await Source(tenantId, companyId, "forms.publish", null, ct);
        return await Scope(tenantId, companyId, "forms.publish", async actor =>
        {
            var fields = Fields(tenantId, companyId);
            var prior = await fields.Where(f => f.Code == code).MaxAsync(f => (long?)f.Edition, ct) ?? 0;
            if (prior != input.Edition || prior == 0 && await fields.Select(f => f.Code).Distinct().CountAsync(ct) >= 128)
                throw Conflict();
            var edition = checked(prior + 1);
            db.Add(new FormField(tenantId, companyId, code, edition, label, value, input.Access,
                actor.UserId, time.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(ct);
            return new FieldOption(code, edition, label, value, input.Access);
        }, ct);
    }

    public async Task<FormDetails> Publish(Guid tenantId, Guid companyId, PublishForm input, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || input.Edition < 0 || input.Id.HasValue != (input.Edition > 0) ||
            input.LetterheadId == Guid.Empty || input.Color is not ("teal" or "blue" or "brick" or "graphite")) throw Invalid();
        var name = Clean(input.Name, 100);
        var brand = Clean(input.Brand, 48);
        var body = Clean(input.Body, 6000, 100);
        if (input.Logo is { } pixels && (pixels.Length != 92160 ||
            pixels.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/')))) throw Invalid();
        var company = await Source(tenantId, companyId, "forms.publish", input.LetterheadId, ct);
        if (!company.Headers.Any(h => h.Id == input.LetterheadId)) throw Missing();
        return await Scope(tenantId, companyId, "forms.publish", async actor =>
        {
            if (input.Id is Guid id && (await Current(tenantId, companyId, id, ct)).Edition != input.Edition)
                throw Conflict();
            var item = new FormEdition(tenantId, companyId, input.Id ?? Guid.CreateVersion7(), checked(input.Edition + 1),
                name, input.LetterheadId, brand, input.Color, body, input.Logo, actor.UserId, time.GetUtcNow().UtcDateTime);
            var detail = Details(item, Available(company, await Options(actor, companyId, ct)));
            if (!detail.Available) throw Invalid();
            db.Add(item);
            await db.SaveChangesAsync(ct);
            return detail;
        }, ct);
    }

    private async Task<PrintedPage> Compose(Guid tenantId, Guid companyId, Guid id, PrintForm input,
        CancellationToken ct, bool forQuote = false, bool english = false)
    {
        var selected = await Scope(tenantId, companyId, "forms.print", _ => Current(tenantId, companyId, id, ct), ct);
        var company = await companies.Company(tenantId, companyId, selected.LetterheadId, ct);
        if (company.Id != companyId || !company.Enabled) throw Forbidden();
        var header = company.Headers.SingleOrDefault(h => h.Id == selected.LetterheadId) ?? throw Missing();
        return await Scope(tenantId, companyId, "forms.print", async actor =>
        {
            var item = await Current(tenantId, companyId, id, ct);
            if (item.Edition != selected.Edition) throw Conflict();
            var fields = await Options(actor, companyId, ct);
            var data = Available(company, forQuote ? fields.Where(f => f.Access == "released").ToArray() : fields);
            var detail = Details(item, data);
            if (!detail.Available) throw Missing();
            if (item.Edition != input.Edition) throw Conflict();
            if (input.Date.Year < 1900) throw Invalid();
            data["datum"] = input.Date.ToString(english ? "dd MMM yyyy" : "dd.MM.yyyy", CultureInfo.InvariantCulture);
            data["empfaenger"] = Clean(input.Recipient, 420, 6);
            data["betreff"] = Clean(input.Subject, 140);
            if (detail.NeedsMessage) data["text"] = Clean(input.Message, 6000, 120);
            else if (!string.IsNullOrEmpty(input.Message)) throw Invalid();
            var content = rules.Resolve(item.Body, data);
            return new PrintedPage(company.Name, header.Lines, item.Brand, item.Color,
                data["empfaenger"], data["betreff"], input.Date, content, item.Logo);
        }, ct);
    }

    public async Task CheckQuoteEdition(Guid tenantId, Guid companyId, Guid id, long edition, CancellationToken ct)
    {
        var company = await Source(tenantId, companyId, "forms.view", null, ct);
        if (!company.Enabled) throw Forbidden();
        await Scope(tenantId, companyId, "forms.view", async actor =>
        {
            var item = await Editions(tenantId, companyId).SingleOrDefaultAsync(e =>
                e.Id == id && e.Edition == edition, ct) ?? throw Missing();
            var fields = (await Options(actor, companyId, ct)).Where(f => f.Access == "released").ToArray();
            if (!Details(item, Available(company, fields)).Available) throw Missing();
            return true;
        }, ct);
    }

    public Task<PrintedPage> PrepareQuote(Guid tenantId, Guid companyId, Guid id, PrintForm input,
        bool english, CancellationToken ct) =>
        Compose(tenantId, companyId, id, input, ct, forQuote: true, english: english);

    public async Task<DocumentContent> Print(Guid tenantId, Guid companyId, Guid id, PrintForm input, CancellationToken ct)
    {
        var page = await Compose(tenantId, companyId, id, input, ct);
        var bytes = printer.Create(page);
        // Rendering can take longer than a database read. Recheck the latest rights and contents before delivery.
        if (await Compose(tenantId, companyId, id, input, ct) != page) throw Conflict();
        return new("Brief-" + input.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".pdf", "application/pdf", bytes);
    }
}
