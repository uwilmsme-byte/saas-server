// util.js — 화면 전반에서 쓰는 작은 헬퍼들.

function esc(value) {
  if (value === null || value === undefined) return "";
  return String(value)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function fmtDate(iso) {
  if (!iso) return "-";
  const d = new Date(iso);
  if (isNaN(d.getTime())) return "-";
  const pad = (n) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function fmtRelative(iso) {
  if (!iso) return "-";
  const diffMs = Date.now() - new Date(iso).getTime();
  const mins = Math.floor(diffMs / 60000);
  if (mins < 1) return "방금 전";
  if (mins < 60) return `${mins}분 전`;
  const hours = Math.floor(mins / 60);
  if (hours < 24) return `${hours}시간 전`;
  return `${Math.floor(hours / 24)}일 전`;
}

function fmtBytes(n) {
  if (n === null || n === undefined) return "-";
  const units = ["B", "KB", "MB", "GB", "TB"];
  let v = n, i = 0;
  while (v >= 1024 && i < units.length - 1) { v /= 1024; i++; }
  return `${v.toFixed(v >= 10 || i === 0 ? 0 : 1)}${units[i]}`;
}

const STATUS_PILL_CLASS = {
  Active: "pill-active", Pending: "pill-pending", Revoked: "pill-revoked", Suspended: "pill-suspended",
  Healthy: "pill-healthy", Warning: "pill-warning", Critical: "pill-critical", Unknown: "pill-unknown",
  Requested: "pill-pending", DeliveredToDevice: "pill-pending", AwaitingClinicApproval: "pill-warning",
  Approved: "pill-healthy", Rejected: "pill-revoked", Collecting: "pill-pending", Uploading: "pill-pending",
  Executing: "pill-pending", Completed: "pill-healthy", Expired: "pill-suspended", Failed: "pill-critical",
  Cancelled: "pill-suspended", Available: "pill-healthy", Deleted: "pill-suspended",
  Draft: "pill-pending", Retired: "pill-suspended", Ended: "pill-suspended",
  ReadyForReview: "pill-pending", Issued: "pill-healthy", PartiallyPaid: "pill-warning",
  Paid: "pill-healthy", Overdue: "pill-critical", Voided: "pill-suspended", WrittenOff: "pill-suspended",
};

// 화면 전체가 공유하는 기본 한글 라벨. 같은 영어 단어(Active 등)라도 도메인마다 뜻이 달라질 수 있어,
// 꼭 필요한 곳(계약/청구 상태 등)에는 statusPill(status, 커스텀맵)로 지역 오버라이드를 준다.
const COMMON_STATUS_LABELS = {
  Active: "활성", Pending: "대기중", Revoked: "회수됨", Suspended: "정지됨",
  Healthy: "정상", Warning: "경고", Critical: "위험", Unknown: "알 수 없음",
  Requested: "요청됨", DeliveredToDevice: "전달됨", AwaitingClinicApproval: "병원 승인 대기",
  Approved: "승인됨", Rejected: "거부됨", Collecting: "수집중", Uploading: "업로드중",
  Executing: "실행중", Completed: "완료됨", Expired: "만료됨", Failed: "실패",
  Cancelled: "취소됨", Available: "사용가능", Deleted: "삭제됨", Draft: "초안", Retired: "은퇴됨",
};

/**
 * 상태 뱃지. labels를 주면 그 도메인 전용 한글 라벨을 우선 쓰고(COMMON_STATUS_LABELS로 보강),
 * 없으면 공용 라벨만 쓴다 — 어느 쪽에도 없는 새 상태값은 원문 그대로 노출해 최소한 깨지지는 않는다.
 * 원문 영어 상태값은 title(마우스 오버)로 항상 확인할 수 있다.
 */
function statusPill(status, labels) {
  const cls = STATUS_PILL_CLASS[status] || "pill-unknown";
  const text = (labels && labels[status]) || COMMON_STATUS_LABELS[status] || status || "-";
  return `<span class="pill ${cls}" title="${esc(status || "")}">${esc(text)}</span>`;
}

function showToast(message) {
  let el = document.getElementById("toast");
  if (!el) {
    el = document.createElement("div");
    el.id = "toast";
    document.body.appendChild(el);
  }
  el.textContent = message;
  el.classList.add("show");
  clearTimeout(el._timer);
  el._timer = setTimeout(() => el.classList.remove("show"), 3000);
}

function showError(container, err) {
  container.innerHTML = `<div class="p-error">${esc(err.message || String(err))}</div>` + container.innerHTML;
}

// 감사 로그 action 코드(예: "device.enrolled")를 화면에 보여줄 한국어 문구로 바꾼다.
// 새 액션을 추가했는데 여기 안 넣으면 raw 코드가 그대로 노출될 뿐 에러는 안 나므로, 매핑을 깜빡
// 잊었다는 걸 알아채기 쉽게 label 뒤에 코드를 같이 남겨둔다(auditActionLabel의 fallback 참고).
const AUDIT_ACTION_LABELS = {
  "tenant.created": "가입병원 등록됨",
  "site.created": "지점 등록됨",
  "enrollment_token.issued": "등록 토큰 발급됨",
  "device.enrolled": "병원 서버 등록됨",
  "device.revoked": "병원 서버 회수됨",
  "entitlement.changed": "Entitlement 변경됨",

  "usage.policy.changed": "사용량 정책 변경됨",
  "usage.hard_limit.changed": "사용량 한도 변경됨",
  "usage.manual_adjustment": "사용량 수동 조정됨",
  "usage.rate_card.created": "Rate Card 생성됨",
  "usage.rate_card.activated": "Rate Card 발행됨",
  "usage.rate_card.retired": "Rate Card 은퇴됨",
  "usage.catalog_entry.created": "서비스 카탈로그 항목 추가됨",
  "usage.catalog_entry.updated": "서비스 카탈로그 항목 수정됨",
  "plan.created": "플랜 생성됨",
  "plan.updated": "플랜 수정됨",
  "plan.activated": "플랜 활성화됨",
  "plan.retired": "플랜 은퇴됨",
  "tenant.subscription.changed": "가입병원 플랜 배정/변경됨",
  "usage.plan_allowance.changed": "플랜 기본 포함량 변경됨",
  "usage.plan_allowance.deleted": "플랜 기본 포함량 삭제됨",
  "usage.event.permanently_rejected": "사용량 이벤트 영구 거부됨",
  "device.sync_failure.repeated": "병원 서버 동기화 반복 실패",
  "usage.offline_emergency_allowance.exceeded": "오프라인 비상한도 초과됨",
  "tenant_portal_api_key.issued": "병원 포털 API 키 발급됨",
  "tenant_portal_api_key.revoked": "병원 포털 API 키 회수됨",

  "release.created": "릴리스 생성됨",
  "release.published": "릴리스 배포됨",
  "release.withdrawn": "릴리스 회수됨",
  "deployment.created": "배포 작업 생성됨",
  "deployment.paused": "배포 작업 일시중지됨",
  "deployment.resumed": "배포 작업 재개됨",
  "deployment.cancelled": "배포 작업 취소됨",
  "device_update_policy.changed": "업데이트 정책 변경됨",
  "device_update_command.issued": "업데이트 명령 발행됨",
  "update_attempt.rolled_back": "업데이트 롤백됨",
  "update_attempt.failed": "업데이트 실패",

  "diagnostic_request.created": "진단 요청 생성됨",
  "diagnostic_request.cancelled": "진단 요청 취소됨",
  "diagnostic_request.approved": "진단 요청 승인됨",
  "diagnostic_request.rejected": "진단 요청 거부됨",
  "diagnostic_bundle.uploaded": "진단 번들 업로드됨",
  "diagnostic_bundle.download_url_issued": "진단 번들 다운로드 링크 발급됨",
  "diagnostic_bundle.deleted": "진단 번들 삭제됨",
  "remote_action.requested": "원격조치 요청됨",
  "remote_action.approved": "원격조치 승인됨",
  "remote_action.rejected": "원격조치 거부됨",
  "remote_action.cancelled": "원격조치 취소됨",
  "remote_action.completed": "원격조치 완료됨",

  "tenant_signup_request.submitted": "가입 신청 접수됨",
  "tenant_signup_request.approved": "가입 신청 승인됨",
  "tenant_signup_request.rejected": "가입 신청 거부됨",

  "billing.product.created": "상품 생성됨",
  "billing.product.updated": "상품 수정됨",
  "billing.contract.created": "계약 생성됨",
  "billing.contract.updated": "계약 수정됨",
  "billing.contract.activated": "계약 활성화됨",
  "billing.contract.ended": "계약 종료됨",
  "billing.contract.cancelled": "계약 취소됨",
  "billing.contract.subscription_features_restricted": "구독 기능 제한됨(미납)",
  "billing.contract.subscription_features_restored": "구독 기능 제한 해제됨",
  "billing.period.generated": "청구 주기 생성됨",
  "billing.invoice.draft_created": "청구서 초안 생성됨",
  "billing.invoice.recalculated": "청구서 재계산됨",
  "billing.invoice.submitted_for_review": "청구서 검토 요청됨",
  "billing.invoice.issued": "청구서 발행됨",
  "billing.invoice.voided": "청구서 취소됨",
  "billing.payment.recorded": "입금 기록됨",
  "billing.adjustment.created": "요금 조정 등록됨",
};

// ── 5단계(구독·과금·청구) 전용 라벨. Status는 statusPill()의 두 번째 인자로 넘긴다. ──

const CONTRACT_STATUS_LABELS = {
  Draft: "초안", Active: "진행중", Suspended: "일시중지", Ended: "종료됨", Cancelled: "취소됨",
};

const INVOICE_STATUS_LABELS = {
  Draft: "초안", ReadyForReview: "검토 대기", Issued: "발행됨", PartiallyPaid: "부분 납부",
  Paid: "완납", Overdue: "연체", Voided: "취소됨", WrittenOff: "탕감 처리됨",
};

const BILLING_PERIOD_STATUS_LABELS = {
  Open: "대기중", Calculating: "계산중", Draft: "초안(미발행)", Finalized: "확정됨", Voided: "취소됨",
};

const PRODUCT_TYPE_LABELS = { OneTime: "일회성", Recurring: "정기구독", Metered: "종량제" };
const CONTRACT_LINE_BILLING_TYPE_LABELS = PRODUCT_TYPE_LABELS;
const BILLING_CYCLE_LABELS = { Monthly: "매월", Quarterly: "분기(3개월)", Yearly: "매년" };
const BILLING_UNIT_LABELS = {
  Month: "월", Year: "년", Each: "건", Seconds: "초", Tokens: "토큰", Messages: "건(메시지)",
};
const DISCOUNT_TYPE_LABELS = { None: "없음", FixedAmount: "정액 할인", Percentage: "정률(%) 할인" };
const PAYMENT_METHOD_LABELS = { BankTransfer: "계좌이체", CardManual: "카드(수동 확인)", Cash: "현금", Other: "기타" };
const ADJUSTMENT_TYPE_LABELS = {
  Credit: "감액(크레딧)", Debit: "증액(데빗)", Waiver: "탕감(전액 면제)", RefundPending: "환불 예정(기록용)",
};
const ENTITLEMENT_SOURCE_LABELS = { Plan: "플랜 기본값", Beta: "베타 특별 설정", ManualOverride: "운영자 수동 변경" };

function labelOf(map, value) {
  return (map && map[value]) || value || "-";
}

function auditActionLabel(action) {
  return AUDIT_ACTION_LABELS[action] || action;
}

function qs(params) {
  const usp = new URLSearchParams();
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== "") usp.set(k, v);
  });
  const s = usp.toString();
  return s ? `?${s}` : "";
}
