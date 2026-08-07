window.Views = window.Views || {};

const DIAGNOSTIC_PROFILES = [
  ["system.snapshot", "시스템 스냅샷"],
  ["hubone.application", "HUBONE 애플리케이션 로그"],
  ["pbx.status", "PBX 상태"],
  ["updater.failure", "업데이트 실패 진단"],
  ["full.safe.bundle", "전체 안전 번들"],
];
const REMOTE_ACTIONS = [
  ["ServiceStatusRefresh", "서비스 상태 새로고침"],
  ["HuboneServiceRestart", "HUBONE 서비스 재시작"],
  ["HuboneLocalAgentRestart", "Local Agent 재시작"],
  ["HuboneUpdaterRetryHealthCheck", "Updater 헬스체크 재시도"],
  ["UpdatePlanCheck", "업데이트 plan 즉시 확인"],
];

Views.tenantDetail = async function (container, params) {
  const tenantId = params.tenantId;
  const detail = await apiFetch(`/api/admin/tenants/${tenantId}`);

  container.innerHTML = `
    <div class="p-crumb"><a href="#/tenants">가입병원</a> / ${esc(detail.tenant.name)}</div>
    <div class="p-card">
      <div class="p-card-title">
        ${esc(detail.tenant.name)} ${statusPill(detail.tenant.status)}
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">플랜: ${esc(detail.activePlanCode || "-")} · 구독상태: ${esc(detail.subscriptionStatus || "-")}${detail.subscriptionEndsAtUtc ? ` · 종료: ${fmtDate(detail.subscriptionEndsAtUtc)}` : ""} · 서버 ${detail.deviceCount}대</span>
      </div>
    </div>
    <div class="p-nav" id="subnav" style="position:static;border-radius:var(--radius);border:1px solid var(--c-border);background:var(--c-surface);margin-bottom:12px">
      <a data-tab="sites" class="active">지점·병원서버</a>
      <a data-tab="billing">계약·청구</a>
      <a data-tab="plan">플랜(구버전)</a>
      <a data-tab="usage">사용량</a>
      <a data-tab="entitlements">기능 권한</a>
      <a data-tab="support">원격 지원</a>
    </div>
    <div id="tabContent"></div>
  `;

  container.querySelectorAll("#subnav a").forEach(a => {
    a.addEventListener("click", () => {
      container.querySelectorAll("#subnav a").forEach(x => x.classList.remove("active"));
      a.classList.add("active");
      renderTab(a.dataset.tab);
    });
  });

  async function renderTab(tab) {
    const el = document.getElementById("tabContent");
    el.innerHTML = '<div class="p-loading">불러오는 중…</div>';
    if (tab === "sites") return renderSites(el, tenantId, detail);
    if (tab === "billing") return Views.tenantBilling(el, tenantId);
    if (tab === "plan") return renderPlanTab(el, tenantId, detail);
    if (tab === "usage") return renderUsage(el, tenantId);
    if (tab === "entitlements") return renderEntitlements(el, tenantId);
    if (tab === "support") return renderSupport(el, tenantId);
  }

  await renderTab("sites");
};

