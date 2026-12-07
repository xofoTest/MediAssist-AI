using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MediAssist.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace MediAssist.Infrastructure.Identity;

public sealed record AuthTokens(string AccessToken, string RefreshToken, DateTimeOffset AccessTokenExpiresAt);
public sealed record RegistrationResult(AuthTokens? Tokens, IReadOnlyList<string> Errors);

public sealed class AuthenticationService(
    UserManager<ApplicationUser> userManager,
    MediAssistDbContext dbContext,
    IConfiguration configuration)
{
    private static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);

    public async Task<RegistrationResult> RegisterAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = new ApplicationUser { UserName = email.Trim(), Email = email.Trim(), LockoutEnabled = true };
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            return new RegistrationResult(null, result.Errors.Select(error => error.Code).ToArray());
        }

        return new RegistrationResult(await IssueTokensAsync(user, null, cancellationToken), []);
    }

    public async Task<AuthTokens?> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            return null;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return null;
        }

        if (!await userManager.CheckPasswordAsync(user, password))
        {
            await userManager.AccessFailedAsync(user);
            return null;
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return await IssueTokensAsync(user, null, cancellationToken);
    }

    public async Task<AuthTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = HashToken(refreshToken);
        var now = DateTimeOffset.UtcNow;
        var storedToken = await dbContext.RefreshTokens.AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);
        if (storedToken is null)
        {
            return null;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (storedToken.RevokedAt is not null || storedToken.ExpiresAt <= now)
        {
            await RevokeFamilyAsync(storedToken.FamilyId, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var consumed = await dbContext.RefreshTokens
            .Where(token => token.Id == storedToken.Id && token.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAt, now), cancellationToken);
        if (consumed != 1)
        {
            await RevokeFamilyAsync(storedToken.FamilyId, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var user = await userManager.FindByIdAsync(storedToken.UserId.ToString());
        if (user is null)
        {
            await RevokeFamilyAsync(storedToken.FamilyId, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var tokens = await IssueTokensAsync(user, storedToken.FamilyId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return tokens;
    }

    public async Task RevokeAsync(string refreshToken, Guid userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = HashToken(refreshToken);
        var token = await dbContext.RefreshTokens.SingleOrDefaultAsync(
            item => item.TokenHash == hash && item.UserId == userId, cancellationToken);
        if (token is not null && token.RevokedAt is null)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<AuthTokens> IssueTokensAsync(ApplicationUser user, Guid? familyId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var accessExpiry = now.Add(AccessLifetime);
        var refreshPlain = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            FamilyId = familyId ?? Guid.NewGuid(),
            TokenHash = HashToken(refreshPlain),
            ExpiresAt = now.Add(RefreshLifetime),
            CreatedAt = now
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        var issuer = configuration["Jwt:Issuer"] ?? "MediAssist";
        var audience = configuration["Jwt:Audience"] ?? "MediAssist.Client";
        var key = configuration["Jwt:SigningKey"]!;
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(issuer, audience, claims, now.UtcDateTime, accessExpiry.UtcDateTime, credentials);
        return new AuthTokens(new JwtSecurityTokenHandler().WriteToken(jwt), refreshPlain, accessExpiry);
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await dbContext.RefreshTokens.Where(token => token.FamilyId == familyId && token.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAt, now), cancellationToken);
    }

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
