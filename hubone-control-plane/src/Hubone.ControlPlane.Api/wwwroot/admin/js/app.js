// app.js — 셸(헤더/네비게이션) 렌더링 + 라우트 등록. 각 화면은 js/views/*.js의 Views.* 함수가 담당한다.

const NAV_ITEMS = [
  { section: "/dashboard", label: "대시보드" },
  { section: "/tenants", label: "가입병원" },
  { section: "/signup-requests", label: "가입 신청" },
  { section: "/pricing", label: "요금 정책" },
  { section: "/updates", label: "업데이트" },
  { section: "/audit", label: "감사 로그" },
];

function renderShell() {
  const app = document.getElementById("app");
  if (!isLoggedIn()) {
    app.innerHTML = `
      <div class="login-wrap">
        <div class="login-card">
          <h2>HUBONE Control Plane</h2>
          <p>운영자 API key를 입력하세요.</p>
          <input id="loginKey" type="password" placeholder="X-Hubone-Admin-Api-Key" autofocus>
          <button id="loginBtn">로그인</button>
        </div>
      </div>
      <div id="toast"></div>`;
    document.getElementById("loginBtn").addEventListener("click", doLogin);
    document.getElementById("loginKey").addEventListener("keydown", (e) => { if (e.key === "Enter") doLogin(); });
    return;
  }

  app.innerHTML = `
    <div class="p-header">
      <div class="logo">HUBONE Control Plane<span>SaaS 운영 콘솔</span></div>
      <div class="p-header-spacer"></div>
      <button class="p-header-btn" id="logoutBtn">로그아웃</button>
    </div>
    ${isInsecureConnection() ? INSECURE_BANNER_HTML : ""}
    <div class="p-nav" id="nav">
      ${NAV_ITEMS.map(n => `<a data-section="${n.section}" href="#${n.section}">${n.label}</a>`).join("")}
    </div>
    <div class="p-wrap" id="content"></div>
    <div id="toast"></div>`;
  document.getElementById("logoutBtn").addEventListener("click", () => {
    clearApiKey();
    stopNavBadgePolling();
    location.hash = "#/login";
    renderShell();
  });

  startNavBadgePolling();
}

// 지금 어느 화면에 있든 "승인 대기 중" 건수를 놓치지 않도록, 네비게이션의 "대시보드" 항목에
// 작은 배지를 달아 백그라운드에서 계속 갱신한다. 대시보드 화면 자체의 자동 새로고침(dashboard.js)과는
// 별개다 — 저건 대시보드 화면 안에 있을 때만 돌고, 이건 로그인해 있는 동안 항상 돈다.
const NAV_BADGE_POLL_MS = 30000;
let navBadgeTimer = null;

function startNavBadgePolling() {
  stopNavBadgePolling();
  pollNavBadge();
  navBadgeTimer = setInterval(pollNavBadge, NAV_BADGE_POLL_MS);
}

function stopNavBadgePolling() {
  if (navBadgeTimer) {
    clearInterval(navBadgeTimer);
    navBadgeTimer = null;
  }
}

function setNavBadge(section, count) {
  const link = document.querySelector(`#nav a[data-section="${section}"]`);
  if (!link) return;
  const existing = link.querySelector(".nav-badge");
  if (existing) existing.remove();
  if (count > 0) {
    const badge = document.createElement("span");
    badge.className = "nav-badge";
    badge.textContent = String(count);
    link.appendChild(badge);
  }
}

async function pollNavBadge() {
  if (!isLoggedIn() || !document.getElementById("nav")) {
    return;
  }
  try {
    const s = await apiFetch("/api/admin/dashboard-summary");
    setNavBadge("/dashboard", (s.pendingDiagnosticApprovalCount || 0) + (s.pendingRemoteActionApprovalCount || 0));
    setNavBadge("/signup-requests", s.pendingSignupRequestCount || 0);
  } catch (err) {
    // 백그라운드 폴링 실패는 조용히 무시한다(401은 apiFetch가 알아서 로그아웃 처리함) — 배지가
    // 잠깐 갱신 안 되는 것뿐이지 화면 전체를 에러로 덮을 일은 아니다.
    console.warn("nav badge poll failed", err);
  }
}

// 리버스 프록시 없이 평문 HTTP로 직접 접속한 경우를 경고한다 — Admin API key가 그대로 도청될 수
// 있다는 뜻이라, "TLS를 깜빡했다"를 화면에서 바로 알아챌 수 있게 한다(localhost는 로컬 개발이므로 제외).
// 서버 쪽 판단(/api/admin/dashboard-summary 응답 대신 /health의 isSecureConnection)도 참고할 수 있지만,
// 지금 이 페이지 자체가 어떤 URL로 로드됐는지는 브라우저가 이미 정확히 알고 있어 location.protocol로 충분하다.
const INSECURE_BANNER_HTML = `
  <div style="background:#fff3cd;color:#856404;padding:8px 16px;font-size:12px;text-align:center;border-bottom:1px solid #ffe69c">
    ⚠️ 이 연결은 HTTPS가 아닙니다 — Admin API key가 평문으로 전송되고 있습니다.
    운영 환경이라면 지금 바로 TLS 리버스 프록시를 설정하세요 (README "완전히 새 기기에 설치" 절 참고).
  </div>`;

function isInsecureConnection() {
  const host = location.hostname;
  const isLocal = host === "localhost" || host === "127.0.0.1" || host === "::1";
  return location.protocol !== "https:" && !isLocal;
}

function doLogin() {
  const key = document.getElementById("loginKey").value;
  if (!key.trim()) return;
  setApiKey(key);
  renderShell();
  location.hash = "#/dashboard";
  dispatch();
}

// ── 라우트 등록 ──
route("/login", async () => { /* renderShell이 로그인 화면을 이미 그린다 */ });
route("/dashboard", (c) => Views.dashboard(c));
route("/tenants", (c) => Views.tenantList(c));
route("/signup-requests", (c) => Views.signupRequests(c));
route("/pricing", (c) => Views.pricing(c));
route("/tenants/:tenantId", (c, p) => Views.tenantDetail(c, p));
route("/tenants/:tenantId/devices/:deviceId", (c, p) => Views.deviceDetail(c, p));
route("/tenants/:tenantId/support/diagnostics/:requestId", (c, p) => Views.diagnosticDetail(c, p));
route("/updates", (c) => Views.updates(c));
route("/audit", (c) => Views.audit(c));
