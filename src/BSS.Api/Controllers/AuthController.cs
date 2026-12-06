using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BSS.Api.Security;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BSS.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IOptionsMonitor<AdminAuthOptions> _adminOpts;
    private readonly IOptionsMonitor<JwtOptions> _jwtOpts;

    public AuthController(IOptionsMonitor<AdminAuthOptions> adminOpts, IOptionsMonitor<JwtOptions> jwtOpts)
    {
        _adminOpts = adminOpts;
        _jwtOpts = jwtOpts;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public ActionResult<LoginResponse> Login([FromBody] LoginRequest request)
    {
        var admin = _adminOpts.CurrentValue;
        var jwt = _jwtOpts.CurrentValue;

        if (string.IsNullOrWhiteSpace(admin.Username) || string.IsNullOrWhiteSpace(admin.PasswordHash))
            return Problem("Admin authentication is not configured in AdminAuth options.", statusCode: 500);

        if (!string.Equals(request.Username, admin.Username, StringComparison.OrdinalIgnoreCase) ||
            !PasswordHasher.VerifyPassword(request.Password, admin.PasswordHash))
        {
            return Unauthorized(new { message = "Invalid username or password." });
        }

        var expires = DateTime.UtcNow.AddMinutes(Math.Max(15, jwt.ExpiryMinutes));
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, admin.Username),
            new Claim(ClaimTypes.Role, admin.Role)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            audience: jwt.Audience,
            claims: claims,
            expires: expires,
            signingCredentials: creds);

        var jwtString = new JwtSecurityTokenHandler().WriteToken(token);
        return Ok(new LoginResponse(jwtString, admin.Username, admin.Role, expires));
    }

    [HttpGet("me")]
    [Authorize]
    public ActionResult<object> Me()
        => Ok(new
        {
            username = User.Identity?.Name ?? "unknown",
            roles = User.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).ToList()
        });
}
