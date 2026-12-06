using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using BSS.Domain.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace BSS.Api.Security;

public class AgentApiKeyAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "AgentApiKey";
    public const string PolicyName = "AgentOrAdmin";
    private readonly IOptionsMonitor<DeviceAgentOptions> _agentOpts;

    public AgentApiKeyAuthHandler(
        IOptionsMonitor<DeviceAgentOptions> agentOpts,
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
        _agentOpts = agentOpts;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Agent-Key", out var providedKey))
            return Task.FromResult(AuthenticateResult.NoResult());

        var expected = _agentOpts.CurrentValue.AgentApiKey;
        if (string.IsNullOrWhiteSpace(expected))
            return Task.FromResult(AuthenticateResult.Fail("Agent API Key is not configured."));

        var providedBytes = Encoding.UTF8.GetBytes(providedKey.ToString());
        var expectedBytes = Encoding.UTF8.GetBytes(expected);

        if (providedBytes.Length != expectedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes))
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid X-Agent-Key."));
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, "ZKTecoDeviceAgent"),
            new Claim(ClaimTypes.Role, "DeviceAgent")
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
