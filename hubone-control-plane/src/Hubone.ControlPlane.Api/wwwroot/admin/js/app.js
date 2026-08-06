// app.js — 셸(헤더/네비게이션) 렌더링 + 라우트 등록. 각 화면은 js/views/*.js의 Views.* 함수가 담당한다.

const NAV_ITEMS = [
  { section: "/dashboard", label: "대시보드" },
  { section: "/tenants", label: "가입병원" },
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
    <div class="p-nav" id="nav">
      ${NAV_ITEMS.map(n => `<a data-section="${n.section}" href="#${n.section}">${n.label}</a>`).join("")}
    </div>
    <div class="p-wrap" id="content"></div>
    <div id="toast"></div>`;
  document.getElementById("logoutBtn").addEventListener("click", () => {
    clearApiKey();
    location.hash = "#/login";
    renderShell();
  });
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
route("/tenants/:tenantId", (c, p) => Views.tenantDetail(c, p));
route("/tenants/:tenantId/devices/:deviceId", (c, p) => Views.deviceDetail(c, p));
route("/tenants/:tenantId/support/diagnostics/:requestId", (c, p) => Views.diagnosticDetail(c, p));
route("/updates", (c) => Views.updates(c));
route("/audit", (c) => Views.audit(c));