async function renderPlanTab(el, tenantId, detail) {
  const plans = await apiFetch("/api/admin/plans?status=Active");

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        현재 플랜
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">간단한 월정액 배정용 구버전 화면입니다. 실제 계약 기간·할인·청구서는 "계약·청구" 탭에서 관리하세요.</span>
      </div>
      <div class="p-card-body">
        <table class="p-table" style="margin-bottom:16px">
          <tbody>
            <tr><td style="width:140px;color:var(--c-sub)">플랜 코드</td><td>${esc(detail.activePlanCode || "-")}</td></tr>
            <tr><td style="color:var(--c-sub)">구독 상태</td><td>${statusPill(detail.subscriptionStatus || "Unknown")}</td></tr>
            <tr><td style="color:var(--c-sub)">종료(만료) 예정</td><td>${detail.subscriptionEndsAtUtc ? fmtDate(detail.subscriptionEndsAtUtc) : "없음(무기한)"}</td></tr>
          </tbody>
        </table>
        <div class="p-form-row">
          <label>플랜 변경/배정<select id="planSelect">
            ${plans.map(p => `<option value="${esc(p.planCode)}">${esc(p.displayName)} (${esc(p.planCode)})${p.billingType === "TimeLimitedDemo" ? ` — 데모 ${p.demoDurationDays}일` : p.monthlyPriceKrw ? ` — 월 ${Number(p.monthlyPriceKrw).toLocaleString()}원` : " — 종량제"}</option>`).join("")}
          </select></label>
          <button class="p-btn p-btn-primary" id="assignPlanBtn" style="align-self:flex-end">배정</button>
        </div>
        ${plans.length === 0 ? '<p style="font-size:12px;color:var(--c-sub);margin-top:8px">활성화된 플랜이 없습니다. "요금 정책 &gt; 구독 플랜"에서 먼저 플랜을 만들고 활성화하세요.</p>' : ""}
      </div>
    </div>
  `;

  const btn = document.getElementById("assignPlanBtn");
  if (btn) {
    btn.addEventListener("click", async () => {
      const planCode = document.getElementById("planSelect").value;
      const plan = plans.find(p => p.planCode === planCode);
      const msg = plan?.billingType === "TimeLimitedDemo"
        ? `"${plan.displayName}" 플랜(${plan.demoDurationDays}일 후 자동 만료)을 배정할까요?`
        : `"${plan?.displayName || planCode}" 플랜을 배정할까요?`;
      if (!confirm(msg)) return;
      try {
        await apiFetch(`/api/admin/tenants/${tenantId}/subscription`, {
          method: "POST", body: JSON.stringify({ planCode }),
        });
        showToast("플랜이 배정되었습니다.");
        location.reload();
      } catch (err) {
        showError(el, err);
      }
    });
  }
}

async function renderSites(el, tenantId, detail) {
  const devices = await apiFetch(`/api/admin/tenants/${tenantId}/devices`);

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">지점
        <button class="p-btn p-btn-sm p-btn-primary" id="newSiteBtn">+ 지점 추가</button>
      </div>
      <table class="p-table">
        <thead><tr><th>지점명</th><th>시간대</th><th>상태</th><th>등록일</th><th>등록 토큰 발급</th></tr></thead>
        <tbody>
          ${detail.sites.map(s => `
            <tr>
              <td>${esc(s.name)}</td><td>${esc(s.timeZone)}</td><td>${statusPill(s.status)}</td>
              <td>${fmtDate(s.createdAtUtc)}</td>
              <td><button class="p-btn p-btn-sm" data-issue-token="${s.id}">토큰 발급</button></td>
            </tr>`).join("") || '<tr><td colspan="5" class="p-empty">지점이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>

    <div class="p-card">
      <div class="p-card-title">병원 서버 (${devices.length})</div>
      <table class="p-table">
        <thead><tr><th>표시명</th><th>유형</th><th>등록상태</th><th>헬스</th><th>버전</th><th>마지막 접속</th></tr></thead>
        <tbody>
          ${devices.map(d => `
            <tr class="clickable" data-device="${d.id}">
              <td>${esc(d.displayName)}</td>
              <td>${esc(d.deviceType)}</td>
              <td>${statusPill(d.enrollmentStatus)}</td>
              <td>${d.latestHealthStatus ? statusPill(d.latestHealthStatus) : "-"}</td>
              <td>${esc(d.agentVersion || "-")}</td>
              <td>${d.lastSeenAtUtc ? fmtRelative(d.lastSeenAtUtc) : "접속 이력 없음"}</td>
            </tr>`).join("") || '<tr><td colspan="6" class="p-empty">등록된 병원 서버가 없습니다. 지점에서 등록 토큰을 발급해 Local Agent를 설치하세요.</td></tr>'}
        </tbody>
      </table>
    </div>

    <div id="updateSummaryWrap"></div>
  `;

  document.getElementById("newSiteBtn").addEventListener("click", async () => {
    const name = prompt("지점명을 입력하세요:");
    if (!name) return;
    await apiFetch(`/api/admin/tenants/${tenantId}/sites`, { method: "POST", body: JSON.stringify({ name }) });
    showToast("지점이 추가되었습니다.");
    location.reload();
  });

  el.querySelectorAll("[data-issue-token]").forEach(btn => {
    btn.addEventListener("click", async () => {
      const resp = await apiFetch(`/api/admin/sites/${btn.dataset.issueToken}/enrollment-tokens`, { method: "POST" });
      alert(`등록 토큰(1회만 표시됨):\n\n${resp.token}\n\n만료: ${fmtDate(resp.expiresAtUtc)}`);
    });
  });

  el.querySelectorAll("tr[data-device]").forEach(tr => {
    tr.addEventListener("click", () => { location.hash = `#/tenants/${tenantId}/devices/${tr.dataset.device}`; });
  });

  await renderUpdateSummary(document.getElementById("updateSummaryWrap"), tenantId, devices);
}

