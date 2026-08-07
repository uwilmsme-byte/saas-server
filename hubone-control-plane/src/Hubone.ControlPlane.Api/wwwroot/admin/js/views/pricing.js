window.Views = window.Views || {};

Views.pricing = async function (container) {
  container.innerHTML = `
    <div class="p-nav" id="pricingSubnav" style="position:static;border-radius:var(--radius);border:1px solid var(--c-border);background:var(--c-surface);margin-bottom:12px">
      <a data-tab="catalog" class="active">서비스 카탈로그</a>
      <a data-tab="plans">플랜 기본값</a>
      <a data-tab="ratecards">Rate Card</a>
    </div>
    <div id="pricingTabContent"></div>
  `;
  container.querySelectorAll("#pricingSubnav a").forEach(a => {
    a.addEventListener("click", () => {
      container.querySelectorAll("#pricingSubnav a").forEach(x => x.classList.remove("active"));
      a.classList.add("active");
      render(a.dataset.tab);
    });
  });

  async function render(tab) {
    const el = document.getElementById("pricingTabContent");
    el.innerHTML = '<div class="p-loading">불러오는 중…</div>';
    if (tab === "catalog") return renderCatalog(el);
    if (tab === "plans") return renderPlans(el);
    if (tab === "ratecards") return renderRateCards(el);
  }
  await render("catalog");
};

