using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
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
        await blob.UploadAsync(stream, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = image.ContentType }
        });
        return blob.Uri.ToString();
    }

    public async Task DeleteAsync(string? imageUrl, string folder)
    {
        ImageUpload.ValidateFolder(folder);
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.GetLeftPart(UriPartial.Authority),
                _containerClient.Uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)) return;
        var prefix = _containerClient.Uri.AbsolutePath.TrimEnd('/') + "/";
        if (!uri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal)) return;
        var name = uri.AbsolutePath[prefix.Length..];
        if (!ImageUpload.IsManagedPath("uploads/" + name, folder)) return;
        await _containerClient.GetBlobClient(name).DeleteIfExistsAsync();
    }
}
