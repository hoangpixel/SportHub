using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Sport;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Exceptions;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class SportService : ISportService
    {
        private readonly ISportRepository _sportRepository;

        public SportService(
            ISportRepository sportRepository)
        {
            _sportRepository = sportRepository;
        }

        // Lấy danh sách môn thể thao
        public async Task<List<SportResponse>> GetAllAsync(bool activeOnly = false)
        {
            var sports = await _sportRepository.GetAllAsync(activeOnly);

            return sports
                .Select(sport => MapSport(sport))
                .ToList();
        }

        // Phân trang môn thể thao cho Admin
        public async Task<PagedResponse<SportResponse>> GetPagedAsync(
            int page,
            int size,
            string? keyword = null,
            string? status = null)
        {
            RequestValidation.Page(page, size);
            if (!string.IsNullOrWhiteSpace(status))
            {
                RequestValidation.SportStatus(status);
            }
            var result = await _sportRepository.GetPagedAsync(
                page,
                size,
                keyword,
                status
            );

            return new PagedResponse<SportResponse>
            {
                Page = page,
                Size = size,
                TotalItems = result.TotalCount,
                TotalPages = (int)Math.Ceiling(result.TotalCount / (double)size),
                Items = result.Sports.Select(sport => MapSport(sport)).ToList()
            };
        }

        // Lấy chi tiết môn thể thao theo ID
        public async Task<SportResponse?> GetByIdAsync(int id)
        {
            var sport = await _sportRepository.GetByIdAsync(id);

            if (sport == null)
            {
                return null;
            }

            return MapSport(sport);
        }

        // Cung cấp SportDto theo ID cho các module khác
        public async Task<SportDto?> GetSportDtoByIdAsync(int id)
        {
            var sport = await _sportRepository.GetByIdAsync(id);
            if (sport == null)
            {
                return null;
            }
            return new SportDto
            {
                Id = sport.Id,
                Name = sport.Name,
                DefaultMatchDurationMinutes = sport.DefaultMatchDurationMinutes,
                IconUrl = sport.IconUrl,
                Status = sport.Status
            };
        }

        // Cung cấp toàn bộ SportDto cho các module khác
        public async Task<List<SportDto>> GetAllSportDtosAsync()
        {
            var sports = await _sportRepository.GetAllAsync();
            return sports.Select(s => new SportDto
            {
                Id = s.Id,
                Name = s.Name,
                DefaultMatchDurationMinutes = s.DefaultMatchDurationMinutes,
                IconUrl = s.IconUrl,
                Status = s.Status
            }).ToList();
        }

        // Tạo môn thể thao mới
        public async Task<SportResponse> CreateAsync(
            CreateSportRequest request)
        {
            RequestValidation.Validate(request);
            string name = request.Name.Trim();

            bool exists = await _sportRepository.ExistsByNameAsync(name);

            if (exists)
            {
                throw new ConflictException(
                    "Tên môn thể thao đã tồn tại."
                );
            }

            var sport = new Sport
            {
                Name = name,
                Description = request.Description?.Trim(),
                IconUrl = request.IconUrl?.Trim(),
                DefaultMatchDurationMinutes = request.DefaultMatchDurationMinutes,
                Status = RequestValidation.SportStatus(request.Status),
                CreatedAt = DateTime.Now
            };

            await _sportRepository.AddAsync(sport);
            var rankInitialization = await _sportRepository.SaveChangesAsync();

            return MapSport(sport, rankInitialization);
        }

        // Cập nhật thông tin môn thể thao
        public async Task<SportResponse?> UpdateAsync(
            int id,
            UpdateSportRequest request)
        {
            RequestValidation.Validate(request);
            var status = request.Status is null ? null : RequestValidation.SportStatus(request.Status);
            var updated = await _sportRepository.UpdateAsync(id, status, async sport =>
            {
                var name = request.Name.Trim();
                if (await _sportRepository.ExistsByNameAsync(name, id))
                {
                    throw new ConflictException("Tên môn thể thao đã tồn tại.");
                }
                sport.Name = name;
                sport.Description = request.Description?.Trim();
                sport.IconUrl = request.IconUrl?.Trim();
                sport.DefaultMatchDurationMinutes = request.DefaultMatchDurationMinutes;
                sport.UpdatedAt = DateTime.Now;
            });

            return updated is { } result ? MapSport(result.Sport, result.RankInitialization) : null;
        }

        public async Task<SportResponse?> UpdateStatusAsync(int id, string? status)
        {
            if (id <= 0)
            {
                throw new ArgumentException("SportId phải lớn hơn 0.");
            }
            var normalized = RequestValidation.SportStatus(status);
            var updated = await _sportRepository.UpdateAsync(id, normalized);

            return updated is { } result ? MapSport(result.Sport, result.RankInitialization) : null;
        }

        // Xóa môn thể thao
        public async Task<bool> DeleteAsync(int id)
        {
            var sport = await _sportRepository.GetByIdAsync(id);

            if (sport == null)
            {
                return false;
            }

            _sportRepository.Remove(sport);
            await _sportRepository.SaveChangesAsync();

            return true;
        }

        // Cập nhật URL hình ảnh của môn thể thao
        public async Task<SportResponse?> UpdateImageAsync(
            int id,
            string imageUrl)
        {
            var sport = await _sportRepository.GetByIdAsync(id);

            if (sport == null)
            {
                return null;
            }

            sport.IconUrl = imageUrl;
            sport.UpdatedAt = DateTime.Now;

            await _sportRepository.SaveChangesAsync();

            return MapSport(sport);
        }

        // Chuyển Entity Sport thành SportResponse DTO
        private static SportResponse MapSport(
            Sport sport,
            RankInitializationResult? rankInitialization = null)
        {
            return new SportResponse
            {
                Id = sport.Id,
                Name = sport.Name,
                Description = sport.Description,
                DefaultMatchDurationMinutes = sport.DefaultMatchDurationMinutes,
                IconUrl = sport.IconUrl,
                Status = sport.Status,
                CreatedAt = sport.CreatedAt,
                UpdatedAt = sport.UpdatedAt,
                RankInitialization = rankInitialization is null ? null : new(
                    rankInitialization.Created,
                    rankInitialization.AlreadyPresent,
                    rankInitialization.DeferredSportIds.Contains(sport.Id))
            };
        }
    }
}
