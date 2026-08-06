namespace Hubone.ControlPlane.Infrastructure.Services.Support;

/// <summary>보존기간이 지난 진단 번들을 스토리지+DB에서 정리한다. 실패한 항목은 Available로 남겨 다음 주기에 재시도한다.</summary>
public interface IBundleCleanupService
{
    /// <summary>정리 대상 개수, 성공, 실패 개수를 반환한다.</summary>
    Task<(int Considered, int Deleted, int Failed)> CleanupExpiredBundlesAsync(CancellationToken ct = default);
}
