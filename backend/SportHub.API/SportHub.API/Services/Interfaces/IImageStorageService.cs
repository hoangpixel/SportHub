using Microsoft.AspNetCore.Http;

namespace SportHub.API.Services.Interfaces
{
    public interface IImageStorageService
    {
        Task<string> UploadAsync(
            IFormFile file,
            string folder
        );

        Task DeleteAsync(string? imageUrl, string folder);
    }
}
