using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public class AzureBlobStorageService : IImageStorageService
{
    private readonly BlobContainerClient _containerClient;

    public AzureBlobStorageService(IConfiguration configuration)
    {
        var connection = configuration["AzureStorage:ConnectionString"]
            ?? throw new InvalidOperationException("Azure Storage ConnectionString chưa được cấu hình.");
        _containerClient = new BlobServiceClient(connection).GetBlobContainerClient(
            configuration["AzureStorage:ContainerName"] ?? "sporthub-images");
    }

    public async Task<string> UploadAsync(IFormFile file, string folder)
    {
        ImageUpload.ValidateFolder(folder);
        var image = await ImageUpload.ReadAsync(file);
        var blob = _containerClient.GetBlobClient($"{folder}/{Guid.NewGuid():N}{image.Extension}");
        await using var stream = new MemoryStream(image.Bytes, writable: false);
        try
        {
            await blob.UploadAsync(stream, new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = image.ContentType }
            });
        }
        catch
        {
            try
            {
                await blob.DeleteIfExistsAsync();
            }
            catch { /* Preserve the upload failure. */ }
            throw;
        }
        return blob.Uri.GetLeftPart(UriPartial.Path);
    }

    public async Task DeleteAsync(string? imageUrl, string folder)
    {
        var name = ManagedName(imageUrl, folder);
        if (name != null)
        {
            await _containerClient.GetBlobClient(name).DeleteIfExistsAsync();
        }
    }

    public string? GetReadUrl(string? imageUrl, string folder)
    {
        var name = ManagedName(imageUrl, folder);
        if (name == null)
        {
            return null;
        }
        var blob = _containerClient.GetBlobClient(name);
        // Sign just this blob for read access. Never expose a storage account key,
        // write-capable connection SAS, or change the container's access policy.
        return blob.CanGenerateSasUri
            ? blob.GenerateSasUri(BlobSasPermissions.Read, DateTimeOffset.UtcNow.AddMinutes(15)).ToString()
            : null;
    }

    private string? ManagedName(string? imageUrl, string folder)
    {
        ImageUpload.ValidateFolder(folder);
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.GetLeftPart(UriPartial.Authority),
                _containerClient.Uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        var prefix = _containerClient.Uri.AbsolutePath.TrimEnd('/') + "/";
        if (!uri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }
        var name = uri.AbsolutePath[prefix.Length..];
        return ImageUpload.IsManagedPath("uploads/" + name, folder) ? name : null;
    }
}
