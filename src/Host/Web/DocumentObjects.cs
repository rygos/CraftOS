using System.Net;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;

namespace CraftOS.Host;

internal sealed class DocumentObjects : IDocumentObjects, IDisposable
{
    private readonly string bucket;
    private readonly AmazonS3Client? client;

    public DocumentObjects(IConfiguration configuration, IHostEnvironment environment)
    {
        bucket = configuration["CRAFTOS_DOCUMENT_BUCKET"] ?? "craftos-dev";
        var file = configuration["CRAFTOS_DOCUMENT_S3_FILE"];
        var location = configuration["CRAFTOS_DOCUMENT_S3_URL"];
        if (string.IsNullOrEmpty(file) && string.IsNullOrEmpty(location)) return;
        if (string.IsNullOrEmpty(file) || !Path.IsPathFullyQualified(file) ||
            !Uri.TryCreate(location, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/" ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            (uri.Scheme != "https" && !(environment.IsDevelopment() && uri.Scheme == "http" && uri.Host == "127.0.0.1")))
            throw new InvalidOperationException("Invalid document storage configuration.");
        using var root = JsonDocument.Parse(File.ReadAllBytes(file));
        var entry = root.RootElement.GetProperty("identities")[0].GetProperty("credentials")[0];
        var key = entry.GetProperty("accessKey").GetString();
        var secret = entry.GetProperty("secretKey").GetString();
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException("Missing document store identity.");
        client = new AmazonS3Client(new BasicAWSCredentials(key, secret), new AmazonS3Config
        {
            ServiceURL = uri.GetLeftPart(UriPartial.Authority),
            AuthenticationRegion = configuration["CRAFTOS_DOCUMENT_REGION"] ?? "us-east-1",
            ForcePathStyle = true,
            AllowAutoRedirect = false,
            MaxErrorRetry = 1,
            Timeout = TimeSpan.FromSeconds(15),
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
        });
    }

    private static string Key(StorageAddress key) =>
        $"library/{key.TenantId:D}/{key.DocumentId:D}/{key.VersionId:D}";

    public async Task Put(StorageAddress key, byte[] content, CancellationToken ct)
    {
        if (client == null) throw ModuleException.Unavailable();
        try
        {
            using var input = new MemoryStream(content, false);
            var result = await client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = bucket, Key = Key(key), InputStream = input,
                ContentType = "application/octet-stream", UseChunkEncoding = false
            }, ct);
            if (result.HttpStatusCode != HttpStatusCode.OK) throw ModuleException.Unavailable();
        }
        catch (Exception e) when (Failed(e, ct)) { throw ModuleException.Unavailable(); }
    }

    public async Task<byte[]> Get(StorageAddress key, int size, CancellationToken ct)
    {
        if (client == null) throw ModuleException.Unavailable();
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var response = await client.GetObjectAsync(bucket, Key(key), timer.Token);
            if (response.HttpStatusCode != HttpStatusCode.OK || response.ContentLength != size)
                throw ModuleException.Unavailable();
            var content = new byte[size];
            await response.ResponseStream.ReadExactlyAsync(content, timer.Token);
            return content;
        }
        catch (Exception e) when (Failed(e, ct)) { throw ModuleException.Unavailable(); }
    }

    private static bool Failed(Exception e, CancellationToken ct) => !ct.IsCancellationRequested &&
        e is AmazonServiceException or AmazonClientException or HttpRequestException or IOException or OperationCanceledException;

    public void Dispose() => client?.Dispose();
}
