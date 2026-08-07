window.Views = window.Views || {};

Views.audit = async function (container) {
  container.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">감사 로그</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>Tenant ID (선택)<input id="auditTenantId" type="text" placeholder="비우면 전체"></label>
          <label>건수<input id="auditLimit" type="number" value="100"></label>
          <button class="p-btn p-btn-sm" id="auditSearchBtn" style="align-self:flex-end">조회</button>
        </div>
      </div>
      <div id="auditTableWrap"></div>
    </div>
  `;
  document.getElementById("auditSearchBtn").addEventListener("click", load);
  await load();

  async function load() {
    const wrap = document.getElementById("auditTableWrap");
    wrap.innerHTML = '<div class="p-loading">불러오는 중…</div>';
    const tenantId = document.getElementById("auditTenantId").value.trim();
    const limit = document.getElementById("auditLimit").value;
    const logs = await apiFetch("/api/admin/audit-logs" + qs({ tenantId, limit }));
    wrap.innerHTML = `
      <table class="p-table">
        <thead><tr><th>시각</th><th>행위자</th><th>동작</th><th>대상</th><th>Tenant</th><th>Device</th></tr></thead>
        <tbody>
          ${logs.map(l => `
            <tr>
              <td>${fmtDate(l.createdAtUtc)}</td>
              <td>${esc(l.actorType)}:${esc(l.actorId)}</td>
              <td>${esc(auditActionLabel(l.action))}<br><code style="font-size:10px;color:var(--c-sub)">${esc(l.action)}</code></td>
              <td>${esc(l.targetType)}<br><span style="font-size:11px;color:var(--c-sub)">${esc(l.targetId)}</span></td>
              <td>${l.tenantId ? `<a href="#/tenants/${l.tenantId}">${esc(l.tenantId).slice(0, 8)}…</a>` : "-"}</td>
              <td>${l.deviceId ? esc(l.deviceId).slice(0, 8) + "…" : "-"}</td>
            </tr>`).join("") || '<tr><td colspan="6" class="p-empty">기록이 없습니다.</td></tr>'}
        </tbody>
      </table>`;
  }
};
