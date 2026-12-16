// Package-free .NET 10 file-based app. Read ECMA-335 metadata; never load or run the inspected DLLs.
// File-based apps default to Native AOT; this reader must work offline with only the SDK.
#:property PublishAot=false

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

var images = new List<PEReader>();
try
{
    var assemblies = args.Select(path => (Path: path, Metadata: OpenMetadata(path, images))).ToArray();
    var byName = new Dictionary<string, MetadataReader>(StringComparer.OrdinalIgnoreCase);
    foreach (var (_, metadata) in assemblies)
    {
        var name = AssemblyName(metadata);
        if (!byName.TryAdd(name, metadata))
            throw new BadImageFormatException($"Duplicate assembly identity: {name}.");
    }
    Console.WriteLine(JsonSerializer.Serialize(assemblies.Select(assembly =>
        ReadAssembly(assembly.Path, assembly.Metadata, byName)).ToArray()));
    return 0;
}
catch (Exception error) when (error is IOException or BadImageFormatException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
finally
{
    foreach (var image in images)
        image.Dispose();
}

static MetadataReader OpenMetadata(string path, List<PEReader> images)
{
    try
    {
        using var file = File.OpenRead(path);
        var pe = new PEReader(file, PEStreamOptions.PrefetchMetadata | PEStreamOptions.LeaveOpen);
        images.Add(pe);
        if (!pe.HasMetadata)
            throw new BadImageFormatException("No CLR metadata.");
        var metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly)
            throw new BadImageFormatException("Not a .NET assembly.");
        return metadata;
    }
    catch (BadImageFormatException error)
    {
        throw new BadImageFormatException($"{path}: {error.Message}", error);
    }
}

static string AssemblyName(MetadataReader metadata) => metadata.GetString(metadata.GetAssemblyDefinition().Name);

static object ReadAssembly(string path, MetadataReader metadata, Dictionary<string, MetadataReader> assemblies)
{
    try
    {
        var references = metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name));
        var databaseTypes = new HashSet<string>();
        foreach (var handle in metadata.TypeDefinitions)
        {
            var kind = EfDatabaseType(metadata, metadata.GetTypeDefinition(handle).BaseType, assemblies);
            if (kind is not null)
                databaseTypes.Add(kind);
        }

        var schemaOperations = new HashSet<string>();
        foreach (var handle in metadata.MemberReferences)
        {
            var member = metadata.GetMemberReference(handle);
            if (member.GetKind() != MemberReferenceKind.Method)
                continue;
            var type = EfTypeName(metadata, member.Parent);
            var method = metadata.GetString(member.Name);
            var relationalCreator = type is "Microsoft.EntityFrameworkCore.Storage.IRelationalDatabaseCreator" or
                                            "Microsoft.EntityFrameworkCore.Storage.RelationalDatabaseCreator" or
                                            "Npgsql.EntityFrameworkCore.PostgreSQL.Storage.Internal.NpgsqlDatabaseCreator";
            if ((type, method) is
                ("Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions" or
                 "Microsoft.EntityFrameworkCore.Migrations.IMigrator", "Migrate" or "MigrateAsync") or
                ("Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade" or
                 "Microsoft.EntityFrameworkCore.Storage.IDatabaseCreator",
                 "EnsureCreated" or "EnsureCreatedAsync" or "EnsureDeleted" or "EnsureDeletedAsync") ||
                (relationalCreator && method is "Create" or "CreateAsync" or "CreateTables" or "CreateTablesAsync" or
                                                "Delete" or "DeleteAsync" or "EnsureCreated" or "EnsureCreatedAsync" or
                                                "EnsureDeleted" or "EnsureDeletedAsync"))
                schemaOperations.Add(method);
        }

        return new
        {
            name = AssemblyName(metadata),
            references = references.ToArray(),
            databaseTypes = databaseTypes.Order(StringComparer.Ordinal).ToArray(),
            schemaOperations = schemaOperations.Order(StringComparer.Ordinal).ToArray()
        };
    }
    catch (BadImageFormatException error)
    {
        throw new BadImageFormatException($"{path}: {error.Message}", error);
    }
}

