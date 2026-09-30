using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace CellarS.Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly IConfiguration _config;

        public AuthController(
            AppDbContext context,
            IPasswordHasher<User> passwordHasher,
            IConfiguration config)
        {
            _context = context;
            _passwordHasher = passwordHasher;
            _config = config;
        }
        
        // Post: api/auth/register
        [HttpPost("register")]
        public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request)
        {
            // Check if email already exists
            var existing = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (existing != null)
            {
                return BadRequest("Email is already registered.");
            }

            // Find role
            var role = await _context.Roles.FirstOrDefaultAsync(r => r.Name == request.RoleName);
            if (role == null)
            {
                return BadRequest($"Role '{request.RoleName}' does not exist.");
            }

            // Create user
            var user = new User
            {
                Email = request.Email,
                Name = request.Name,
                RoleId = role.RoleId,
                CreatedAt = DateTime.UtcNow,
                IsActive = true,
                ProfilePictureUrl = request.ProfilePictureUrl
            };

            user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            // Create profile row based on role
            if (role.Name == "Reader")
            {
                _context.Readers.Add(new Reader
                {
                    UserId = user.UserId,
                    MaxLoans = 5,
                    DefaultLoanDays = 14,
                    PreferredGenres = request.PreferredGenres,
                });
            }
            else if (role.Name == "Publisher")
            {
                _context.Publishers.Add(new Publisher
                {
                    UserId = user.UserId,
                    CompanyName = request.CompanyName,
                    WebsiteUrl = request.WebsiteUrl
                });
            }
            else if (role.Name == "Educator")
            {
                _context.Educators.Add(new Educator
                {
                    UserId = user.UserId,
                    Department = request.Department,
                    OfficeHours = request.OfficeHours,
                    JobTitle = request.JobTitle
                });
            }
            else if (role.Name == "Student")
            {
                _context.Students.Add(new Student
                {
                    UserId = user.UserId,
                    Program = request.Program,
                    StudentNumber = request.StudentNumber,
                    YearLevel = request.YearLevel,
                    GPA = request.GPA
                });
            }

            await _context.SaveChangesAsync();

            // Issue JWT Token
            var token = GenerateJwtToken(user, role.Name, out var expiresAt);

            return new AuthResponse
            {
                Token = token,
                ExpiresAt = expiresAt,
                Email = user.Email,
                Name = user.Name,
                Role = role.Name,
                UseDyslexicFont = user.UseDyslexicFont
            };
        }

        // Post: api/auth/login
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
        {
            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == request.Email);

            if (user == null || !user.IsActive)
            {
                return Unauthorized("Invalid email or password.");
            }

            var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
            if (result == PasswordVerificationResult.Failed)
            {
                return Unauthorized("Invalid email or password.");
            }

            if (!user.IsActive)
            {
                return Unauthorized("User account is suspended.");
            }

            var token = GenerateJwtToken(user, user.Role.Name, out var expiresAt);

            return new AuthResponse
            {
                Token = token,
                ExpiresAt = expiresAt,
                Email = user.Email,
                Name = user.Name,
                Role = user.Role.Name,
                UseDyslexicFont = user.UseDyslexicFont
            };
        }

        // Post: api/auth/logout
        [Authorize]
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            var authHeader = Request.Headers["Authorization"].ToString();

            if (string.IsNullOrWhiteSpace(authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("No Token provided.");
            }

            var tokenString = authHeader["Bearer ".Length..].Trim();

            var handler = new JwtSecurityTokenHandler();
            JwtSecurityToken jwtToken;

            try
            {
                jwtToken = handler.ReadJwtToken(tokenString);
            }
            catch
            {
                return BadRequest("Invalid token format.");
            }

            DateTime expiresAt = DateTime.UtcNow.AddHours(1); // fallback

            var expClaim = jwtToken.Claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.Exp || c.Type == "exp");
            if (expClaim != null && long.TryParse(expClaim.Value, out var seconds))
            {
                expiresAt = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
            }

            // If already revoked, do nothing
            var existing = await _context.RevokedTokens.FirstOrDefaultAsync(rt => rt.Token == tokenString);
            if (existing == null)
            {
                _context.RevokedTokens.Add(new RevokedToken
                {
                    Token = tokenString,
                    ExpiresAt = expiresAt
                });

                await _context.SaveChangesAsync();
            }

            return Ok(new { message = "Logged out successfully" });
        }

        // Adding an admin for testing
        [HttpPost("create-admin")]
        public async Task<IActionResult> CreateAdmin()
        {
            var passwordHasher = new PasswordHasher<User>();
            var adminRole = await _context.Roles.FirstOrDefaultAsync(r => r.Name == "Admin");

            var user = new User
            {
                Email = "admin@cellars.com",
                Name = "System Admin",
                RoleId = adminRole!.RoleId,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            user.PasswordHash = passwordHasher.HashPassword(user, "AdminPassword123!");

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            // create admin profile
            var adminProfile = new Admin
            {
                UserId = user.UserId,
                StaffTitle = "System Administrator"
            };

            _context.Admins.Add(adminProfile);
            await _context.SaveChangesAsync();

            return Ok("Admin user created.");
        }

        private string GenerateJwtToken(User user, string roleName, out DateTime expiresAt)
        {
            var jwtSection = _config.GetSection("Jwt");
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSection["Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var expiresMinutes = int.Parse(jwtSection["ExpireMinutes"] ?? "60");
            expiresAt = DateTime.UtcNow.AddMinutes(expiresMinutes);

            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim(ClaimTypes.Role, roleName)
            };

            var token = new JwtSecurityToken(
                issuer: jwtSection["Issuer"],
                audience: jwtSection["Audience"],
                claims: claims,
                expires: expiresAt,
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
