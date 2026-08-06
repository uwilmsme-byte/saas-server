window.Views = window.Views || {};

Views.updates = async function (container) {
  container.innerHTML = `
    <div class="p-nav" id="updSubnav" style="position:static;border-radius:var(--radius);border:1px solid var(--c-border);background:var(--c-surface);margin-bottom:12px">
      <a data-tab="releases" class="active">릴리스</a>
      <a data-tab="rings">배포 Ring</a>
      <a data-tab="deployments">배포 이력</a>
    </div>
    <div id="updTabContent"></div>
  `;
  container.querySelectorAll("#updSubnav a").forEach(a => {
    a.addEventListener("click", () => {
      container.querySelectorAll("#updSubnav a").forEach(x => x.classList.remove("active"));
      a.classList.add("active");
      render(a.dataset.tab);
    });
  });

  async function render(tab) {
    const el = document.getElementById("updTabContent");
    el.innerHTML = '<div class="p-loading">불러오는 중…</div>';
    if (tab === "releases") return renderReleases(el);
    if (tab === "rings") return renderRings(el);
    if (tab === "deployments") return renderDeployments(el);
  }
  await render("releases");
};

async function renderReleases(el) {
  const releases = await apiFetch("/api/admin/releases");
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">새 릴리스 등록 (Draft)</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>Product<input id="relProduct" type="text" value="HuboneServer"></label>
          <label>Version<input id="relVersion" type="text" placeholder="1.2.0"></label>
          <label>Channel<select id="relChannel"><option value="Beta">Beta</option><option value="Stable">Stable</option></select></label>
        </div>
        <div class="p-form-row">
          <label>최소 지원 버전<input id="relMinVersion" type="text" placeholder="1.0.0"></label>
          <label>최소 DB schema<input id="relMinSchema" type="number" value="1"></label>
          <label>최대 DB schema<input id="relMaxSchema" type="number" value="1"></label>
        </div>
        <div class="p-form-row">
          <label>Artifact(.zip)<input id="relArtifact" type="file" accept=".zip"></label>
          <button class="p-btn p-btn-primary" id="relCreateBtn" style="align-self:flex-end">Draft 생성</button>
        </div>
      </div>
      <table class="p-table">
        <thead><tr><th>Product</th><th>Version</th><th>Channel</th><th>상태</th><th>발행일</th><th></th></tr></thead>
        <tbody>
          ${releases.map(r => `
            <tr>
              <td>${esc(r.product)}</td><td>${esc(r.version)}</td><td>${esc(r.channel)}</td>
              <td>${statusPill(r.status)}</td><td>${fmtDate(r.publishedAtUtc)}</td>
              <td>
                ${r.status === "Draft" ? `<button class="p-btn p-btn-sm p-btn-primary" data-publish="${r.id}">발행</button>` : ""}
                ${r.status === "Published" ? `<button class="p-btn p-btn-sm p-btn-danger" data-withdraw="${r.id}">철회</button>` : ""}
              </td>
            </tr>`).join("") || '<tr><td colspan="6" class="p-empty">등록된 릴리스가 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
  `;

  document.getElementById("relCreateBtn").addEventListener("click", async () => {
    const fileInput = document.getElementById("relArtifact");
    if (!fileInput.files[0]) { alert("artifact 파일을 선택하세요."); return; }
    const form = new FormData();
    form.append("Product", document.getElementById("relProduct").value);
    form.append("Version", document.getElementById("relVersion").value);
    form.append("Channel", document.getElementById("relChannel").value);
    form.append("MinimumSupportedVersion", document.getElementById("relMinVersion").value);
    form.append("MinimumDatabaseSchemaVersion", document.getElementById("relMinSchema").value);
    form.append("MaximumDatabaseSchemaVersion", document.getElementById("relMaxSchema").value);
    form.append("RollbackCompatible", "true");
    form.append("HealthCheckTimeoutSeconds", "180");
    form.append("Artifact", fileInput.files[0]);
    try {
      await apiFetch("/api/admin/releases", { method: "POST", body: form });
      showToast("Draft 릴리스가 생성되었습니다.");
      renderReleases(el);
    } catch (err) {
      showError(el, err);
    }
  });

  el.querySelectorAll("[data-publish]").forEach(btn => {
    btn.addEventListener("click", async () => {
      if (!confirm("이 릴리스를 서명하고 발행할까요? 발행 후에는 각 병원 서버가 update-plan 조회 시 이 버전을 받을 수 있습니다.")) return;
      await apiFetch(`/api/admin/releases/${btn.dataset.publish}/publish`, { method: "POST" });
      renderReleases(el);
    });
  });
  el.querySelectorAll("[data-withdraw]").forEach(btn => {
    btn.addEventListener("click", async () => {
      if (!confirm("이 릴리스를 철회할까요? 아직 설치 안 한 서버에는 더 이상 제공되지 않습니다.")) return;
      await apiFetch(`/api/admin/releases/${btn.dataset.withdraw}/withdraw`, { method: "POST" });
      renderReleases(el);
    });
  });
}

async function renderRings(el) {
  const rings = await apiFetch("/api/admin/update-rings");
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">배포 Ring
        <button class="p-btn p-btn-sm p-btn-primary" id="newRingBtn">+ Ring 추가</button>
      </div>
      <table class="p-table">
        <thead><tr><th>이름</th><th>설명</th><th>순서</th><th>활성</th></tr></thead>
        <tbody>
          ${rings.map(r => `<tr><td>${esc(r.name)}</td><td>${esc(r.description || "-")}</td><td>${r.sortOrder}</td><td>${r.isActive ? "Y" : "N"}</td></tr>`).join("")}
        </tbody>
      </table>
    </div>
  `;
  document.getElementById("newRingBtn").addEventListener("click", async () => {
    const name = prompt("Ring 이름 (예: Internal / Beta / Stable):");
    if (!name) return;
    await apiFetch("/api/admin/update-rings", { method: "POST", body: JSON.stringify({ name, sortOrder: rings.length }) });
    renderRings(el);
  });
}

async function renderDeployments(el) {
  const deployments = await apiFetch("/api/admin/deployments");
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">배포 이력</div>
      <table class="p-table">
        <thead><tr><th>릴리스</th><th>대상</th><th>모드</th><th>상태</th><th>요청일</th><th>성공/실패/진행중</th><th></th></tr></thead>
        <tbody>
          ${deployments.map(d => `
            <tr>
              <td>${esc(d.releaseVersion || d.releaseId)}</td>
              <td>${esc(d.targetType)}<br><span style="font-size:11px;color:var(--c-sub)">${esc(d.targetId)}</span></td>
              <td>${esc(d.mode)}</td>
              <td>${statusPill(d.status)}</td>
              <td>${fmtDate(d.requestedAtUtc)}</td>
              <td>${d.succeededCount} / ${d.failedCount} / ${d.inProgressCount}</td>
              <td>
                ${d.status === "Active" ? `<button class="p-btn p-btn-sm" data-pause="${d.id}">일시정지</button>` : ""}
                ${d.status === "Paused" ? `<button class="p-btn p-btn-sm p-btn-primary" data-resume="${d.id}">재개</button>` : ""}
                ${["Active", "Paused"].includes(d.status) ? `<button class="p-btn p-btn-sm p-btn-danger" data-cancel="${d.id}">취소</button>` : ""}
              </td>
            </tr>`).join("") || '<tr><td colspan="7" class="p-empty">배포 이력이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
    <p style="font-size:12px;color:var(--c-sub)">새 배포 생성은 병원 상세 화면의 병원 서버에서, 또는 아래에서 Device 대상으로 직접 만들 수 있습니다.</p>
  `;

  el.querySelectorAll("[data-pause]").forEach(b => b.addEventListener("click", async () => { await apiFetch(`/api/admin/deployments/${b.dataset.pause}/pause`, { method: "POST" }); renderDeployments(el); }));
  el.querySelectorAll("[data-resume]").forEach(b => b.addEventListener("click", async () => { await apiFetch(`/api/admin/deployments/${b.dataset.resume}/resume`, { method: "POST" }); renderDeployments(el); }));
  el.querySelectorAll("[data-cancel]").forEach(b => b.addEventListener("click", async () => {
    if (!confirm("이 배포를 취소할까요?")) return;
    await apiFetch(`/api/admin/deployments/${b.dataset.cancel}/cancel`, { method: "POST" });
    renderDeployments(el);
  }));
}
