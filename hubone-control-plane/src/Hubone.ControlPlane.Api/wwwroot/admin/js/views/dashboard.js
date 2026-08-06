window.Views = window.Views || {};

Views.dashboard = async function (container) {
  const s = await apiFetch("/api/admin/dashboard-summary");

  container.innerHTML = `
    <h2 style="margin-bottom:12px;font-size:16px">운영 현황</h2>
    <div class="stat-grid">
      <div class="stat-card"><div class="num">${s.tenantCount}</div><div class="label">가입병원</div></div>
      <div class="stat-card ok"><div class="num">${s.activeDeviceCount}</div><div class="label">활성 병원 서버</div></div>
      <div class="stat-card ${s.staleDeviceCount > 0 ? "warn" : ""}"><div class="num">${s.staleDeviceCount}</div><div class="label">24시간 이상 연락 끊김</div></div>
      <div class="stat-card ${s.revokedDeviceCount > 0 ? "" : ""}"><div class="num">${s.revokedDeviceCount}</div><div class="label">회수됨(Revoked)</div></div>
    </div>

    <h2 style="margin:20px 0 12px;font-size:16px">미확인 알림</h2>
    <div class="stat-grid">
      <div class="stat-card ${s.unacknowledgedUsageAlertCount > 0 ? "warn" : ""}"><div class="num">${s.unacknowledgedUsageAlertCount}</div><div class="label">사용량 알림</div></div>
      <div class="stat-card ${s.unacknowledgedUpdateAlertCount > 0 ? "warn" : ""}"><div class="num">${s.unacknowledgedUpdateAlertCount}</div><div class="label">업데이트 알림</div></div>
      <div class="stat-card ${s.unacknowledgedSupportAlertCount > 0 ? "warn" : ""}"><div class="num">${s.unacknowledgedSupportAlertCount}</div><div class="label">원격 지원 알림</div></div>
    </div>

    <h2 style="margin:20px 0 12px;font-size:16px">병원 승인 대기 중</h2>
    <div class="stat-grid">
      <div class="stat-card ${s.pendingDiagnosticApprovalCount > 0 ? "warn" : ""}"><div class="num">${s.pendingDiagnosticApprovalCount}</div><div class="label">진단 요청 승인 대기</div></div>
      <div class="stat-card ${s.pendingRemoteActionApprovalCount > 0 ? "warn" : ""}"><div class="num">${s.pendingRemoteActionApprovalCount}</div><div class="label">원격조치 승인 대기</div></div>
    </div>

    <p style="margin-top:16px;font-size:11px;color:var(--c-sub)">기준 시각: ${fmtDate(s.serverTimeUtc)} (UTC)</p>
  `;
};
