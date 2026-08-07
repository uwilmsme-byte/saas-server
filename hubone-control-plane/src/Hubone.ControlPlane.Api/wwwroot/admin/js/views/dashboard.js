window.Views = window.Views || {};

const DASHBOARD_REFRESH_MS = 20000;

// 대시보드는 "지금 승인 대기가 몇 건인지" 같은 값이 계속 바뀌므로, 이 화면에 머무는 동안은
// 주기적으로 다시 조회해 그린다. router.js가 라우트를 벗어날 때 반환된 정리 함수를 호출해준다.
Views.dashboard = async function (container) {
  // router.js는 #content 엘리먼트를 라우트가 바뀌어도 재사용한다(innerHTML만 교체) — 그래서
  // "document.body.contains(container)"만으로는 이 화면을 떠났는지 알 수 없다(container가 항상
  // 문서에 붙어있으므로). 다른 라우트로 넘어가기 직전에 시작된 fetch가 늦게 응답하면, 이미
  // 화면이 바뀐 뒤인데도 그 위에 대시보드 내용을 덮어쓰는 문제가 있었다(2026-08-07 발견 —
  // nav는 "가입병원"인데 내용은 대시보드로 저절로 바뀌는 증상). active 플래그로 이 화면을
  // 떠난 뒤 도착한 응답은 버리도록 한다.
  const state = { active: true };
  await renderOnce(container, state);
  const timer = setInterval(() => {
    if (state.active) {
      renderOnce(container, state).catch((err) => console.error("dashboard refresh failed", err));
    }
  }, DASHBOARD_REFRESH_MS);

  return () => {
    state.active = false;
    clearInterval(timer);
  };
};

async function renderOnce(container, state) {
  const s = await apiFetch("/api/admin/dashboard-summary");
  if (state && !state.active) {
    // fetch가 진행되는 동안 다른 라우트로 이미 넘어감 — 이 응답은 버린다.
    return;
  }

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
