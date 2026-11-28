using SportHub.API.DTOs.Support;

namespace SportHub.API.Services.Interfaces;

public interface ISupportContactGrantAdminService
{
    Task<int> CreateAsync(SupportContactGrantRequest request, CancellationToken token = default);
    Task RevokeAsync(int grantId, CancellationToken token = default);
}
