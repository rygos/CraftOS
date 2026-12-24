using System.Security.Cryptography;
using System.Text;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

// Canonical, bounded semantic request. The original arrays are never retained.
// The digest is internal request identity, not authorization or a client proof.
internal sealed class AssemblyCreationIntent
{
    private readonly PartInput[] parts;
    private readonly SampleInput[] samples;
    internal string? Number { get; }
    internal string Kind { get; }
    internal string Unit { get; }
    internal Guid? VariantId { get; }
    internal string Name { get; }
    internal string Reason { get; }
    internal Guid? RequestId { get; }
    internal long? NumberSeriesRevision { get; }

    private AssemblyCreationIntent(NewAssembly input, string kind, string unit, string? number,
        string name, string reason, PartInput[] parts, SampleInput[] samples)
    {
        (Number, Kind, Unit, VariantId, Name, Reason, RequestId, NumberSeriesRevision) =
            (number, kind, unit, input.VariantId, name, reason, input.RequestId, input.NumberSeriesRevision);
        this.parts = parts;
        this.samples = samples;
    }

    internal AssemblyInput Contents() => new(Name, Reason, parts.ToArray(), samples.ToArray());

    internal static AssemblyCreationIntent Parse(NewAssembly input)
    {
        var kind = input.Kind ?? throw Invalid();
        if (kind is not ("service" or "kit" or "package") || input.Contents is not { } contents ||
            input.RequestId == Guid.Empty || input.NumberSeriesRevision is < 0) throw Invalid();
        var unit = PricingRules.Code(input.Unit);
        var number = input.Number is null ? null : CatalogRules.Number(input.Number);
        var name = CatalogRules.Text(contents.Name, 160);
        var reason = CatalogRules.Text(contents.Reason, 160);
        var rawParts = contents.Parts ?? [];
        var rawSamples = contents.Samples ?? [];
        if (kind == "service"
            ? rawParts.Length != 0 || rawSamples.Length is < 1 or > 50
            : rawParts.Length is < 1 or > 100 || rawSamples.Length != 0) throw Invalid();

        var parts = rawParts.Select(p =>
        {
            if (p is null || (p.VariantId is null) == (p.ChildEditionId is null) ||
                (p.VariantId is null) != (p.Pack is null)) throw Invalid();
            return new PartInput(AssemblyRules.Text(AssemblyRules.Quantity(p.Quantity)), p.VariantId,
                p.Pack is null ? null : PricingRules.Code(p.Pack), p.ChildEditionId);
        }).ToArray();
        var samples = rawSamples.Select(s =>
        {
            if (s is null) throw Invalid();
            return new SampleInput(AssemblyRules.Text(AssemblyRules.Quantity(s.Quantity)),
                AssemblyRules.Text(AssemblyRules.Minutes(s.Minutes)));
        }).ToArray();
        return new(input, kind, unit, number, name, reason, parts, samples);
    }

    // Do not mistake a matching digest row for the actual original content.
    // Product/variant names and retired flags are current presentation; exact
    // immutable IDs, amounts, position order and first-edition fields must match.
    internal bool MatchesOriginal(AssemblyView view)
    {
        if (view.Item.Revision != 1 || view.Item.Kind != Kind || view.Item.Unit != Unit ||
            view.Item.VariantId != VariantId || view.Item.Name != Name || view.Reason != Reason ||
            (Number is not null && view.Item.Number != Number) ||
            view.Parts.Length != parts.Length || view.Samples.Length != samples.Length) return false;
        for (var i = 0; i < parts.Length; i++)
        {
            var expected = parts[i]; var actual = view.Parts[i];
            if (actual.Quantity != expected.Quantity || actual.Material?.Id != expected.VariantId ||
                actual.Pack != expected.Pack || actual.Child?.EditionId != expected.ChildEditionId) return false;
        }
        for (var i = 0; i < samples.Length; i++)
            if (view.Samples[i].Quantity != samples[i].Quantity || view.Samples[i].Minutes != samples[i].Minutes) return false;
        return true;
    }

    // Versioned internal binary encoding: each UTF-8 string is length-prefixed,
    // optionals have explicit presence flags, arrays preserve position order.
    // The writer uses the same canonical values, never a separately supplied hash.
    internal byte[] Digest(Guid tenant, Guid actor, Guid membership)
    {
        if (tenant == Guid.Empty || actor == Guid.Empty || membership == Guid.Empty || RequestId is not Guid request)
            throw Invalid();
        using var buffer = new MemoryStream();
        try
        {
            using var writer = new BinaryWriter(buffer, new UTF8Encoding(false, true), leaveOpen: true);
            void OptionalText(string? value)
            {
                writer.Write(value is not null);
                if (value is not null) writer.Write(value);
            }
            void OptionalId(Guid? value) => OptionalText(value?.ToString("D"));
            writer.Write("CraftOS assembly creation intent v1");
            writer.Write(tenant.ToString("D"));
            writer.Write(actor.ToString("D"));
            writer.Write(membership.ToString("D"));
            writer.Write(request.ToString("D"));
            OptionalText(Number);
            writer.Write(NumberSeriesRevision.HasValue);
            if (NumberSeriesRevision is long revision) writer.Write(revision);
            writer.Write(Kind);
            writer.Write(Unit);
            OptionalId(VariantId);
            writer.Write(Name);
            writer.Write(Reason);
            writer.Write(parts.Length);
            foreach (var part in parts)
            {
                writer.Write(part.Quantity!);
                OptionalId(part.VariantId);
                OptionalText(part.Pack);
                OptionalId(part.ChildEditionId);
            }
            writer.Write(samples.Length);
            foreach (var sample in samples)
            {
                writer.Write(sample.Quantity!);
                writer.Write(sample.Minutes!);
            }
            writer.Flush();
            return SHA256.HashData(buffer.ToArray());
        }
        catch (EncoderFallbackException) { throw Invalid(); }
    }
}