const UPDATE_ATTEMPT_STATUS_LABELS = {
  Pending: "대기중", Downloading: "다운로드중", Downloaded: "다운로드완료", WaitingForWindow: "점검시간대기중",
  WaitingForNoActiveCalls: "통화종료대기중", PreflightFailed: "사전점검실패", Stopping: "종료중", Switching: "전환중",
  Starting: "시작중", HealthChecking: "정상확인중", Succeeded: "성공", RollingBack: "롤백중",
  RolledBack: "롤백됨", Failed: "실패", Cancelled: "취소됨",
};
const UPDATE_ATTEMPT_PILL_CLASS = {
  Succeeded: "pill-healthy", Failed: "pill-critical", RolledBack: "pill-warning", Cancelled: "pill-suspended",
};

// 병원 서버별 업데이트 현황(적용중인 버전, 배포 Ring, 최근 업데이트 시도 결과)을 한 화면에서 볼 수 있게
// 요약한다 — 예전에는 전역 "업데이트" 메뉴(릴리스/Ring/배포이력 관리용)를 따로 뒤져야 했다.
async function renderUpdateSummary(el, tenantId, devices) {
  if (devices.length === 0) {
    el.innerHTML = "";
    return;
  }
  el.innerHTML = '<div class="p-loading">업데이트 현황 불러오는 중…</div>';

  const rows = await Promise.all(devices.map(async (d) => {
    const [policy, history] = await Promise.all([
      apiFetch(`/api/admin/devices/${d.id}/update-policy`).catch(() => null),
      apiFetch(`/api/admin/devices/${d.id}/update-history?limit=1`).catch(() => []),
    ]);
    return { device: d, policy, latest: history[0] || null };
  }));

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        업데이트 현황
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">배포 Ring 변경이나 릴리스 자체 관리는 상단 "업데이트" 메뉴에서 합니다.</span>
      </div>
      <table class="p-table">
        <thead><tr><th>서버</th><th>현재 버전</th><th>배포 Ring</th><th>최근 업데이트 시도</th><th>결과</th><th>완료일</th></tr></thead>
        <tbody>
          ${rows.map(r => `
            <tr>
              <td>${esc(r.device.displayName)}</td>
              <td>${esc(r.device.agentVersion || "-")}</td>
              <td>${r.policy ? esc(r.policy.updateRingName || "-") : '<span style="color:var(--c-sub)">정책 미설정</span>'}</td>
              <td>${r.latest ? `${esc(r.latest.fromVersion || "-")} → ${esc(r.latest.targetVersion)}` : "이력 없음"}</td>
              <td>${r.latest ? `<span class="pill ${UPDATE_ATTEMPT_PILL_CLASS[r.latest.status] || "pill-pending"}">${esc(labelOf(UPDATE_ATTEMPT_STATUS_LABELS, r.latest.status))}</span>` : "-"}</td>
              <td>${r.latest && r.latest.completedAtUtc ? fmtDate(r.latest.completedAtUtc) : "-"}</td>
            </tr>`).join("")}
        </tbody>
      </table>
    </div>`;
}

async function renderUsage(el, tenantId) {
  const summary = await apiFetch(`/api/admin/tenants/${tenantId}/usage/summary`);
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">사용량 요약 (${fmtDate(summary.periodStartUtc)} ~, 플랜: ${esc(summary.planCode || "-")})</div>
      <table class="p-table">
        <thead><tr><th>서비스</th><th>포함량</th><th>사용량</th><th>잔여</th><th>한도</th><th>상태</th><th>추정 초과 비용</th></tr></thead>
        <tbody>
          ${summary.services.map(s => `
            <tr>
              <td>${esc(s.policy.serviceCode)}</td>
              <td>${s.policy.includedQuantity} ${esc(s.policy.unit)}</td>
              <td>${s.policy.consumedQuantity} ${esc(s.policy.unit)}</td>
              <td>${s.policy.remainingQuantity} ${esc(s.policy.unit)}</td>
              <td>${s.policy.hardLimitQuantity ?? "무제한"}</td>
              <td>${statusPill(s.policy.status)}</td>
              <td>${s.estimatedOverageCostAmount != null ? `${s.estimatedOverageCostAmount} ${esc(s.estimatedOverageCostCurrency || "")}` : "-"}</td>
            </tr>`).join("") || '<tr><td colspan="7" class="p-empty">사용량 데이터가 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
  `;
}

