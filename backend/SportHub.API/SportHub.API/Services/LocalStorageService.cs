using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public class LocalStorageService(
    IWebHostEnvironment environment,
    IHttpContextAccessor httpContextAccessor) : IImageStorageService
{
    private string WebRoot => environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");

    public async Task<string> UploadAsync(IFormFile file, string folder)
    {
        ImageUpload.ValidateFolder(folder);
        var image = await ImageUpload.ReadAsync(file);
        var directory = Path.Combine(WebRoot, "uploads", folder.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(directory);
        var fileName = $"{Guid.NewGuid():N}{image.Extension}";
        var path = Path.Combine(directory, fileName);
        try
        {
            await File.WriteAllBytesAsync(path, image.Bytes);
        }
        catch
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            throw;
        }
        var request = httpContextAccessor.HttpContext?.Request;
        var baseUrl = request == null ? "" : $"{request.Scheme}://{request.Host}{request.PathBase}";
        return $"{baseUrl}/uploads/{folder}/{fileName}";
    }

    public Task DeleteAsync(string? imageUrl, string folder)
    {
        ImageUpload.ValidateFolder(folder);
        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            return Task.CompletedTask;
        }
        var request = httpContextAccessor.HttpContext?.Request;
        var path = imageUrl;
        if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri))
        {
            if (request == null || !string.Equals(uri.GetLeftPart(UriPartial.Authority),
                $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase))
            {
                return Task.CompletedTask;
            }
            path = uri.AbsolutePath;
        }
        if (request?.PathBase.HasValue == true && path.StartsWith(request.PathBase + "/", StringComparison.Ordinal))
        {
            path = path[request.PathBase.Value!.Length..];
        }
        path = path.TrimStart('/');
        if (!ImageUpload.IsManagedPath(path, folder))
        {
            return Task.CompletedTask;
        }
        File.Delete(Path.Combine(WebRoot, path.Replace('/', Path.DirectorySeparatorChar)));
        return Task.CompletedTask;
    }
}
