using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Sport;

namespace SportHub.API.Services.Interfaces
{
    public interface ISportService
    {
        Task<List<SportResponse>> GetAllAsync(bool activeOnly = false);

        Task<PagedResponse<SportResponse>> GetPagedAsync(
            int page,
            int size,
            string? keyword = null,
            string? status = null
        );

        Task<SportResponse?> GetByIdAsync(int id);

        Task<SportDto?> GetSportDtoByIdAsync(int id);

        Task<List<SportDto>> GetAllSportDtosAsync();

        Task<SportResponse> CreateAsync(
            CreateSportRequest request
        );

        Task<SportResponse?> UpdateAsync(
            int id,
            UpdateSportRequest request
        );

        Task<SportResponse?> UpdateStatusAsync(int id, string? status);

        Task<bool> DeleteAsync(int id);

        Task<SportResponse?> UpdateImageAsync(
            int id,
            string imageUrl
        );
    }
}