async function renderEntitlements(el, tenantId) {
  const data = await apiFetch(`/api/admin/tenants/${tenantId}/entitlements`);
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        기능 권한
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">플랜: ${esc(data.planCode)} · 판정 상태: ${statusPill(data.evaluatedStatus, { Active: "정상", Grace: "유예기간", Expired: "만료" })} · 만료 예정: ${fmtDate(data.expiresAtUtc)}</span>
      </div>
      <table class="p-table">
        <thead><tr><th>기능</th><th>설정값</th><th>실제 적용</th><th>적용 근거</th><th>변경</th></tr></thead>
        <tbody>
          ${data.features.map(f => `
            <tr>
              <td>${esc(f.featureCode)}</td>
              <td>${f.rawIsEnabled ? "켜짐" : "꺼짐"}</td>
              <td><span class="pill ${f.effectiveIsEnabled ? "pill-active" : "pill-revoked"}">${f.effectiveIsEnabled ? "켜짐" : "꺼짐"}</span></td>
              <td>${esc(labelOf(ENTITLEMENT_SOURCE_LABELS, f.source))}</td>
              <td>
                <button class="p-btn p-btn-sm" data-toggle="${f.featureCode}" data-current="${f.rawIsEnabled}">
                  ${f.rawIsEnabled ? "끄기" : "켜기"}
                </button>
              </td>
            </tr>`).join("")}
        </tbody>
      </table>
    </div>
  `;
  el.querySelectorAll("[data-toggle]").forEach(btn => {
    btn.addEventListener("click", async () => {
      const enable = btn.dataset.current !== "true";
      try {
        await apiFetch(`/api/admin/tenants/${tenantId}/entitlements/${btn.dataset.toggle}`, {
          method: "PUT", body: JSON.stringify({ isEnabled: enable, source: "ManualOverride" }),
        });
        showToast("변경되었습니다.");
        renderEntitlements(el, tenantId);
      } catch (err) {
        showError(el, err);
      }
    });
  });
}

async function renderSupport(el, tenantId) {
  const [devices, diagRequests, remoteActions] = await Promise.all([
    apiFetch(`/api/admin/tenants/${tenantId}/devices`),
    apiFetch(`/api/admin/tenants/${tenantId}/diagnostics/requests`),
    apiFetch(`/api/admin/tenants/${tenantId}/remote-actions`),
  ]);
  const deviceOptions = devices.map(d => `<option value="${d.id}">${esc(d.displayName)}</option>`).join("");

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">진단 요청</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>병원 서버<select id="diagDevice">${deviceOptions}</select></label>
          <label>프로필<select id="diagProfile">${DIAGNOSTIC_PROFILES.map(([c, n]) => `<option value="${c}">${n}</option>`).join("")}</select></label>
          <label>사유 코드<input id="diagReason" type="text" placeholder="예: call_quality_issue"></label>
          <button class="p-btn p-btn-primary" id="createDiagBtn" style="align-self:flex-end">요청 생성</button>
        </div>
        <div class="p-form-row">
          <label style="flex:1">병원에 보이는 메시지 (환자정보 금지)<input id="diagMessage" type="text" style="width:100%" placeholder="예: 통화 품질 문제 확인을 위해 진단 정보를 요청드립니다."></label>
        </div>
      </div>
      <table class="p-table">
        <thead><tr><th>프로필</th><th>상태</th><th>요청일</th><th>만료</th><th></th></tr></thead>
        <tbody id="diagTableBody">
          ${diagRequests.map(r => `
            <tr class="clickable" data-req="${r.id}">
              <td>${esc(r.profileCode)}</td><td>${statusPill(r.status)}</td>
              <td>${fmtDate(r.requestedAtUtc)}</td><td>${fmtDate(r.expiresAtUtc)}</td>
              <td>${["Requested","DeliveredToDevice","AwaitingClinicApproval","Approved"].includes(r.status)
                ? `<button class="p-btn p-btn-sm p-btn-danger" data-cancel-diag="${r.id}">취소</button>` : ""}</td>
            </tr>`).join("") || '<tr><td colspan="5" class="p-empty">진단 요청이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>

    <div class="p-card">
      <div class="p-card-title">원격조치</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>병원 서버<select id="actionDevice">${deviceOptions}</select></label>
          <label>조치<select id="actionCode">${REMOTE_ACTIONS.map(([c, n]) => `<option value="${c}">${n}</option>`).join("")}</select></label>
          <button class="p-btn p-btn-primary" id="createActionBtn" style="align-self:flex-end">요청 생성</button>
        </div>
      </div>
      <table class="p-table">
        <thead><tr><th>조치</th><th>상태</th><th>요청일</th><th>결과</th><th></th></tr></thead>
        <tbody id="actionTableBody">
          ${remoteActions.map(a => `
            <tr>
              <td>${esc(REMOTE_ACTIONS.find(([c]) => c === a.actionCode)?.[1] || a.actionCode)}</td><td>${statusPill(a.status)}</td>
              <td>${fmtDate(a.requestedAtUtc)}</td>
              <td class="p-code" style="max-width:240px">${a.resultJson ? esc(a.resultJson) : "-"}</td>
              <td>${["Requested","DeliveredToDevice","AwaitingClinicApproval","Approved"].includes(a.status)
                ? `<button class="p-btn p-btn-sm p-btn-danger" data-cancel-action="${a.id}">취소</button>` : ""}</td>
            </tr>`).join("") || '<tr><td colspan="5" class="p-empty">원격조치 요청이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
  `;

  if (devices.length === 0) {
    ["createDiagBtn", "createActionBtn"].forEach(id => document.getElementById(id).disabled = true);
  }

  document.getElementById("createDiagBtn").addEventListener("click", async () => {
    const deviceId = document.getElementById("diagDevice").value;
    const device = devices.find(d => d.id === deviceId);
    try {
      await apiFetch(`/api/admin/tenants/${tenantId}/diagnostics/requests`, {
        method: "POST",
        body: JSON.stringify({
          deviceId,
          siteId: device.siteId,
          profileCode: document.getElementById("diagProfile").value,
          reasonCode: document.getElementById("diagReason").value || null,
          messageToClinic: document.getElementById("diagMessage").value || null,
        }),
      });
      showToast("진단 요청이 생성되었습니다. 병원 승인 후 수집됩니다.");
      renderSupport(el, tenantId);
    } catch (err) {
      showError(el, err);
    }
  });

  document.getElementById("createActionBtn").addEventListener("click", async () => {
    try {
      await apiFetch(`/api/admin/tenants/${tenantId}/remote-actions`, {
        method: "POST",
        body: JSON.stringify({ deviceId: document.getElementById("actionDevice").value, actionCode: document.getElementById("actionCode").value }),
      });
      showToast("원격조치 요청이 생성되었습니다. 병원 승인 후 실행됩니다.");
      renderSupport(el, tenantId);
    } catch (err) {
      showError(el, err);
    }
  });

  el.querySelectorAll("[data-cancel-diag]").forEach(btn => {
    btn.addEventListener("click", async (e) => {
      e.stopPropagation();
      if (!confirm("이 진단 요청을 취소할까요?")) return;
      await apiFetch(`/api/admin/tenants/${tenantId}/diagnostics/requests/${btn.dataset.cancelDiag}/cancel`, { method: "POST" });
      renderSupport(el, tenantId);
    });
  });
  el.querySelectorAll("[data-cancel-action]").forEach(btn => {
    btn.addEventListener("click", async (e) => {
      e.stopPropagation();
      if (!confirm("이 원격조치 요청을 취소할까요?")) return;
      await apiFetch(`/api/admin/tenants/${tenantId}/remote-actions/${btn.dataset.cancelAction}/cancel`, { method: "POST" });
      renderSupport(el, tenantId);
    });
  });
  el.querySelectorAll("tr[data-req]").forEach(tr => {
    tr.addEventListener("click", () => { location.hash = `#/tenants/${tenantId}/support/diagnostics/${tr.dataset.req}`; });
  });
}
