using SportHub.API.DTOs.Sport;

namespace SportHub.API.Services.Interfaces
{
    public interface ISportService
    {
        Task<List<SportResponse>> GetAllAsync();

        Task<SportResponse?> GetByIdAsync(int id);

        Task<SportResponse> CreateAsync(
            CreateSportRequest request
        );

        Task<SportResponse?> UpdateAsync(
            int id,
            UpdateSportRequest request
        );

        Task<bool> DeleteAsync(int id);

        Task<SportResponse?> UpdateImageAsync(
            int id,
            string imageUrl
        );
    }
}