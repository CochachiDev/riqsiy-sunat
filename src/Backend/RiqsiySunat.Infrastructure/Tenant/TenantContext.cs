using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Tenant;

public class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }
    public Guid? UserId { get; private set; }
    public bool IsPlatformAdmin { get; private set; }

    public void SetContext(Guid tenantId, Guid? userId = null, bool isPlatformAdmin = false)
    {
        TenantId = tenantId;
        UserId = userId;
        IsPlatformAdmin = isPlatformAdmin;
    }
}
