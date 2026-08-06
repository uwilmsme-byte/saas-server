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

function qs(params) {
  const usp = new URLSearchParams();
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== "") usp.set(k, v);
  });
  const s = usp.toString();
  return s ? `?${s}` : "";
}
