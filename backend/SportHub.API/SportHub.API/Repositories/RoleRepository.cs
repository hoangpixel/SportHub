using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories
{
    public class RoleRepository : IRoleRepository
    {
        private readonly AppDbContext _context;

        public RoleRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<Role?> GetByNameAsync(string name)
        {
            return await _context.Roles
                .FirstOrDefaultAsync(r => r.Name == name);
        }

        public async Task<List<Role>> GetByNamesAsync(IEnumerable<string> names)
        {
            var normalizedNames = names
                .Select(name => name.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            return await _context.Roles
                .Where(r => normalizedNames.Contains(r.Name))
                .ToListAsync();
        }
    }
}