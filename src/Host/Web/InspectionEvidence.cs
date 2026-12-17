using System.Buffers.Binary;
using System.Security.Cryptography;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.AspNetCore.DataProtection;

namespace CraftOS.Host;

internal sealed class InspectionPhotos(IDocuments documents) : IInspectionPhotos
{
    public async Task<InspectionImage> Resolve(Guid tenant, Guid customer, Guid project, Guid site,
        InspectionPhoto photo, CancellationToken ct)
    {
        var entry = await documents.Read(tenant, photo.DocumentId, ct);
        if (!entry.Team || entry.Incoming || entry.Links.ProjectId != project || entry.Links.CustomerId != customer ||
            entry.Links.PropertyId != site || entry.Links.EquipmentId != null || entry.File.Id != photo.VersionId ||
            entry.File is not { Format: "png", State: "ready", Digest: { Length: 64 } digest })
            throw ModuleException.Missing();
        var original = await documents.Download(tenant, entry.Id, ct, entry.File.Id);
        if (!Convert.ToHexString(SHA256.HashData(original.Content)).Equals(digest, StringComparison.OrdinalIgnoreCase))
            throw ModuleException.Unavailable();
        // The DMS checks the PNG signature and header. Keep the same pixel budget as document processing.
        if (original.Content.Length < 45) throw ModuleException.Missing();
        var width = BinaryPrimitives.ReadUInt32BigEndian(original.Content.AsSpan(16));
        var height = BinaryPrimitives.ReadUInt32BigEndian(original.Content.AsSpan(20));
        if (width is 0 or > 8192 || height is 0 or > 8192 || width * height > 20_000_000)
            throw ModuleException.Missing();
        return new(entry.Id, entry.File.Id, entry.File.Version, digest);
    }
}

internal sealed class InspectionSeal(IDataProtectionProvider keys) : IInspectionSeal
{
    private IDataProtector For(Guid tenant, Guid project, Guid handover) =>
        keys.CreateProtector("CraftOS.Projects.Handover.v1", tenant.ToString("D"), project.ToString("D"), handover.ToString("D"));

    public string Protect(Guid tenant, Guid project, Guid handover, string value) =>
        For(tenant, project, handover).Protect(value);

    public string Unprotect(Guid tenant, Guid project, Guid handover, string value)
    {
        try { return For(tenant, project, handover).Unprotect(value); }
        catch (CryptographicException) { throw ModuleException.Unavailable(); }
    }
}
