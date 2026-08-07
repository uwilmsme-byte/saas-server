using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public sealed class BillingAlertService : IBillingAlertService
{
    private readonly ControlPlaneDbContext _db;

    public BillingAlertService(ControlPlaneDbContext db) => _db = db;

    public async Task RaiseAsync(
        BillingAlertType type, BillingAlertSeverity severity, Guid tenantId,
        Guid? contractId, Guid? invoiceId, string dedupeKey, string message, CancellationToken ct = default)
    {
        var alreadyRaised = await _db.BillingAlerts.AnyAsync(
            a => a.TenantId == tenantId && a.AlertType == type && a.DedupeKey == dedupeKey, ct);
        if (alreadyRaised)
        {
            return;
        }

        _db.BillingAlerts.Add(new BillingAlert
        {
            TenantId = tenantId,
            CustomerContractId = contractId,
            InvoiceId = invoiceId,
            AlertType = type,
            Severity = severity,
            DedupeKey = dedupeKey,
            Message = message,
        });
        await _db.SaveChangesAsync(ct);
    }
}