// ── 서비스 카탈로그 ──
async function renderCatalog(el) {
  const entries = await apiFetch("/api/admin/usage-catalog");
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        서비스 카탈로그
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">여기 추가한 서비스는 배포 없이 바로 계량/한도 판단에 반영됩니다.</span>
      </div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>서비스 코드<input id="catCode" type="text" placeholder="예: ai.image.count"></label>
          <label>표시 이름<input id="catName" type="text" placeholder="예: AI 이미지 생성"></label>
          <label>단위<input id="catUnit" type="text" placeholder="예: count" style="width:100px"></label>
        </div>
        <div class="p-form-row">
          <label><input id="catMetered" type="checkbox" checked style="width:auto"> 계량 대상</label>
          <label><input id="catEnabled" type="checkbox" checked style="width:auto"> 기본 활성</label>
          <label><input id="catOffline" type="checkbox" style="width:auto"> 오프라인 비상한도 지원</label>
          <label>필요 Feature Entitlement<select id="catFeature"><option value="">(없음)</option></select></label>
          <button class="p-btn p-btn-primary" id="catCreateBtn" style="align-self:flex-end">추가</button>
        </div>
      </div>
      <table class="p-table">
        <thead><tr><th>코드</th><th>이름</th><th>단위</th><th>계량</th><th>기본활성</th><th>오프라인허용</th><th>필요 Feature</th><th></th></tr></thead>
        <tbody>
          ${entries.map(c => `
            <tr>
              <td><code>${esc(c.serviceCode)}</code></td>
              <td>${esc(c.displayName)}</td>
              <td>${esc(c.unit)}</td>
              <td>${c.isMetered ? "Y" : "N"}</td>
              <td>${statusPill(c.defaultEnabled ? "Active" : "Suspended")}</td>
              <td>${c.supportsOfflineAllowance ? "Y" : "N"}</td>
              <td>${esc(c.requiredFeatureCode || "-")}</td>
              <td><button class="p-btn p-btn-sm" data-edit="${c.serviceCode}">수정</button></td>
            </tr>`).join("") || '<tr><td colspan="8" class="p-empty">등록된 서비스가 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
  `;

  const featureSelect = document.getElementById("catFeature");
  FEATURE_CODES.forEach(code => featureSelect.insertAdjacentHTML("beforeend", `<option value="${code}">${code}</option>`));

  document.getElementById("catCreateBtn").addEventListener("click", async () => {
    try {
      await apiFetch("/api/admin/usage-catalog", {
        method: "POST",
        body: JSON.stringify({
          serviceCode: document.getElementById("catCode").value.trim(),
          displayName: document.getElementById("catName").value.trim(),
          unit: document.getElementById("catUnit").value.trim(),
          isMetered: document.getElementById("catMetered").checked,
          defaultEnabled: document.getElementById("catEnabled").checked,
          supportsOfflineAllowance: document.getElementById("catOffline").checked,
          requiredFeatureCode: document.getElementById("catFeature").value || null,
        }),
      });
      showToast("서비스가 추가되었습니다.");
      renderCatalog(el);
    } catch (err) {
      showError(el, err);
    }
  });

  el.querySelectorAll("[data-edit]").forEach(btn => {
    btn.addEventListener("click", () => showEditCatalogForm(el, entries.find(e => e.serviceCode === btn.dataset.edit)));
  });
}

function showEditCatalogForm(el, entry) {
  const wrap = document.createElement("div");
  wrap.className = "p-card";
  wrap.innerHTML = `
    <div class="p-card-title">수정: ${esc(entry.serviceCode)}</div>
    <div class="p-card-body">
      <div class="p-form-row">
        <label>표시 이름<input id="editName" type="text" value="${esc(entry.displayName)}"></label>
        <label>단위<input id="editUnit" type="text" value="${esc(entry.unit)}" style="width:100px"></label>
      </div>
      <div class="p-form-row">
        <label><input id="editMetered" type="checkbox" ${entry.isMetered ? "checked" : ""} style="width:auto"> 계량 대상</label>
        <label><input id="editEnabled" type="checkbox" ${entry.defaultEnabled ? "checked" : ""} style="width:auto"> 기본 활성</label>
        <label><input id="editOffline" type="checkbox" ${entry.supportsOfflineAllowance ? "checked" : ""} style="width:auto"> 오프라인 비상한도 지원</label>
        <label>필요 Feature<select id="editFeature"><option value="">(없음)</option></select></label>
      </div>
      <div class="p-form-row">
        <button class="p-btn p-btn-primary" id="editSaveBtn">저장</button>
        <button class="p-btn" id="editCancelBtn">취소</button>
      </div>
    </div>
  `;
  el.prepend(wrap);
  const featureSelect = wrap.querySelector("#editFeature");
  FEATURE_CODES.forEach(code => {
    const opt = document.createElement("option");
    opt.value = code; opt.textContent = code;
    if (code === entry.requiredFeatureCode) opt.selected = true;
    featureSelect.appendChild(opt);
  });

  wrap.querySelector("#editCancelBtn").addEventListener("click", () => wrap.remove());
  wrap.querySelector("#editSaveBtn").addEventListener("click", async () => {
    try {
      await apiFetch(`/api/admin/usage-catalog/${entry.serviceCode}`, {
        method: "PUT",
        body: JSON.stringify({
          displayName: wrap.querySelector("#editName").value.trim(),
          unit: wrap.querySelector("#editUnit").value.trim(),
          isMetered: wrap.querySelector("#editMetered").checked,
          defaultEnabled: wrap.querySelector("#editEnabled").checked,
          supportsOfflineAllowance: wrap.querySelector("#editOffline").checked,
          requiredFeatureCode: featureSelect.value || null,
        }),
      });
      showToast("수정되었습니다.");
      renderCatalog(el);
    } catch (err) {
      showError(wrap, err);
    }
  });
}

// ── 플랜 기본값 ──
async function renderPlans(el) {
  const planCodes = await apiFetch("/api/admin/usage-plans/codes");
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">플랜 기본 포함량</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>플랜 코드<input id="planCodeInput" type="text" list="planCodeList" placeholder="예: beta"></label>
          <datalist id="planCodeList">${planCodes.map(c => `<option value="${esc(c)}">`).join("")}</datalist>
          <button class="p-btn p-btn-primary" id="planLoadBtn" style="align-self:flex-end">조회</button>
        </div>
      </div>
      <div id="planAllowanceWrap"></div>
    </div>
  `;
  document.getElementById("planLoadBtn").addEventListener("click", () => loadPlan(el));
  document.getElementById("planCodeInput").addEventListener("keydown", (e) => { if (e.key === "Enter") loadPlan(el); });

  if (planCodes.length > 0) {
    document.getElementById("planCodeInput").value = planCodes[0];
    await loadPlan(el);
  }
}

async function loadPlan(el) {
  const planCode = document.getElementById("planCodeInput").value.trim();
  const wrap = document.getElementById("planAllowanceWrap");
  if (!planCode) { wrap.innerHTML = ""; return; }
  wrap.innerHTML = '<div class="p-loading">불러오는 중…</div>';

  const [allowances, catalog] = await Promise.all([
    apiFetch(`/api/admin/usage-plans/${encodeURIComponent(planCode)}`),
    apiFetch("/api/admin/usage-catalog"),
  ]);
  const byCode = Object.fromEntries(allowances.map(a => [a.serviceCode, a]));

  wrap.innerHTML = `
    <table class="p-table">
      <thead><tr><th>서비스</th><th>포함량</th><th>한도</th><th>초과허용</th><th>오프라인비상한도</th><th></th></tr></thead>
      <tbody>
        ${catalog.map(c => {
          const a = byCode[c.serviceCode];
          return `
            <tr data-service="${c.serviceCode}">
              <td>${esc(c.serviceCode)}<br><span style="font-size:11px;color:var(--c-sub)">${esc(c.unit)}</span></td>
              <td><input type="number" step="0.01" class="pl-included" value="${a ? a.includedQuantity : 0}" style="width:100px"></td>
              <td><input type="number" step="0.01" class="pl-hardlimit" value="${a && a.hardLimitQuantity != null ? a.hardLimitQuantity : ''}" placeholder="무제한" style="width:100px"></td>
              <td><input type="checkbox" class="pl-overage" ${a && a.overageAllowed ? "checked" : ""}></td>
              <td><input type="number" step="0.01" class="pl-offline" value="${a ? a.offlineEmergencyAllowance : 0}" style="width:100px"></td>
              <td><button class="p-btn p-btn-sm p-btn-primary" data-save="${c.serviceCode}">저장</button></td>
            </tr>`;
        }).join("")}
      </tbody>
    </table>
  `;

  wrap.querySelectorAll("[data-save]").forEach(btn => {
    btn.addEventListener("click", async () => {
      const tr = btn.closest("tr");
      const body = {
        includedQuantity: parseFloat(tr.querySelector(".pl-included").value || "0"),
        hardLimitQuantity: tr.querySelector(".pl-hardlimit").value === "" ? null : parseFloat(tr.querySelector(".pl-hardlimit").value),
        overageAllowed: tr.querySelector(".pl-overage").checked,
        offlineEmergencyAllowance: parseFloat(tr.querySelector(".pl-offline").value || "0"),
      };
      try {
        await apiFetch(`/api/admin/usage-plans/${encodeURIComponent(planCode)}/${btn.dataset.save}`, {
          method: "PUT", body: JSON.stringify(body),
        });
        showToast(`${btn.dataset.save} 저장됨`);
      } catch (err) {
        showToast(err.message || "저장 실패");
      }
    });
  });
}

// ── Rate Card ──
async function renderRateCards(el) {
  const cards = await apiFetch("/api/admin/rate-cards");
  const catalog = await apiFetch("/api/admin/usage-catalog");
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        Rate Card
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">실제 청구가 아니라 "추정 비용" 표시용입니다.</span>
        <button class="p-btn p-btn-sm p-btn-primary" id="newRateCardBtn">+ 새 Rate Card</button>
      </div>
      <table class="p-table">
        <thead><tr><th>버전</th><th>상태</th><th>적용 시작</th><th>항목 수</th><th>생성일</th><th></th></tr></thead>
        <tbody>
          ${cards.map(c => `
            <tr>
              <td>${esc(c.version)}</td>
              <td>${statusPill(c.status)}</td>
              <td>${fmtDate(c.effectiveFromUtc)}</td>
              <td>${c.items.length}</td>
              <td>${fmtDate(c.createdAtUtc)}</td>
              <td>
                ${c.status === "Draft" ? `<button class="p-btn p-btn-sm p-btn-primary" data-activate="${c.id}">발행</button>` : ""}
                ${c.status === "Active" ? `<button class="p-btn p-btn-sm p-btn-danger" data-retire="${c.id}">은퇴</button>` : ""}
                <button class="p-btn p-btn-sm" data-view="${c.id}">항목 보기</button>
              </td>
            </tr>`).join("") || '<tr><td colspan="6" class="p-empty">Rate Card가 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
    <div id="rateCardDetail"></div>
  `;

  document.getElementById("newRateCardBtn").addEventListener("click", () => showNewRateCardForm(el, catalog));

  el.querySelectorAll("[data-activate]").forEach(btn => {
    btn.addEventListener("click", async () => {
      if (!confirm("이 Rate Card를 발행할까요? 기존에 Active였던 카드는 자동으로 은퇴 처리됩니다.")) return;
      await apiFetch(`/api/admin/rate-cards/${btn.dataset.activate}/activate`, { method: "POST" });
      renderRateCards(el);
    });
  });
  el.querySelectorAll("[data-retire]").forEach(btn => {
    btn.addEventListener("click", async () => {
      if (!confirm("이 Rate Card를 은퇴시킬까요?")) return;
      await apiFetch(`/api/admin/rate-cards/${btn.dataset.retire}/retire`, { method: "POST" });
      renderRateCards(el);
    });
  });
  el.querySelectorAll("[data-view]").forEach(btn => {
    btn.addEventListener("click", () => {
      const card = cards.find(c => c.id === btn.dataset.view);
      document.getElementById("rateCardDetail").innerHTML = `
        <div class="p-card">
          <div class="p-card-title">${esc(card.version)} 항목</div>
          <table class="p-table">
            <thead><tr><th>서비스</th><th>단가</th><th>통화</th><th>최소 과금 수량</th><th>반올림 규칙</th></tr></thead>
            <tbody>
              ${card.items.map(i => `<tr><td>${esc(i.serviceCode)}</td><td>${i.unitPrice}</td><td>${esc(i.currency)}</td><td>${i.minimumBillableQuantity ?? "-"}</td><td>${esc(i.roundingRule)}</td></tr>`).join("")}
            </tbody>
          </table>
        </div>`;
    });
  });
}

function showNewRateCardForm(el, catalog) {
  const wrap = document.createElement("div");
  wrap.className = "p-card";
  wrap.innerHTML = `
    <div class="p-card-title">새 Rate Card (Draft로 생성됨)</div>
    <div class="p-card-body">
      <div class="p-form-row">
        <label>버전 이름<input id="rcVersion" type="text" placeholder="예: 2026.09-v1"></label>
      </div>
      <table class="p-table">
        <thead><tr><th>서비스</th><th>단가</th><th>통화</th></tr></thead>
        <tbody>
          ${catalog.map(c => `
            <tr data-service="${c.serviceCode}">
              <td>${esc(c.serviceCode)}<br><span style="font-size:11px;color:var(--c-sub)">${esc(c.unit)}</span></td>
              <td><input type="number" step="0.0001" class="rc-price" value="0" style="width:120px"></td>
              <td><input type="text" class="rc-currency" value="KRW" style="width:60px"></td>
            </tr>`).join("")}
        </tbody>
      </table>
      <div class="p-form-row">
        <button class="p-btn p-btn-primary" id="rcSaveBtn">Draft 생성</button>
        <button class="p-btn" id="rcCancelBtn">취소</button>
      </div>
    </div>
  `;
  el.querySelector(".p-card").after(wrap);

  wrap.querySelector("#rcCancelBtn").addEventListener("click", () => wrap.remove());
  wrap.querySelector("#rcSaveBtn").addEventListener("click", async () => {
    const version = wrap.querySelector("#rcVersion").value.trim();
    if (!version) { alert("버전 이름을 입력하세요."); return; }
    const items = [...wrap.querySelectorAll("tr[data-service]")]
      .map(tr => ({
        serviceCode: tr.dataset.service,
        unitPrice: parseFloat(tr.querySelector(".rc-price").value || "0"),
        currency: tr.querySelector(".rc-currency").value.trim() || "KRW",
      }))
      .filter(i => i.unitPrice > 0);
    if (items.length === 0) { alert("단가가 0보다 큰 항목이 최소 1개 필요합니다."); return; }
    try {
      await apiFetch("/api/admin/rate-cards", { method: "POST", body: JSON.stringify({ version, items }) });
      showToast("Draft Rate Card가 생성되었습니다.");
      renderRateCards(el);
    } catch (err) {
      showError(wrap, err);
    }
  });
}

const FEATURE_CODES = [
  "core.local_operations", "remote.status_monitoring", "remote.updates",
  "remote.diagnostics", "ai.cloud_features", "messaging.advanced", "multilingual",
];
