using SportHub.API.Services.Interfaces;

namespace SportHub.API.Helpers;

public static class ImageReplacement
{
    public static async Task<T?> ReplaceAsync<T>(IImageStorageService storage, IFormFile file,
        string folder, string? oldUrl, Func<string, Task<T?>> persist, ILogger logger) where T : class
    {
        var url = await storage.UploadAsync(file, folder);
        T? result;
        try
        {
            result = await persist(url);
        }
        catch
        {
            await TryDeleteAsync(storage, url, folder, logger);
            throw;
        }
        if (result == null)
        {
            await TryDeleteAsync(storage, url, folder, logger);
        }
        else if (oldUrl != url)
        {
            await TryDeleteAsync(storage, oldUrl, folder, logger);
        }
        return result;
    }

    private static async Task TryDeleteAsync(
        IImageStorageService storage,
        string? url,
        string folder,
        ILogger logger)
    {
        try
        {
            await storage.DeleteAsync(url, folder);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Image cleanup failed in {Folder}.", folder);
        }
    }
}
