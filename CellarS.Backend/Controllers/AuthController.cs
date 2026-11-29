using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using CellarS.Backend.Data;
using CellarS.Backend.Models;
using CellarS.Backend.Models.DTO;
using CellarS.Backend.Services;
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
        private readonly IWebHostEnvironment _environment;
        private readonly IVerificationEmailSender _verificationEmailSender;
        private readonly ILogger<AuthController> _logger;
        private readonly GoogleIdTokenVerifier _googleTokenVerifier;

        public AuthController(
            AppDbContext context,
            IPasswordHasher<User> passwordHasher,
            IConfiguration config,
            IWebHostEnvironment environment,
            IVerificationEmailSender verificationEmailSender,
            ILogger<AuthController> logger,
            GoogleIdTokenVerifier googleTokenVerifier)
        {
            _context = context;
            _passwordHasher = passwordHasher;
            _config = config;
            _environment = environment;
            _verificationEmailSender = verificationEmailSender;
            _logger = logger;
            _googleTokenVerifier = googleTokenVerifier;
        }
        
        [Authorize]
        [HttpGet("/api/me")]
        public async Task<ActionResult<object>> Me()
        {
            var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
                ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!int.TryParse(subject, out var userId))
            {
                return Unauthorized(new { error = "Invalid user token." });
            }

            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.UserId == userId && u.IsActive);

            if (user == null)
            {
                return Unauthorized(new { error = "User account is unavailable." });
            }

            return Ok(new
            {
                user = new AuthUserResponse
                {
                    Id = user.UserId.ToString(),
                    Name = user.Name,
                    Email = user.Email,
                    Role = user.Role.Name,
                    UseDyslexicFont = user.UseDyslexicFont,
                    FontPreference = user.FontPreference,
                    ProfilePictureUrl = user.ProfilePictureUrl
                }
            });
        }

        // Post: api/auth/register
        [HttpPost("register")]
        public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request)
        {
            if (!request.Agreed)
            {
                return BadRequest(new { error = "You must agree to the terms." });
            }

            if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new { error = "Name, email, and password are required." });
            }

            var allowEducatorRegistration =
                _environment.IsDevelopment()
                && _config.GetValue<bool>(
                    "DevelopmentFeatures:AllowEducatorRegistration");

            var roleName =
                request.RoleName?.Trim().ToLowerInvariant() switch
                {
                    "reader" => "Reader",
                    "student" => "Student",
                    "publisher" => "Publisher",
                    "educator" when allowEducatorRegistration => "Educator",
                    _ => null
                };

            if (roleName is null)
            {
                return BadRequest(new
                {
                    error = "Registration is not available for this role."
                });
            }

            var email = request.Email.Trim().ToLowerInvariant();
            var existing = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (existing != null)
            {
                return BadRequest(new { error = "Email is already registered." });
            }

            var role = await _context.Roles.FirstOrDefaultAsync(r => r.Name == roleName);
            if (role == null)
            {
                return BadRequest(new { error = $"Role '{roleName}' does not exist." });
            }

            // Create user
            var user = new User
            {
                Email = email,
                Name = request.Name.Trim(),
                RoleId = role.RoleId,
                CreatedAt = DateTime.UtcNow,
                IsActive = true,
                EmailVerified = false,
                ProfilePictureUrl = null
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

            var emailSent = await IssueAndSendVerificationAsync(user);
            return Ok(new
            {
                requiresEmailVerification = true,
                message = emailSent
                    ? "Your account was created. Check your email for a verification link before signing in."
                    : "Your account was created, but the verification email could not be sent right now. Try resending it later."
            });
        }

        // Post: api/auth/login
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            {
                return BadRequest(new { error = "Email and password are required." });
            }

            var email = request.Email.Trim().ToLowerInvariant();
            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == email);

            if (user == null || !user.IsActive)
            {
                return Unauthorized(new { error = "Invalid email or password." });
            }

            var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
            if (result == PasswordVerificationResult.Failed)
            {
                return Unauthorized(new { error = "Invalid email or password." });
            }

            if (!user.EmailVerified)
            {
                return Unauthorized(new
                {
                    error = "Verify your email before signing in.",
                    code = "email_verification_required"
                });
            }

            var token = GenerateJwtToken(user, user.Role.Name, out var expiresAt);

            return new AuthResponse
            {
                AccessToken = token,
                TokenType = "Bearer",
                ExpiresAt = expiresAt,
                User = new AuthUserResponse
                {
                    Id = user.UserId.ToString(),
                    Name = user.Name,
                    Email = user.Email,
                    Role = user.Role.Name,
                    UseDyslexicFont = user.UseDyslexicFont,
                    FontPreference = user.FontPreference,
                    ProfilePictureUrl = user.ProfilePictureUrl
                }
            };
        }

        [HttpPost("google")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResponse>> LoginWithGoogle(
            [FromBody] GoogleLoginRequest request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.IdToken) || request.IdToken.Length > 16_384)
                return BadRequest(new { error = "A valid Google identity token is required." });
            if (string.IsNullOrWhiteSpace(request.Nonce) || request.Nonce.Length > 256)
                return BadRequest(new { error = "A valid sign-in nonce is required." });

            JwtSecurityToken googleToken;
            try
            {
                googleToken = await _googleTokenVerifier.VerifyAsync(request.IdToken, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Google sign-in is not configured." });
            }
            catch (SecurityTokenException)
            {
                return Unauthorized(new { error = "Google sign-in could not verify this account." });
            }
            catch (HttpRequestException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Google sign-in is temporarily unavailable." });
            }

            var tokenNonce = googleToken.Claims.FirstOrDefault(claim => claim.Type == "nonce")?.Value;
            if (!string.Equals(tokenNonce, request.Nonce, StringComparison.Ordinal))
                return Unauthorized(new { error = "Google sign-in could not verify this request." });

            var email = googleToken.Claims.FirstOrDefault(claim => claim.Type == "email")?.Value?.Trim().ToLowerInvariant();
            var emailVerified = googleToken.Claims.FirstOrDefault(claim => claim.Type == "email_verified")?.Value;
            var subject = googleToken.Claims.FirstOrDefault(claim => claim.Type == "sub")?.Value;
            if (string.IsNullOrWhiteSpace(subject)
                || string.IsNullOrWhiteSpace(email)
                || !string.Equals(emailVerified, "true", StringComparison.OrdinalIgnoreCase))
                return Unauthorized(new { error = "Google must provide a verified email address." });

            var user = await _context.Users.Include(item => item.Role)
                .FirstOrDefaultAsync(item => item.Email == email, cancellationToken);
            if (user != null && !user.IsActive)
                return Unauthorized(new { error = "This CellarS account is unavailable." });

            if (user == null)
            {
                if (!request.Agreed)
                    return BadRequest(new { error = "Agree to the Terms & Conditions and Privacy Policy before creating your account." });
                var role = await _context.Roles.FirstOrDefaultAsync(item => item.Name == "Reader", cancellationToken);
                if (role == null) return StatusCode(StatusCodes.Status500InternalServerError);
                var displayName = googleToken.Claims.FirstOrDefault(claim => claim.Type == "name")?.Value?.Trim();
                user = new User
                {
                    Name = string.IsNullOrWhiteSpace(displayName) ? email.Split('@')[0] : displayName,
                    Email = email,
                    RoleId = role.RoleId,
                    Role = role,
                    CreatedAt = DateTime.UtcNow,
                    IsActive = true,
                    EmailVerified = true,
                    ProfilePictureUrl = googleToken.Claims.FirstOrDefault(claim => claim.Type == "picture")?.Value
                };
                user.PasswordHash = _passwordHasher.HashPassword(user, Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
                var reader = new Reader { User = user, MaxLoans = 5, DefaultLoanDays = 14 };
                user.ReaderProfile = reader;
                _context.Users.Add(user);
                await _context.SaveChangesAsync(cancellationToken);
            }
            else
            {
                user.EmailVerified = true;
                await _context.SaveChangesAsync(cancellationToken);
            }

            var accessToken = GenerateJwtToken(user, user.Role.Name, out var expiresAt);
            return Ok(new AuthResponse
            {
                AccessToken = accessToken,
                TokenType = "Bearer",
                ExpiresAt = expiresAt,
                User = new AuthUserResponse
                {
                    Id = user.UserId.ToString(),
                    Name = user.Name,
                    Email = user.Email,
                    Role = user.Role.Name,
                    UseDyslexicFont = user.UseDyslexicFont,
                    FontPreference = user.FontPreference,
                    ProfilePictureUrl = user.ProfilePictureUrl
                }
            });
        }

        [HttpGet("verify-email")]
        public async Task<IActionResult> VerifyEmail([FromQuery] string email, [FromQuery] string token)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
            {
                return VerificationError("This verification link is incomplete.");
            }

            var user = await FindPendingVerificationAsync(email, token);
            if (user == null)
            {
                var alreadyVerified = await _context.Users.AnyAsync(
                    item => item.Email == email.Trim().ToLowerInvariant() && item.EmailVerified);
                return alreadyVerified
                    ? Content(VerificationPage(true, "Your email is already verified. You can sign in to CellarS."), "text/html")
                    : VerificationError("This verification link is invalid or expired. Return to CellarS and request a new one.");
            }

            // Show a confirmation form first. Mail-security scanners often open links automatically.
            return Content(VerificationConfirmPage(user.Email, token), "text/html");
        }

        [HttpPost("verify-email")]
        public async Task<IActionResult> ConfirmEmail([FromForm] string email, [FromForm] string token)
        {
            var user = await FindPendingVerificationAsync(email, token);
            if (user == null)
            {
                return VerificationError("This verification link is invalid or expired. Return to CellarS and request a new one.");
            }

            user.EmailVerified = true;
            user.EmailVerificationTokenHash = null;
            user.EmailVerificationExpiresAt = null;
            await _context.SaveChangesAsync();
            return Content(VerificationPage(true, "Your email is verified. You can return to CellarS and sign in."), "text/html");
        }

        [HttpPost("resend-verification")]
        public async Task<IActionResult> ResendVerification([FromBody] ResendVerificationRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.Email))
            {
                var email = request.Email.Trim().ToLowerInvariant();
                var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);
                if (user is { EmailVerified: false, IsActive: true })
                {
                    var emailSent = await IssueAndSendVerificationAsync(user);
                    if (!emailSent)
                    {
                        return StatusCode(StatusCodes.Status503ServiceUnavailable,
                            new { error = "Email delivery is temporarily unavailable. Please try again later." });
                    }
                }
            }

            return Ok(new { message = "If the account needs verification, a new email has been sent." });
        }

        [HttpPost("request-password-reset")]
        public async Task<IActionResult> RequestPasswordReset([FromBody] ResendVerificationRequest request)
        {
            const string responseMessage = "If an active verified account uses that email, a password reset link has been sent.";
            if (string.IsNullOrWhiteSpace(request.Email)) return Ok(new { message = responseMessage });

            var email = request.Email.Trim().ToLowerInvariant();
            var user = await _context.Users.FirstOrDefaultAsync(item =>
                item.Email == email && item.IsActive && item.EmailVerified);
            if (user is null) return Ok(new { message = responseMessage });

            var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var resetUrl = BuildPasswordResetUrl(user.Email, rawToken);
            if (string.IsNullOrWhiteSpace(resetUrl))
            {
                _logger.LogError("Password reset URL is not configured for this environment.");
                return Ok(new { message = responseMessage });
            }

            user.PasswordResetTokenHash = HashVerificationToken(rawToken);
            user.PasswordResetExpiresAt = DateTime.UtcNow.AddMinutes(30);
            await _context.SaveChangesAsync();

            try
            {
                await _verificationEmailSender.SendPasswordResetAsync(user, resetUrl, HttpContext.RequestAborted);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Could not send a password-reset email for user {UserId}.", user.UserId);
            }
            return Ok(new { message = responseMessage });
        }

        [HttpGet("reset-password")]
        public async Task<IActionResult> ResetPassword([FromQuery] string email, [FromQuery] string token)
        {
            SetPasswordResetHeaders();
            if (!await IsPasswordResetTokenValidAsync(email, token))
                return PasswordResetPage(false, "This password-reset link is invalid or expired. Request a new one in CellarS.");

            return Content(PasswordResetFormPage(email, token), "text/html");
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> CompletePasswordReset(
            [FromForm] string email, [FromForm] string token, [FromForm] string password)
        {
            SetPasswordResetHeaders();
            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
                return PasswordResetPage(false, "Choose a password with at least 8 characters.");

            var normalizedEmail = email?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalizedEmail) || string.IsNullOrWhiteSpace(token))
                return PasswordResetPage(false, "This password-reset link is invalid or expired. Request a new one in CellarS.");

            var tokenHash = HashVerificationToken(token);
            var user = await _context.Users.FirstOrDefaultAsync(item => item.Email == normalizedEmail
                && item.IsActive && item.EmailVerified && item.PasswordResetTokenHash == tokenHash
                && item.PasswordResetExpiresAt > DateTime.UtcNow);
            if (user is null)
                return PasswordResetPage(false, "This password-reset link is invalid or expired. Request a new one in CellarS.");

            var newPasswordHash = _passwordHasher.HashPassword(user, password);
            var now = DateTime.UtcNow;
            // Recheck the token in the update so concurrent requests cannot reuse it.
            var updatedRows = await _context.Users
                .Where(item => item.UserId == user.UserId && item.IsActive && item.EmailVerified
                    && item.PasswordResetTokenHash == tokenHash && item.PasswordResetExpiresAt > now)
                .ExecuteUpdateAsync(updates => updates
                    .SetProperty(item => item.PasswordHash, newPasswordHash)
                    .SetProperty(item => item.PasswordResetTokenHash, (string?)null)
                    .SetProperty(item => item.PasswordResetExpiresAt, (DateTime?)null));
            if (updatedRows != 1)
                return PasswordResetPage(false, "This password-reset link is invalid or expired. Request a new one in CellarS.");
            return PasswordResetPage(true, "Your password has been reset. Return to CellarS and sign in with your new password.");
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
            // Disabled by default. Do not enable this endpoint while the API
            // is publicly reachable through a tunnel or other public address.
            if (!_environment.IsDevelopment()
                || !_config.GetValue<bool>("DevelopmentFeatures:AllowCreateAdmin"))
            {
                return NotFound();
            }

            var adminRole = await _context.Roles.FirstOrDefaultAsync(r => r.Name == "Admin");
            if (adminRole == null)
            {
                return BadRequest(new { error = "Admin role is not configured." });
            }

            if (await _context.Users.AnyAsync(u => u.Email == "admin@cellars.com"))
            {
                return Conflict(new { error = "The development admin account already exists." });
            }

            var passwordHasher = new PasswordHasher<User>();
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

        private async Task<bool> IssueAndSendVerificationAsync(User user)
        {
            var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            user.EmailVerificationTokenHash = HashVerificationToken(rawToken);
            user.EmailVerificationExpiresAt = DateTime.UtcNow.AddHours(
                _config.GetValue<int?>("Email:VerificationLifetimeHours") ?? 24);
            await _context.SaveChangesAsync();

            var baseUrl = _config["Email:VerificationBaseUrl"];
            var verificationPath = Url.ActionLink(nameof(VerifyEmail), values: new { email = user.Email, token = rawToken });
            var verificationUrl = !string.IsNullOrWhiteSpace(baseUrl)
                ? $"{baseUrl.TrimEnd('/')}?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(rawToken)}"
                : verificationPath;

            if (string.IsNullOrWhiteSpace(verificationUrl))
            {
                throw new InvalidOperationException("Email:VerificationBaseUrl must be configured when the verification URL cannot be generated from the request.");
            }

            try
            {
                await _verificationEmailSender.SendVerificationAsync(user, verificationUrl, HttpContext.RequestAborted);
                return true;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Could not send a verification email for user {UserId}.", user.UserId);
                return false;
            }
        }

        private async Task<User?> FindPendingVerificationAsync(string email, string token)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
            {
                return null;
            }

            var normalizedEmail = email.Trim().ToLowerInvariant();
            var user = await _context.Users.FirstOrDefaultAsync(item => item.Email == normalizedEmail);
            if (user is null || user.EmailVerified)
            {
                return null;
            }

            var tokenHash = HashVerificationToken(token);
            return user.EmailVerificationTokenHash == tokenHash
                && user.EmailVerificationExpiresAt > DateTime.UtcNow
                    ? user
                    : null;
        }

        private async Task<User?> FindPasswordResetUserAsync(string email, string token)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token)) return null;
            var normalizedEmail = email.Trim().ToLowerInvariant();
            var tokenHash = HashVerificationToken(token);
            return await _context.Users.FirstOrDefaultAsync(item =>
                item.Email == normalizedEmail && item.IsActive && item.EmailVerified
                && item.PasswordResetTokenHash == tokenHash
                && item.PasswordResetExpiresAt > DateTime.UtcNow);
        }

        private async Task<bool> IsPasswordResetTokenValidAsync(string email, string token) =>
            await FindPasswordResetUserAsync(email, token) is not null;

        private string? BuildPasswordResetUrl(string email, string token)
        {
            var configuredUrl = _config["Email:PasswordResetBaseUrl"]
                ?? _config["Email:VerificationBaseUrl"];
            if (!string.IsNullOrWhiteSpace(configuredUrl)
                && Uri.TryCreate(configuredUrl, UriKind.Absolute, out var configuredUri)
                && configuredUri.Scheme == Uri.UriSchemeHttps
                && !string.IsNullOrWhiteSpace(configuredUri.Host))
            {
                var builder = new UriBuilder(configuredUri);
                if (string.IsNullOrWhiteSpace(_config["Email:PasswordResetBaseUrl"]))
                {
                    var parent = builder.Path[..Math.Max(0, builder.Path.LastIndexOf('/'))];
                    builder.Path = $"{parent}/reset-password";
                }
                builder.Query = $"email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
                builder.Fragment = string.Empty;
                return builder.Uri.AbsoluteUri;
            }

            return _environment.IsDevelopment()
                ? Url.ActionLink(nameof(ResetPassword), values: new { email, token })
                : null;
        }

        private void SetPasswordResetHeaders()
        {
            Response.Headers.CacheControl = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
        }

        private static ContentResult PasswordResetPage(bool succeeded, string message)
        {
            var safeMessage = System.Net.WebUtility.HtmlEncode(message);
            var heading = succeeded ? "Password reset complete" : "Password reset unavailable";
            return new ContentResult
            {
                Content = $"<!doctype html><html lang=\"en\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>{heading} | CellarS</title><body style=\"font:16px system-ui;max-width:560px;margin:12vh auto;padding:24px;color:#182323\"><h1>{heading}</h1><p>{safeMessage}</p></body></html>",
                ContentType = "text/html",
                StatusCode = succeeded ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest
            };
        }

        private static string PasswordResetFormPage(string email, string token)
        {
            var safeEmail = System.Net.WebUtility.HtmlEncode(email);
            var safeToken = System.Net.WebUtility.HtmlEncode(token);
            return $"<!doctype html><html lang=\"en\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>Reset password | CellarS</title><body style=\"font:16px system-ui;max-width:560px;margin:12vh auto;padding:24px;color:#182323\"><h1>Reset your password</h1><p>Choose a new password with at least 8 characters.</p><form method=\"post\" action=\"/api/auth/reset-password\"><input type=\"hidden\" name=\"email\" value=\"{safeEmail}\"><input type=\"hidden\" name=\"token\" value=\"{safeToken}\"><label>New password<br><input type=\"password\" name=\"password\" minlength=\"8\" autocomplete=\"new-password\" required style=\"font:inherit;padding:10px;margin:10px 0;width:100%;box-sizing:border-box\"></label><button style=\"padding:12px 18px;background:#176b45;color:white;border:0;border-radius:8px;font:inherit\" type=\"submit\">Save new password</button></form></body></html>";
        }

        private IActionResult VerificationError(string message) => new ContentResult
        {
            Content = VerificationPage(false, message),
            ContentType = "text/html",
            StatusCode = StatusCodes.Status400BadRequest
        };

        private static string VerificationConfirmPage(string email, string token)
        {
            var safeEmail = System.Net.WebUtility.HtmlEncode(email);
            var safeToken = System.Net.WebUtility.HtmlEncode(token);
            return $"<!doctype html><html lang=\"en\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>Confirm email | CellarS</title><body style=\"font:16px system-ui;max-width:560px;margin:12vh auto;padding:24px;color:#182323\"><h1>Confirm your email</h1><p>Tap the button to finish verifying your CellarS account.</p><form method=\"post\" action=\"/api/auth/verify-email\"><input type=\"hidden\" name=\"email\" value=\"{safeEmail}\"><input type=\"hidden\" name=\"token\" value=\"{safeToken}\"><button style=\"padding:12px 18px;background:#176b45;color:white;border:0;border-radius:8px;font:inherit\" type=\"submit\">Verify email</button></form></body></html>";
        }

        private static string HashVerificationToken(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        private static string VerificationPage(bool succeeded, string message)
        {
            var heading = succeeded ? "Email verified" : "Verification link unavailable";
            var color = succeeded ? "#176b45" : "#8a3b12";
            var safeMessage = System.Net.WebUtility.HtmlEncode(message);
            return $"<!doctype html><html lang=\"en\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>{heading} | CellarS</title><body style=\"font:16px system-ui;max-width:560px;margin:12vh auto;padding:24px;color:#182323\"><h1 style=\"color:{color}\">{heading}</h1><p>{safeMessage}</p></body></html>";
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

    public sealed record GoogleLoginRequest(string IdToken, bool Agreed, string? Nonce);
}
