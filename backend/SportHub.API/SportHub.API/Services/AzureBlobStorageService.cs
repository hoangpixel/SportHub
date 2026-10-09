using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class AzureBlobStorageService
        : IImageStorageService
    {
        private readonly BlobContainerClient _containerClient;

        public AzureBlobStorageService(
            IConfiguration configuration)
        {
            string connectionString =
                configuration["AzureStorage:ConnectionString"]
                ?? throw new InvalidOperationException(
                    "Azure Storage ConnectionString chưa được cấu hình."
                );

            string containerName =
                configuration["AzureStorage:ContainerName"]
                ?? "sporthub-images";

            var blobServiceClient =
                new BlobServiceClient(connectionString);

            _containerClient =
                blobServiceClient
                    .GetBlobContainerClient(containerName);
        }


        // Upload ảnh lên Azure Blob Storage và trả URL
        public async Task<string> UploadAsync(
            IFormFile file,
            string folder)
        {
            if (file == null || file.Length == 0)
            {
                throw new ArgumentException(
                    "File ảnh không hợp lệ."
                );
            }

            // Giới hạn 5MB
            if (file.Length > 5 * 1024 * 1024)
            {
                throw new ArgumentException(
                    "Ảnh không được vượt quá 5MB."
                );
            }

            var allowedExtensions = new[]
            {
                ".jpg",
                ".jpeg",
                ".png",
                ".webp"
            };

            string extension =
                Path.GetExtension(file.FileName)
                    .ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
            {
                throw new ArgumentException(
                    "Chỉ chấp nhận JPG, JPEG, PNG hoặc WEBP."
                );
            }

            // Tạo tên ngẫu nhiên tránh trùng file
            string fileName =
                $"{Guid.NewGuid():N}{extension}";

            // Ví dụ:
            // avatars/abc123.jpg
            // sports/xyz456.png
            string blobName =
                $"{folder}/{fileName}";

            BlobClient blobClient =
                _containerClient.GetBlobClient(blobName);

            await using Stream stream =
                file.OpenReadStream();

            await blobClient.UploadAsync(
                stream,
                new BlobUploadOptions
                {
                    HttpHeaders =
                        new BlobHttpHeaders
                        {
                            ContentType =
                                file.ContentType
                        }
                }
            );

            return blobClient.Uri.ToString();
        }


        // Xóa ảnh cũ khỏi Azure
        public async Task DeleteAsync(
            string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                return;
            }

            if (!Uri.TryCreate(
                    imageUrl,
                    UriKind.Absolute,
                    out Uri? uri))
            {
                return;
            }

            string prefix =
                $"/{_containerClient.Name}/";

            int index =
                uri.AbsolutePath.IndexOf(
                    prefix,
                    StringComparison.OrdinalIgnoreCase
                );

            if (index < 0)
            {
                return;
            }

            string blobName =
                Uri.UnescapeDataString(
                    uri.AbsolutePath[
                        (index + prefix.Length)..
                    ]
                );

            BlobClient blobClient =
                _containerClient.GetBlobClient(blobName);

            await blobClient.DeleteIfExistsAsync();
        }
    }
}