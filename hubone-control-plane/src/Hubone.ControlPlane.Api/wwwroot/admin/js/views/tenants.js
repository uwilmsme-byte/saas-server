window.Views = window.Views || {};

Views.tenantList = async function (container) {
  container.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        가입병원 목록
        <button class="p-btn p-btn-primary p-btn-sm" id="newTenantBtn">+ 가입병원 등록</button>
      </div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>검색<input id="searchInput" type="text" placeholder="병원명"></label>
          <button class="p-btn p-btn-sm" id="searchBtn" style="align-self:flex-end">검색</button>
        </div>
      </div>
      <div id="tenantTableWrap"></div>
    </div>
  `;

  document.getElementById("newTenantBtn").addEventListener("click", () => showCreateTenantForm(container));
  document.getElementById("searchBtn").addEventListener("click", () => loadTenants());
  document.getElementById("searchInput").addEventListener("keydown", (e) => { if (e.key === "Enter") loadTenants(); });

  async function loadTenants() {
    const search = document.getElementById("searchInput").value;
    const wrap = document.getElementById("tenantTableWrap");
    wrap.innerHTML = '<div class="p-loading">불러오는 중…</div>';
    const tenants = await apiFetch("/api/admin/tenants" + qs({ search }));
    if (tenants.length === 0) {
      wrap.innerHTML = '<div class="p-empty">등록된 가입병원이 없습니다.</div>';
      return;
    }
    wrap.innerHTML = `
      <table class="p-table">
        <thead><tr><th>병원명</th><th>상태</th><th>플랜</th><th>지점</th><th>병원 서버</th><th>등록일</th></tr></thead>
        <tbody>
          ${tenants.map(t => `
            <tr class="clickable" data-id="${t.id}">
              <td>${esc(t.name)}</td>
              <td>${statusPill(t.status)}</td>
              <td>${esc(t.activePlanCode || "-")}</td>
              <td>${t.siteCount}</td>
              <td>${t.deviceCount}</td>
              <td>${fmtDate(t.createdAtUtc)}</td>
            </tr>`).join("")}
        </tbody>
      </table>`;
    wrap.querySelectorAll("tr[data-id]").forEach(tr => {
      tr.addEventListener("click", () => { location.hash = `#/tenants/${tr.dataset.id}`; });
    });
  }

  await loadTenants();
};

function showCreateTenantForm(container) {
  const wrap = document.createElement("div");
  wrap.className = "p-card";
  wrap.innerHTML = `
    <div class="p-card-title">새 가입병원 등록</div>
    <div class="p-card-body">
      <div class="p-form-row">
        <label>병원명<input id="newTenantName" type="text" placeholder="예: 서울프라임치과"></label>
        <button class="p-btn p-btn-primary" id="createTenantBtn" style="align-self:flex-end">등록</button>
        <button class="p-btn" id="cancelCreateBtn" style="align-self:flex-end">취소</button>
      </div>
    </div>`;
  container.prepend(wrap);

  document.getElementById("cancelCreateBtn").addEventListener("click", () => wrap.remove());
  document.getElementById("createTenantBtn").addEventListener("click", async () => {
    const name = document.getElementById("newTenantName").value.trim();
    if (!name) return;
    try {
      const tenant = await apiFetch("/api/admin/tenants", { method: "POST", body: JSON.stringify({ name }) });
      showToast(`"${tenant.name}" 등록됨`);
      location.hash = `#/tenants/${tenant.id}`;
    } catch (err) {
      showError(wrap, err);
    }
  });
}
