using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Entitlements;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public sealed class ContractService : IContractService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public ContractService(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    private static string SubscriptionPlanCodeFor(CustomerContract contract) => $"contract:{contract.ContractNumber}";

    public async Task<CustomerContract> ActivateAsync(Guid contractId, string actorId, CancellationToken ct = default)
    {
        var contract = await _db.CustomerContracts.FirstOrDefaultAsync(c => c.Id == contractId, ct)
            ?? throw new BillingNotFoundException("Contract not found.");

        if (contract.Status != ContractStatus.Draft)
        {
            throw new BillingConflictException("CONTRACT_NOT_DRAFT", "Draft 상태의 계약만 activate할 수 있습니다.");
        }

        var now = DateTime.UtcNow;
        var subscription = new Subscription
        {
            TenantId = contract.TenantId,
            PlanCode = SubscriptionPlanCodeFor(contract),
            Status = SubscriptionStatus.Active,
            StartsAtUtc = contract.StartsOn,
            EndsAtUtc = contract.EndsOn,
        };
        _db.Subscriptions.Add(subscription);

        contract.Status = ContractStatus.Active;
        contract.UpdatedAtUtc = now;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.ContractActivated,
            "CustomerContract", contract.Id.ToString(), tenantId: contract.TenantId,
            metadata: new { contract.ContractNumber, subscriptionId = subscription.Id }, ct: ct);

        return contract;
    }

    public async Task<CustomerContract> EndAsync(Guid contractId, string actorId, CancellationToken ct = default)
        => await TerminateAsync(contractId, actorId, ContractStatus.Ended, AuditActions.ContractEnded, ct);

    public async Task<CustomerContract> CancelAsync(Guid contractId, string actorId, CancellationToken ct = default)
        => await TerminateAsync(contractId, actorId, ContractStatus.Cancelled, AuditActions.ContractCancelled, ct);

    private async Task<CustomerContract> TerminateAsync(
        Guid contractId, string actorId, ContractStatus targetStatus, string auditAction, CancellationToken ct)
    {
        var contract = await _db.CustomerContracts.FirstOrDefaultAsync(c => c.Id == contractId, ct)
            ?? throw new BillingNotFoundException("Contract not found.");

        if (contract.Status is ContractStatus.Ended or ContractStatus.Cancelled)
        {
            throw new BillingConflictException("CONTRACT_ALREADY_TERMINATED", "이미 종료/취소된 계약입니다.");
        }

        var now = DateTime.UtcNow;

        // 계약 종료/취소는 스펙 표에서 "구독기능 종료"를 즉시 허용하므로, 해당 Subscription을 바로 만료시킨다
        // (미납/grace로 인한 제한과는 다르게, 여기서는 EntitlementIssuer의 기존 grace 파이프라인이
        //  그대로 도는 것을 허용한다 — 즉시 기능이 꺼지는 게 아니라 grace 기간 뒤에 꺼진다).
        var subscription = await _db.Subscriptions
            .Where(s => s.TenantId == contract.TenantId && s.PlanCode == SubscriptionPlanCodeFor(contract))
            .OrderByDescending(s => s.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (subscription is not null && (subscription.EndsAtUtc is null || subscription.EndsAtUtc > now))
        {
            subscription.EndsAtUtc = now;
            subscription.UpdatedAtUtc = now;
        }

        contract.Status = targetStatus;
        contract.EndsOn = contract.EndsOn ?? now;
        contract.UpdatedAtUtc = now;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, auditAction,
            "CustomerContract", contract.Id.ToString(), tenantId: contract.TenantId,
            metadata: new { contract.ContractNumber }, ct: ct);

        return contract;
    }

    public async Task RestrictSubscriptionFeaturesAsync(Guid contractId, string actorId, CancellationToken ct = default)
    {
        var contract = await _db.CustomerContracts.FirstOrDefaultAsync(c => c.Id == contractId, ct)
            ?? throw new BillingNotFoundException("Contract not found.");

        var now = DateTime.UtcNow;
        var entitlements = await _db.FeatureEntitlements
            .Where(f => f.TenantId == contract.TenantId
                && f.FeatureCode != FeatureCodes.CoreLocalOperations
                && f.IsEnabled
                && (f.EndsAtUtc == null || f.EndsAtUtc > now))
            .ToListAsync(ct);

        foreach (var entitlement in entitlements)
        {
            entitlement.EndsAtUtc = now;
            entitlement.UpdatedAtUtc = now;
        }
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.ContractSubscriptionFeaturesRestricted,
            "CustomerContract", contract.Id.ToString(), tenantId: contract.TenantId,
            metadata: new { restrictedFeatureCodes = entitlements.Select(e => e.FeatureCode) }, ct: ct);
    }

    public async Task RestoreSubscriptionFeaturesAsync(Guid contractId, string actorId, CancellationToken ct = default)
    {
        var contract = await _db.CustomerContracts.FirstOrDefaultAsync(c => c.Id == contractId, ct)
            ?? throw new BillingNotFoundException("Contract not found.");

        var now = DateTime.UtcNow;
        // restrict가 EndsAtUtc를 "지금"으로 설정했던 row들(이미 지났거나 지금 막 만료된 것)만 되돌린다.
        var entitlements = await _db.FeatureEntitlements
            .Where(f => f.TenantId == contract.TenantId
                && f.FeatureCode != FeatureCodes.CoreLocalOperations
                && f.IsEnabled
                && f.EndsAtUtc != null && f.EndsAtUtc <= now)
            .ToListAsync(ct);

        foreach (var entitlement in entitlements)
        {
            entitlement.EndsAtUtc = null;
            entitlement.UpdatedAtUtc = now;
        }
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.ContractSubscriptionFeaturesRestored,
            "CustomerContract", contract.Id.ToString(), tenantId: contract.TenantId,
            metadata: new { restoredFeatureCodes = entitlements.Select(e => e.FeatureCode) }, ct: ct);
    }
}
