using Microsoft.IdentityModel.Tokens;
using SportHub.API.Entities;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Security.Cryptography;

namespace SportHub.API.Helpers
{
    public class JwtHelper
    {
        private readonly IConfiguration _configuration;
        private readonly IHostEnvironment? _environment;

        public JwtHelper(IConfiguration configuration,IHostEnvironment? environment=null)
        {
            _configuration = configuration;
            _environment = environment;
        }

        public string GenerateToken(User user)
        {
            string jwtKey =
                _configuration["Jwt:Key"]
                ?? throw new InvalidOperationException(
                    "JWT Key chưa được cấu hình."
                );

            string issuer =
                _configuration["Jwt:Issuer"]
                ?? "SportHub.API";

            string audience =
                _configuration["Jwt:Audience"]
                ?? "SportHub.Client";

            var claims = new List<Claim>
            {
                new Claim("credential_version", CredentialVersion(user)),
                new Claim(
                    ClaimTypes.NameIdentifier,
                    user.Id.ToString()
                ),

                new Claim(
                    ClaimTypes.Name,
                    user.Username
                ),

                new Claim(
                    ClaimTypes.Email,
                    user.Email
                )
            };

            foreach (var userRole in user.UserRoles)
            {
                claims.Add(
                    new Claim(
                        ClaimTypes.Role,
                        userRole.Role.Name
                    )
                );
            }

            var permissionNames = user.UserRoles
            .SelectMany(ur =>
                ur.Role.RolePermissions
                    .Select(rp => rp.Permission.Name)
            )
            .Distinct()
            .ToList();

            foreach (var permissionName in permissionNames)
            {
                claims.Add(
                    new Claim(
                        "permission",
                        permissionName
                    )
                );
            }

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey)
            );

            var credentials =
                new SigningCredentials(
                    key,
                    SecurityAlgorithms.HmacSha256
                );

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.UtcNow.Add(JwtConfiguration.TokenLifetime(_configuration,_environment)),
                signingCredentials: credentials
            );

            return new JwtSecurityTokenHandler()
                .WriteToken(token);
        }

        public string CredentialVersion(User user) => Convert.ToHexString(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]
                ?? throw new InvalidOperationException("JWT Key chưa được cấu hình.")),
                Encoding.UTF8.GetBytes(user.PasswordHash)));
    }
}
