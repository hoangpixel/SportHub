using SportHub.API.DTOs.Sport;
using SportHub.API.Entities;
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
        public async Task<List<SportResponse>> GetAllAsync()
        {
            var sports =
                await _sportRepository.GetAllAsync();

            return sports
                .Select(MapSport)
                .ToList();
        }


        // Lấy chi tiết môn thể thao theo ID
        public async Task<SportResponse?> GetByIdAsync(int id)
        {
            var sport =
                await _sportRepository.GetByIdAsync(id);

            if (sport == null)
            {
                return null;
            }

            return MapSport(sport);
        }


        // Tạo môn thể thao mới
        public async Task<SportResponse> CreateAsync(
            CreateSportRequest request)
        {
            string name = request.Name.Trim();

            bool exists =
                await _sportRepository
                    .ExistsByNameAsync(name);

            if (exists)
            {
                throw new InvalidOperationException(
                    "Tên môn thể thao đã tồn tại."
                );
            }

            var sport = new Sport
            {
                Name = name,
                Description =
                    request.Description?.Trim(),

                IconUrl =
                    request.IconUrl?.Trim(),

                Status = "ACTIVE",

                CreatedAt = DateTime.Now
            };

            await _sportRepository.AddAsync(sport);

            await _sportRepository.SaveChangesAsync();

            return MapSport(sport);
        }


        // Cập nhật thông tin môn thể thao
        public async Task<SportResponse?> UpdateAsync(
            int id,
            UpdateSportRequest request)
        {
            var sport =
                await _sportRepository.GetByIdAsync(id);

            if (sport == null)
            {
                return null;
            }

            string name = request.Name.Trim();

            bool exists =
                await _sportRepository.ExistsByNameAsync(
                    name,
                    id
                );

            if (exists)
            {
                throw new InvalidOperationException(
                    "Tên môn thể thao đã tồn tại."
                );
            }

            string status =
                request.Status
                    .Trim()
                    .ToUpperInvariant();

            if (status != "ACTIVE" &&
                status != "INACTIVE")
            {
                throw new ArgumentException(
                    "Status chỉ chấp nhận ACTIVE hoặc INACTIVE."
                );
            }

            sport.Name = name;
            sport.Description =
                request.Description?.Trim();

            sport.IconUrl =
                request.IconUrl?.Trim();

            sport.Status = status;
            sport.UpdatedAt = DateTime.Now;

            await _sportRepository.SaveChangesAsync();

            return MapSport(sport);
        }


        // Xóa môn thể thao
        public async Task<bool> DeleteAsync(int id)
        {
            var sport =
                await _sportRepository.GetByIdAsync(id);

            if (sport == null)
            {
                return false;
            }

            _sportRepository.Remove(sport);

            await _sportRepository.SaveChangesAsync();

            return true;
        }


        // Chuyển Entity Sport thành SportResponse DTO
        private static SportResponse MapSport(
            Sport sport)
        {
            return new SportResponse
            {
                Id = sport.Id,
                Name = sport.Name,
                Description = sport.Description,
                IconUrl = sport.IconUrl,
                Status = sport.Status
            };
        }

        // Cập nhật URL hình ảnh của môn thể thao
        public async Task<SportResponse?> UpdateImageAsync(
            int id,
            string imageUrl)
        {
            var sport =
                await _sportRepository.GetByIdAsync(id);

            if (sport == null)
            {
                return null;
            }

            sport.IconUrl = imageUrl;
            sport.UpdatedAt = DateTime.Now;

            await _sportRepository.SaveChangesAsync();

            return MapSport(sport);
        }
    }
}