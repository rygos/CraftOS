namespace CraftOS.Tenancy.Contracts.V1;

public sealed record PublicationSource(CompanyRow Company, long Revision, bool Enabled, LetterheadView[] Letterheads);

public interface IPublicationDirectory
{
    Task<PublicationSource> Publication(Guid tenantId, Guid companyId, Guid? headerId, CancellationToken ct);
}
