namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

/// <summary>
/// 청구 흐름에서 "요청 자체는 유효하지만 현재 상태로는 수행할 수 없는" 경우(예: Draft가 아닌
/// Invoice 재계산 시도) — 컨트롤러가 이를 잡아 409 Conflict + errorCode로 변환한다.
/// </summary>
public sealed class BillingConflictException : Exception
{
    public string ErrorCode { get; }

    public BillingConflictException(string errorCode, string message) : base(message)
    {
        ErrorCode = errorCode;
    }
}

/// <summary>요청한 대상(계약/청구 주기/청구서)을 찾을 수 없을 때 — 컨트롤러가 404로 변환한다.</summary>
public sealed class BillingNotFoundException : Exception
{
    public BillingNotFoundException(string message) : base(message)
    {
    }
}
