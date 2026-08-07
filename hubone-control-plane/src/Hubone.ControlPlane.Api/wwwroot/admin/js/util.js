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

function statusPill(status) {
  const map = {
    Active: "pill-active", Pending: "pill-pending", Revoked: "pill-revoked", Suspended: "pill-suspended",
    Healthy: "pill-healthy", Warning: "pill-warning", Critical: "pill-critical", Unknown: "pill-unknown",
    Requested: "pill-pending", DeliveredToDevice: "pill-pending", AwaitingClinicApproval: "pill-warning",
    Approved: "pill-healthy", Rejected: "pill-revoked", Collecting: "pill-pending", Uploading: "pill-pending",
    Executing: "pill-pending", Completed: "pill-healthy", Expired: "pill-suspended", Failed: "pill-critical",
    Cancelled: "pill-suspended", Available: "pill-healthy", Deleted: "pill-suspended",
  };
  const cls = map[status] || "pill-unknown";
  return `<span class="pill ${cls}">${esc(status || "-")}</span>`;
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
};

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