static string? EfDatabaseType(MetadataReader metadata, EntityHandle baseType, Dictionary<string, MetadataReader> assemblies)
{
    var seen = new HashSet<(MetadataReader, EntityHandle)>();
    while (!baseType.IsNil)
    {
        if (!seen.Add((metadata, baseType)))
            throw new BadImageFormatException("Cyclic base type chain.");

        if (baseType.Kind == HandleKind.TypeSpecification)
        {
            // A constructed generic base uses a TypeSpec; its arguments do not affect its ancestry.
            var signature = metadata.GetBlobReader(metadata.GetTypeSpecification((TypeSpecificationHandle)baseType).Signature);
            if (signature.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance ||
                signature.ReadSignatureTypeCode() != SignatureTypeCode.TypeHandle)
                throw new BadImageFormatException("Invalid generic base type signature.");
            baseType = signature.ReadTypeHandle();
            if (baseType.IsNil || baseType.Kind is not (HandleKind.TypeDefinition or HandleKind.TypeReference))
                throw new BadImageFormatException("Invalid generic base type handle.");
        }

        var kind = EfTypeName(metadata, baseType) switch
        {
            "Microsoft.EntityFrameworkCore.DbContext" => "DbContext",
            "Microsoft.EntityFrameworkCore.Migrations.Migration" => "Migration",
            "Microsoft.EntityFrameworkCore.Infrastructure.ModelSnapshot" => "ModelSnapshot",
            _ => null
        };
        if (kind is not null)
            return kind;

        if (baseType.Kind == HandleKind.TypeReference)
        {
            // Only resolve supplied production DLLs. External EF roots are recognized by identity above.
            var resolved = ResolveTypeReference(metadata, (TypeReferenceHandle)baseType, assemblies);
            if (resolved is null)
                return null;
            (metadata, baseType) = resolved.Value;
        }
        baseType = metadata.GetTypeDefinition((TypeDefinitionHandle)baseType).BaseType;
    }
    return null;
}

static (MetadataReader, TypeDefinitionHandle)? ResolveTypeReference(
    MetadataReader source, TypeReferenceHandle handle, Dictionary<string, MetadataReader> assemblies)
{
    var reference = source.GetTypeReference(handle);
    var nested = new Stack<TypeReference>();
    var seen = new HashSet<TypeReferenceHandle>();
    while (reference.ResolutionScope.Kind == HandleKind.TypeReference)
    {
        if (!seen.Add(handle))
            throw new BadImageFormatException("Cyclic nested type reference.");
        nested.Push(reference);
        handle = (TypeReferenceHandle)reference.ResolutionScope;
        reference = source.GetTypeReference(handle);
    }

    MetadataReader target;
    if (reference.ResolutionScope.Kind == HandleKind.ModuleDefinition)
        target = source;
    else if (reference.ResolutionScope.Kind == HandleKind.AssemblyReference &&
             assemblies.TryGetValue(source.GetString(source.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name),
                                    out var referencedAssembly))
        target = referencedAssembly;
    else
        return null;

    var definition = FindType(source, reference, target,
        target.TypeDefinitions.Where(candidate => target.GetTypeDefinition(candidate).GetDeclaringType().IsNil));
    while (nested.TryPop(out reference))
        definition = FindType(source, reference, target, target.GetTypeDefinition(definition).GetNestedTypes());
    return (target, definition);
}

static TypeDefinitionHandle FindType(MetadataReader source, TypeReference reference, MetadataReader target,
    IEnumerable<TypeDefinitionHandle> candidates)
{
    var name = source.GetString(reference.Name);
    var @namespace = source.GetString(reference.Namespace);
    foreach (var candidate in candidates)
    {
        var definition = target.GetTypeDefinition(candidate);
        if (target.StringComparer.Equals(definition.Name, name) && target.StringComparer.Equals(definition.Namespace, @namespace))
            return candidate;
    }
    throw new BadImageFormatException($"Could not resolve base type {@namespace}.{name} in {AssemblyName(target)}.");
}

static string? EfTypeName(MetadataReader metadata, EntityHandle handle)
{
    if (handle.IsNil || handle.Kind != HandleKind.TypeReference)
        return null;
    var type = metadata.GetTypeReference((TypeReferenceHandle)handle);
    if (type.ResolutionScope.Kind != HandleKind.AssemblyReference)
        return null;
    var assembly = metadata.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope);
    var name = metadata.GetString(assembly.Name);
    var typeName = $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}";
    if (name == "Microsoft.EntityFrameworkCore" || name.StartsWith("Microsoft.EntityFrameworkCore.", StringComparison.Ordinal))
        return typeName;
    // Virtual overrides can be emitted as MemberRefs to the provider, not the EF base class.
    if ((name, typeName) is ("Npgsql.EntityFrameworkCore.PostgreSQL",
                            "Npgsql.EntityFrameworkCore.PostgreSQL.Storage.Internal.NpgsqlDatabaseCreator"))
        return typeName;
    return null;
}
