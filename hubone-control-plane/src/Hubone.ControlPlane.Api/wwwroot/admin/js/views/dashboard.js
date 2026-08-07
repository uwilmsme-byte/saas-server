window.Views = window.Views || {};

const DASHBOARD_REFRESH_MS = 20000;

// 대시보드는 "지금 승인 대기가 몇 건인지" 같은 값이 계속 바뀌므로, 이 화면에 머무는 동안은
// 주기적으로 다시 조회해 그린다. router.js가 라우트를 벗어날 때 반환된 정리 함수를 호출해준다.
Views.dashboard = async function (container) {
  await renderOnce(container);
  const timer = setInterval(() => {
    // 다른 라우트로 이미 넘어갔는데 타이머가 안 지워졌을 가능성에 대비해, 이 컨테이너가 여전히
    // 문서에 붙어있을 때만 다시 그린다.
    if (document.body.contains(container)) {
      renderOnce(container).catch((err) => console.error("dashboard refresh failed", err));
    }
  }, DASHBOARD_REFRESH_MS);

  return () => clearInterval(timer);
};

async function renderOnce(container) {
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

    <h2 style="margin:20px 0 12px;font-size:16px">운영자 검토/승인 대기 중</h2>
    <div class="stat-grid">
      <div class="stat-card ${s.pendingSignupRequestCount > 0 ? "warn" : ""}"><div class="num">${s.pendingSignupRequestCount}</div><div class="label"><a href="#/signup-requests">가입 신청 검토 대기</a></div></div>
      <div class="stat-card ${s.pendingDiagnosticApprovalCount > 0 ? "warn" : ""}"><div class="num">${s.pendingDiagnosticApprovalCount}</div><div class="label">진단 요청 승인 대기</div></div>
      <div class="stat-card ${s.pendingRemoteActionApprovalCount > 0 ? "warn" : ""}"><div class="num">${s.pendingRemoteActionApprovalCount}</div><div class="label">원격조치 승인 대기</div></div>
    </div>

    <p style="margin-top:16px;font-size:11px;color:var(--c-sub)">기준 시각: ${fmtDate(s.serverTimeUtc)} (UTC)</p>
  `;
};
