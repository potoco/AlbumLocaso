using FrontUI.Data;
using FrontUI.Models.Cloud;
using FrontUI.Services.Cloud.Security;
using Google.Apis.Drive.v3.Data;
using Microsoft.EntityFrameworkCore;

namespace FrontUI.Services.Cloud.SqlServer;

public class SqlCloudConnectionStore : ICloudConnectionStore
{
    private readonly ApplicationDbContext _dbContext;
    private readonly CloudTokenProtector _tokenProtector;

    public SqlCloudConnectionStore(
        ApplicationDbContext dbContext,
        CloudTokenProtector tokenProtector)
    {
        _dbContext = dbContext;
        _tokenProtector = tokenProtector;
    }

    public async Task SaveAsync(CloudConnection connection)
    {
        var entity = new CloudConnection
        {
            Id = connection.Id,

            UserId = connection.UserId,

            Provider = connection.Provider,

            ProviderAccountId = connection.ProviderAccountId,

            AccountEmail = connection.AccountEmail,

            AccessToken = _tokenProtector.Protect(
                connection.AccessToken),

            RefreshToken = string.IsNullOrEmpty(
                connection.RefreshToken)
                    ? null
                    : _tokenProtector.Protect(
                        connection.RefreshToken),

            ExpiresAt = connection.ExpiresAt,

            CreatedAt = connection.CreatedAt
        };

        var existing = await _dbContext.CloudConnections
            .FirstOrDefaultAsync(x => x.Id == entity.Id);

        if (existing == null)
        {
            await _dbContext.CloudConnections.AddAsync(entity);
        }
        else
        {
            _dbContext.Entry(existing)
                .CurrentValues.SetValues(entity);
        }

        await _dbContext.SaveChangesAsync();
    }

    public async Task<CloudConnection?> GetAsync(
        Guid connectionId, string userId)
    {
        var entity = await _dbContext.CloudConnections
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
            x.Id == connectionId &&
            x.UserId == userId);

        if (entity == null)
            return null;

        return new CloudConnection
        {
            Id = entity.Id,

            UserId = entity.UserId,

            Provider = entity.Provider,

            ProviderAccountId = entity.ProviderAccountId,

            AccountEmail = entity.AccountEmail,

            AccessToken = _tokenProtector.Unprotect(
                entity.AccessToken),

            RefreshToken = string.IsNullOrEmpty(
                entity.RefreshToken)
                    ? null
                    : _tokenProtector.Unprotect(
                        entity.RefreshToken),

            ExpiresAt = entity.ExpiresAt,

            CreatedAt = entity.CreatedAt
        };
    }
}