window.Views = window.Views || {};

Views.diagnosticDetail = async function (container, params) {
  const { tenantId, requestId } = params;
  const request = await apiFetch(`/api/admin/tenants/${tenantId}/diagnostics/requests/${requestId}`);

  let bundle = null;
  try {
    bundle = await apiFetch(`/api/admin/tenants/${tenantId}/diagnostics/requests/${requestId}/bundle`);
  } catch (_) { /* 아직 번들이 없을 수 있다(정상) */ }

  container.innerHTML = `
    <div class="p-crumb"><a href="#/tenants">가입병원</a> / <a href="#/tenants/${tenantId}">병원 상세</a> / 진단 요청</div>
    <div class="p-card">
      <div class="p-card-title">진단 요청 — ${esc(request.profileCode)} ${statusPill(request.status)}</div>
      <div class="p-card-body">
        <div class="p-form-row"><b>요청 사유</b>&nbsp;${esc(request.reasonCode || "-")}</div>
        <div class="p-form-row"><b>병원에 보인 메시지</b>&nbsp;${esc(request.messageToClinic || "-")}</div>
        <div class="p-form-row"><b>요청일</b>&nbsp;${fmtDate(request.requestedAtUtc)}</div>
        <div class="p-form-row"><b>만료</b>&nbsp;${fmtDate(request.expiresAtUtc)}</div>
        <div class="p-form-row"><b>병원 승인/거부</b>&nbsp;${request.clinicDecisionAtUtc ? `${fmtDate(request.clinicDecisionAtUtc)} (${esc(request.clinicDecisionBy || "-")})` : "-"}</div>
        <div class="p-form-row"><b>완료</b>&nbsp;${request.completedAtUtc ? fmtDate(request.completedAtUtc) : "-"}</div>
        ${request.failureCode ? `<div class="p-form-row"><b>실패 사유</b>&nbsp;<span style="color:var(--c-danger)">${esc(request.failureCode)}</span></div>` : ""}
      </div>
    </div>

    <div id="bundleCard"></div>
  `;

  const bundleCard = document.getElementById("bundleCard");
  if (!bundle) {
    bundleCard.innerHTML = `<div class="p-card"><div class="p-card-body p-empty">아직 업로드된 번들이 없습니다 (병원 승인 대기 중이거나 수집이 진행되지 않았습니다).</div></div>`;
    return;
  }

  bundleCard.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">진단 번들 ${statusPill(bundle.status)}</div>
      <div class="p-card-body">
        <div class="p-form-row"><b>크기</b>&nbsp;${fmtBytes(bundle.sizeBytes)}</div>
        <div class="p-form-row"><b>SHA-256</b>&nbsp;<span class="p-code" style="display:inline-block">${esc(bundle.sha256)}</span></div>
        <div class="p-form-row"><b>암호화</b>&nbsp;${esc(bundle.encryptionMode)}</div>
        <div class="p-form-row"><b>redaction 정책 버전</b>&nbsp;${esc(bundle.redactionPolicyVersion)}</div>
        <div class="p-form-row"><b>업로드일</b>&nbsp;${fmtDate(bundle.uploadedAtUtc)}</div>
        <div class="p-form-row"><b>보존 만료</b>&nbsp;${fmtDate(bundle.retentionUntilUtc)}</div>
        ${bundle.redactionSummaryJson ? `<div><b>마스킹 집계</b><div class="p-code">${esc(bundle.redactionSummaryJson)}</div></div>` : ""}
        ${bundle.bundleManifestJson ? `<div style="margin-top:8px"><b>수집/제외 목록(bundle-manifest.json)</b><div class="p-code">${esc(bundle.bundleManifestJson)}</div></div>` : ""}
      </div>
      <div style="padding:12px 16px;border-top:1px solid var(--c-border);display:flex;gap:8px">
        ${bundle.status === "Available" ? `
          <button class="p-btn p-btn-primary p-btn-sm" id="downloadBtn">다운로드 URL 발급</button>
          <button class="p-btn p-btn-danger p-btn-sm" id="deleteBtn">삭제</button>
        ` : ""}
      </div>
      <div id="downloadResult" style="padding:0 16px 14px"></div>
    </div>
  `;

  const downloadBtn = document.getElementById("downloadBtn");
  if (downloadBtn) {
    downloadBtn.addEventListener("click", async () => {
      const resp = await apiFetch(`/api/admin/tenants/${tenantId}/diagnostics/bundles/${bundle.id}/download-url`, { method: "POST" });
      document.getElementById("downloadResult").innerHTML =
        `<div class="p-code">유효기간: ${fmtDate(resp.expiresAtUtc)}까지<br><a href="${esc(resp.downloadUrl)}" target="_blank">${esc(resp.downloadUrl)}</a></div>`;
    });
  }
  const deleteBtn = document.getElementById("deleteBtn");
  if (deleteBtn) {
    deleteBtn.addEventListener("click", async () => {
      if (!confirm("이 번들을 삭제하시겠습니까? 삭제 후에는 다시 다운로드할 수 없습니다.")) return;
      await apiFetch(`/api/admin/tenants/${tenantId}/diagnostics/bundles/${bundle.id}`, { method: "DELETE" });
      showToast("삭제되었습니다.");
      location.reload();
    });
  }
};
