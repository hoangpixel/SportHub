using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class LocalStorageService : IImageStorageService
    {
        private readonly IWebHostEnvironment _environment;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public LocalStorageService(
            IWebHostEnvironment environment,
            IHttpContextAccessor httpContextAccessor)
        {
            _environment = environment;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<string> UploadAsync(IFormFile file, string folder)
        {
            if (file == null || file.Length == 0)
            {
                throw new ArgumentException("File ảnh không hợp lệ.");
            }

            if (file.Length > 5 * 1024 * 1024)
            {
                throw new ArgumentException("Ảnh không được vượt quá 5MB.");
            }

            var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp", ".svg" };
            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
            {
                throw new ArgumentException("Chỉ chấp nhận file ảnh JPG, JPEG, PNG, WEBP hoặc SVG.");
            }

            string webRootPath = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
            string uploadsFolder = Path.Combine(webRootPath, "uploads", folder);

            if (!Directory.Exists(uploadsFolder))
            {
                Directory.CreateDirectory(uploadsFolder);
            }

            string fileName = $"{Guid.NewGuid():N}{extension}";
            string filePath = Path.Combine(uploadsFolder, fileName);

            await using (var fileStream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(fileStream);
            }

            var request = _httpContextAccessor.HttpContext?.Request;
            string baseUrl = request != null ? $"{request.Scheme}://{request.Host}" : "http://localhost:5170";

            return $"{baseUrl}/uploads/{folder}/{fileName}";
        }

        public Task DeleteAsync(string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                return Task.CompletedTask;
            }

            try
            {
                if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri))
                {
                    string relativePath = uri.AbsolutePath.TrimStart('/');
                    string webRootPath = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
                    string filePath = Path.Combine(webRootPath, relativePath.Replace('/', Path.DirectorySeparatorChar));

                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                }
            }
            catch
            {
                // Bỏ qua lỗi xóa file
            }

            return Task.CompletedTask;
        }
    }
}
