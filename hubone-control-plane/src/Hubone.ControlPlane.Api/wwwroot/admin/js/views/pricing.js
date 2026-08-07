window.Views = window.Views || {};

Views.pricing = async function (container) {
  container.innerHTML = `
    <div class="p-nav" id="pricingSubnav" style="position:static;border-radius:var(--radius);border:1px solid var(--c-border);background:var(--c-surface);margin-bottom:12px">
      <a data-tab="catalog" class="active">서비스 카탈로그</a>
      <a data-tab="products">상품</a>
      <a data-tab="subplans">구독 플랜(구버전)</a>
      <a data-tab="plans">플랜 기본 포함량</a>
      <a data-tab="ratecards">가격표</a>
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

  // 서브탭도 dashboard.js와 같은 문제가 있었다 — #pricingTabContent는 탭이 바뀌어도 재사용되는
  // 같은 엘리먼트라서, 이전 탭에서 시작된 fetch가 늦게 응답하면 이미 사라진 엘리먼트를 찾아
  // addEventListener를 걸려다 null 에러가 났다(2026-08-07 발견). renderToken으로 "이 렌더가 아직
  // 최신 탭인지"를 확인해서, 아니면 조용히 버린다.
  let renderToken = 0;
  async function render(tab) {
    const myToken = ++renderToken;
    const el = document.getElementById("pricingTabContent");
    el.innerHTML = '<div class="p-loading">불러오는 중…</div>';
    const isCurrent = () => myToken === renderToken;
    if (tab === "catalog") return renderCatalog(el, isCurrent);
    if (tab === "products") return renderProducts(el, isCurrent);
    if (tab === "subplans") return renderSubscriptionPlans(el, isCurrent);
    if (tab === "plans") return renderPlans(el, isCurrent);
    if (tab === "ratecards") return renderRateCards(el, isCurrent);
  }
  await render("catalog");
};

// ── 서비스 카탈로그 ──
async function renderCatalog(el, isCurrent) {
  const entries = await apiFetch("/api/admin/usage-catalog");
  if (isCurrent && !isCurrent()) return;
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
          <label>사용에 필요한 기능(Feature)<select id="catFeature"><option value="">(없음)</option></select></label>
          <button class="p-btn p-btn-primary" id="catCreateBtn" style="align-self:flex-end">추가</button>
        </div>
      </div>
      <table class="p-table">
        <thead><tr><th>코드</th><th>이름</th><th>단위</th><th>계량</th><th>기본활성</th><th>오프라인허용</th><th>사용에 필요한 기능</th><th></th></tr></thead>
        <tbody>
          ${entries.map(c => `
            <tr>
              <td><code>${esc(c.serviceCode)}</code></td>
              <td>${esc(c.displayName)}</td>
              <td>${esc(c.unit)}</td>
              <td>${c.isMetered ? "Y" : "N"}</td>
              <td>${statusPill(c.defaultEnabled ? "Active" : "Suspended", { Active: "사용중", Suspended: "비활성" })}</td>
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
        <label>사용에 필요한 기능<select id="editFeature"><option value="">(없음)</option></select></label>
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

// ── 상품 (ProductCatalogItem — 5단계 계약/청구에서 쓰는 "팔 수 있는 것" 목록) ──
async function renderProducts(el, isCurrent) {
  const products = await apiFetch("/api/admin/products");
  if (isCurrent && !isCurrent()) return;
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        상품
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">계약(병원 상세 &gt; "계약·청구" 탭)에 담을 수 있는 일회성/정기구독/종량제 상품 목록입니다. 가격은 여기가 아니라 "가격표" 탭에서 정합니다.</span>
        <button class="p-btn p-btn-sm p-btn-primary" id="newProductBtn">+ 새 상품</button>
      </div>
      <table class="p-table">
        <thead><tr><th>상품 코드</th><th>표시 이름</th><th>과금 방식</th><th>단위</th><th>연결된 서비스</th><th>상태</th><th></th></tr></thead>
        <tbody>
          ${products.map(p => `
            <tr>
              <td><code>${esc(p.productCode)}</code></td>
              <td>${esc(p.displayName)}</td>
              <td>${esc(labelOf(PRODUCT_TYPE_LABELS, p.productType))}</td>
              <td>${esc(labelOf(BILLING_UNIT_LABELS, p.billingUnit))}</td>
              <td>${esc(p.serviceCode || "-")}</td>
              <td>${p.isActive ? statusPill("Active", { Active: "사용중" }) : statusPill("Suspended", { Suspended: "비활성" })}</td>
              <td><button class="p-btn p-btn-sm" data-edit="${p.id}">수정</button></td>
            </tr>`).join("") || '<tr><td colspan="7" class="p-empty">등록된 상품이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
    <div id="productFormWrap"></div>
  `;

  document.getElementById("newProductBtn").addEventListener("click", () => showNewProductForm(el));
  el.querySelectorAll("[data-edit]").forEach(btn => {
    btn.addEventListener("click", () => showEditProductForm(el, products.find(p => p.id === btn.dataset.edit)));
  });
}

function showNewProductForm(el) {
  const wrap = document.getElementById("productFormWrap");
  wrap.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">새 상품</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>상품 코드<input id="npCode" type="text" placeholder="예: hubone.multilingual.option"></label>
          <label>표시 이름<input id="npName" type="text" placeholder="예: 외국어 자동응대 옵션"></label>
        </div>
        <div class="p-form-row">
          <label>과금 방식<select id="npType">
            <option value="Recurring">정기구독 (매달/매년 반복 청구)</option>
            <option value="OneTime">일회성 (한 번만 청구)</option>
            <option value="Metered">종량제 (사용량 원장 기준 청구)</option>
          </select></label>
          <label>단위<select id="npUnit">
            <option value="Month">월</option><option value="Year">년</option><option value="Each">건</option>
            <option value="Seconds">초</option><option value="Tokens">토큰</option><option value="Messages">건(메시지)</option>
          </select></label>
          <label>연결된 서비스(종량제만)<input id="npServiceCode" type="text" placeholder="예: ai.stt.seconds (없으면 비워둠)"></label>
        </div>
        <div class="p-form-row">
          <button class="p-btn p-btn-primary" id="npSaveBtn">생성</button>
          <button class="p-btn" id="npCancelBtn">취소</button>
        </div>
      </div>
    </div>`;

  document.getElementById("npCancelBtn").addEventListener("click", () => { wrap.innerHTML = ""; });
  document.getElementById("npSaveBtn").addEventListener("click", async () => {
    try {
      await apiFetch("/api/admin/products", {
        method: "POST",
        body: JSON.stringify({
          productCode: document.getElementById("npCode").value.trim(),
          displayName: document.getElementById("npName").value.trim(),
          productType: document.getElementById("npType").value,
          billingUnit: document.getElementById("npUnit").value,
          serviceCode: document.getElementById("npServiceCode").value.trim() || null,
        }),
      });
      showToast("상품이 생성되었습니다.");
      wrap.innerHTML = "";
      renderProducts(el);
    } catch (err) {
      showError(wrap, err);
    }
  });
}

function showEditProductForm(el, product) {
  const wrap = document.getElementById("productFormWrap");
  wrap.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">수정: ${esc(product.productCode)}</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>표시 이름<input id="epName" type="text" value="${esc(product.displayName)}"></label>
          <label><input id="epActive" type="checkbox" ${product.isActive ? "checked" : ""} style="width:auto"> 사용중(신규 계약에 노출)</label>
        </div>
        <div class="p-form-row">
          <button class="p-btn p-btn-primary" id="epSaveBtn">저장</button>
          <button class="p-btn" id="epCancelBtn">취소</button>
        </div>
      </div>
    </div>`;

  document.getElementById("epCancelBtn").addEventListener("click", () => { wrap.innerHTML = ""; });
  document.getElementById("epSaveBtn").addEventListener("click", async () => {
    try {
      await apiFetch(`/api/admin/products/${product.id}`, {
        method: "PUT",
        body: JSON.stringify({
          displayName: document.getElementById("epName").value.trim(),
          isActive: document.getElementById("epActive").checked,
        }),
      });
      showToast("저장되었습니다.");
      wrap.innerHTML = "";
      renderProducts(el);
    } catch (err) {
      showError(wrap, err);
    }
  });
}

// ── 구독 플랜 (Plan 마스터 — 월 정액료/기간제 데모) ──
async function renderSubscriptionPlans(el, isCurrent) {
  const plans = await apiFetch("/api/admin/plans");
  if (isCurrent && !isCurrent()) return;
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        구독 플랜
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">정액제/종량제/월정액+종량제 하이브리드는 전부 "표준"으로 만들고 월 정액료로 구분합니다(0원=순수 종량제). 기간제 데모는 배정 시 자동 만료됩니다.</span>
        <button class="p-btn p-btn-sm p-btn-primary" id="newPlanBtn">+ 새 플랜</button>
      </div>
      <table class="p-table">
        <thead><tr><th>코드</th><th>표시 이름</th><th>유형</th><th>월 정액료</th><th>데모 기간</th><th>상태</th><th></th></tr></thead>
        <tbody>
          ${plans.map(p => `
            <tr>
              <td><code>${esc(p.planCode)}</code></td>
              <td>${esc(p.displayName)}</td>
              <td>${p.billingType === "TimeLimitedDemo" ? "기간제 데모" : "표준"}</td>
              <td>${p.monthlyPriceKrw != null ? Number(p.monthlyPriceKrw).toLocaleString() + "원" : "0원(종량제)"}</td>
              <td>${p.demoDurationDays != null ? p.demoDurationDays + "일" : "-"}</td>
              <td>${statusPill(p.status, RATE_CARD_STATUS_LABELS)}</td>
              <td>
                <button class="p-btn p-btn-sm" data-edit="${p.planCode}">수정</button>
                ${p.status === "Draft" ? `<button class="p-btn p-btn-sm p-btn-primary" data-activate="${p.planCode}">활성화</button>` : ""}
                ${p.status === "Active" ? `<button class="p-btn p-btn-sm p-btn-danger" data-retire="${p.planCode}">은퇴</button>` : ""}
              </td>
            </tr>`).join("") || '<tr><td colspan="7" class="p-empty">등록된 플랜이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
    <div id="planFormWrap"></div>
  `;

  document.getElementById("newPlanBtn").addEventListener("click", () => showPlanForm(el, null));
  el.querySelectorAll("[data-edit]").forEach(btn => {
    btn.addEventListener("click", () => showPlanForm(el, plans.find(p => p.planCode === btn.dataset.edit)));
  });
  el.querySelectorAll("[data-activate]").forEach(btn => {
    btn.addEventListener("click", async () => {
      await apiFetch(`/api/admin/plans/${encodeURIComponent(btn.dataset.activate)}/activate`, { method: "POST" });
      showToast("활성화되었습니다.");
      renderSubscriptionPlans(el);
    });
  });
  el.querySelectorAll("[data-retire]").forEach(btn => {
    btn.addEventListener("click", async () => {
      if (!confirm("이 플랜을 은퇴시킬까요? 이미 배정된 병원에는 영향 없고, 앞으로 새로 배정만 못 합니다.")) return;
      await apiFetch(`/api/admin/plans/${encodeURIComponent(btn.dataset.retire)}/retire`, { method: "POST" });
      showToast("은퇴되었습니다.");
      renderSubscriptionPlans(el);
    });
  });
}

function showPlanForm(el, plan) {
  const isNew = !plan;
  const wrap = document.getElementById("planFormWrap");
  wrap.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">${isNew ? "새 플랜" : `수정: ${esc(plan.planCode)}`}</div>
      <div class="p-card-body">
        <div class="p-form-row">
          ${isNew ? `<label>플랜 코드<input id="pfCode" type="text" placeholder="예: basic"></label>` : ""}
          <label>표시 이름<input id="pfName" type="text" value="${isNew ? "" : esc(plan.displayName)}" placeholder="예: 베이직"></label>
          ${isNew ? `<label>유형<select id="pfType">
            <option value="Standard">표준(정액/종량/하이브리드)</option>
            <option value="TimeLimitedDemo">기간제 데모</option>
          </select></label>` : ""}
        </div>
        <div class="p-form-row">
          <label>월 정액료(원, 종량제면 0)<input id="pfPrice" type="number" step="1" value="${plan && plan.monthlyPriceKrw != null ? plan.monthlyPriceKrw : 0}" style="width:140px"></label>
          <label>데모 기간(일, 기간제 데모만)<input id="pfDemoDays" type="number" step="1" value="${plan && plan.demoDurationDays != null ? plan.demoDurationDays : ""}" style="width:100px" ${!isNew && plan.billingType !== "TimeLimitedDemo" ? "disabled" : ""}></label>
        </div>
        <div class="p-form-row">
          <label style="flex:1">설명<input id="pfDesc" type="text" value="${plan && plan.description ? esc(plan.description) : ""}"></label>
          <label>정렬 순서<input id="pfSort" type="number" value="${plan ? plan.sortOrder : 0}" style="width:80px"></label>
        </div>
        <div class="p-form-row">
          <button class="p-btn p-btn-primary" id="pfSaveBtn">${isNew ? "생성(Draft로 저장됨)" : "저장"}</button>
          <button class="p-btn" id="pfCancelBtn">취소</button>
        </div>
      </div>
    </div>
  `;

  document.getElementById("pfCancelBtn").addEventListener("click", () => { wrap.innerHTML = ""; });
  document.getElementById("pfSaveBtn").addEventListener("click", async () => {
    const price = document.getElementById("pfPrice").value;
    const demoDaysRaw = document.getElementById("pfDemoDays").value;
    const body = {
      displayName: document.getElementById("pfName").value.trim(),
      monthlyPriceKrw: price === "" ? null : Number(price),
      demoDurationDays: demoDaysRaw === "" ? null : Number(demoDaysRaw),
      description: document.getElementById("pfDesc").value.trim() || null,
      sortOrder: Number(document.getElementById("pfSort").value || 0),
    };
    try {
      if (isNew) {
        body.planCode = document.getElementById("pfCode").value.trim();
        body.billingType = document.getElementById("pfType").value;
        await apiFetch("/api/admin/plans", { method: "POST", body: JSON.stringify(body) });
      } else {
        await apiFetch(`/api/admin/plans/${encodeURIComponent(plan.planCode)}`, { method: "PUT", body: JSON.stringify(body) });
      }
      showToast(isNew ? "플랜이 생성되었습니다." : "저장되었습니다.");
      wrap.innerHTML = "";
      renderSubscriptionPlans(el);
    } catch (err) {
      showError(wrap, err);
    }
  });
}

// ── 플랜 기본값 ──
async function renderPlans(el, isCurrent) {
  const planCodes = await apiFetch("/api/admin/usage-plans/codes");
  if (isCurrent && !isCurrent()) return;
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

// ── 가격표 (RateCard — 종량 서비스 단가 + 상품(정기구독/일회성) 단가를 함께 담는다) ──
const RATE_CARD_STATUS_LABELS = { Draft: "초안", Active: "적용중", Retired: "은퇴됨" };

async function renderRateCards(el, isCurrent) {
  const cards = await apiFetch("/api/admin/rate-cards");
  const catalog = await apiFetch("/api/admin/usage-catalog");
  const products = await apiFetch("/api/admin/products?activeOnly=true");
  if (isCurrent && !isCurrent()) return;
  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        가격표
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">병원과의 계약("계약·청구" 탭)이 실제 청구에 사용하는 단가표입니다. 한 번에 하나만 "적용중" 상태가 됩니다.</span>
        <button class="p-btn p-btn-sm p-btn-primary" id="newRateCardBtn">+ 새 가격표</button>
      </div>
      <table class="p-table">
        <thead><tr><th>버전</th><th>상태</th><th>적용 시작</th><th>항목 수</th><th>생성일</th><th></th></tr></thead>
        <tbody>
          ${cards.map(c => `
            <tr>
              <td>${esc(c.version)}</td>
              <td>${statusPill(c.status, RATE_CARD_STATUS_LABELS)}</td>
              <td>${fmtDate(c.effectiveFromUtc)}</td>
              <td>${c.items.length}</td>
              <td>${fmtDate(c.createdAtUtc)}</td>
              <td>
                ${c.status === "Draft" ? `<button class="p-btn p-btn-sm p-btn-primary" data-activate="${c.id}">적용(발행)</button>` : ""}
                ${c.status === "Active" ? `<button class="p-btn p-btn-sm p-btn-danger" data-retire="${c.id}">은퇴</button>` : ""}
                <button class="p-btn p-btn-sm" data-view="${c.id}">항목 보기</button>
              </td>
            </tr>`).join("") || '<tr><td colspan="6" class="p-empty">등록된 가격표가 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
    <div id="rateCardDetail"></div>
  `;

  document.getElementById("newRateCardBtn").addEventListener("click", () => showNewRateCardForm(el, catalog, products));

  el.querySelectorAll("[data-activate]").forEach(btn => {
    btn.addEventListener("click", async () => {
      if (!confirm("이 가격표를 적용할까요? 기존에 적용중이던 가격표는 자동으로 은퇴 처리됩니다.")) return;
      await apiFetch(`/api/admin/rate-cards/${btn.dataset.activate}/activate`, { method: "POST" });
      renderRateCards(el);
    });
  });
  el.querySelectorAll("[data-retire]").forEach(btn => {
    btn.addEventListener("click", async () => {
      if (!confirm("이 가격표를 은퇴시킬까요?")) return;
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
            <thead><tr><th>대상</th><th>단가(공급가)</th><th>부가세율</th><th>단위</th><th>포함량</th><th>초과단가</th></tr></thead>
            <tbody>
              ${card.items.map(i => `<tr>
                <td>${esc(i.serviceCode || i.productCode || "-")}</td>
                <td>${Number(i.unitPrice).toLocaleString()} ${esc(i.currency)}</td>
                <td>${(Number(i.vatRate) * 100).toFixed(0)}%</td>
                <td>${esc(labelOf(BILLING_UNIT_LABELS, i.billingUnit))}</td>
                <td>${i.includedQuantity ?? "-"}</td>
                <td>${i.overageUnitPrice ?? "(기본 단가와 동일)"}</td>
              </tr>`).join("")}
            </tbody>
          </table>
        </div>`;
    });
  });
}

function showNewRateCardForm(el, catalog, products) {
  const wrap = document.createElement("div");
  wrap.className = "p-card";
  wrap.innerHTML = `
    <div class="p-card-title">새 가격표 (초안으로 생성됨 — 검토 후 "적용"을 눌러야 실제로 쓰입니다)</div>
    <div class="p-card-body">
      <div class="p-form-row">
        <label>버전 이름<input id="rcVersion" type="text" placeholder="예: 2026.09-v1"></label>
      </div>
      <p style="font-size:12px;color:var(--c-sub);margin:4px 0">종량 서비스 단가 (0원인 항목은 이 가격표에 포함하지 않습니다)</p>
      <table class="p-table">
        <thead><tr><th>서비스</th><th>단가(공급가)</th><th>부가세율</th></tr></thead>
        <tbody>
          ${catalog.map(c => `
            <tr data-service="${c.serviceCode}">
              <td>${esc(c.serviceCode)}<br><span style="font-size:11px;color:var(--c-sub)">${esc(c.unit)}</span></td>
              <td><input type="number" step="0.0001" class="rc-price" value="0" style="width:120px"></td>
              <td><input type="number" step="0.01" class="rc-vat" value="0.10" style="width:70px"></td>
            </tr>`).join("")}
        </tbody>
      </table>
      <p style="font-size:12px;color:var(--c-sub);margin:12px 0 4px">상품(정기구독/일회성) 단가</p>
      <table class="p-table">
        <thead><tr><th>상품</th><th>단가(공급가)</th><th>부가세율</th></tr></thead>
        <tbody>
          ${products.map(p => `
            <tr data-product="${p.productCode}">
              <td>${esc(p.displayName)}<br><span style="font-size:11px;color:var(--c-sub)">${esc(p.productCode)} · ${esc(labelOf(BILLING_UNIT_LABELS, p.billingUnit))}</span></td>
              <td><input type="number" step="1" class="rc-price" value="0" style="width:120px"></td>
              <td><input type="number" step="0.01" class="rc-vat" value="0.10" style="width:70px"></td>
            </tr>`).join("") || '<tr><td colspan="3" class="p-empty">등록된 상품이 없습니다. "상품" 탭에서 먼저 만드세요.</td></tr>'}
        </tbody>
      </table>
      <div class="p-form-row">
        <button class="p-btn p-btn-primary" id="rcSaveBtn">초안 생성</button>
        <button class="p-btn" id="rcCancelBtn">취소</button>
      </div>
    </div>
  `;
  el.querySelector(".p-card").after(wrap);

  wrap.querySelector("#rcCancelBtn").addEventListener("click", () => wrap.remove());
  wrap.querySelector("#rcSaveBtn").addEventListener("click", async () => {
    const version = wrap.querySelector("#rcVersion").value.trim();
    if (!version) { alert("버전 이름을 입력하세요."); return; }
    const serviceItems = [...wrap.querySelectorAll("tr[data-service]")]
      .map(tr => ({
        serviceCode: tr.dataset.service,
        unitPrice: parseFloat(tr.querySelector(".rc-price").value || "0"),
        vatRate: parseFloat(tr.querySelector(".rc-vat").value || "0.1"),
        currency: "KRW",
      }))
      .filter(i => i.unitPrice > 0);
    const productItems = [...wrap.querySelectorAll("tr[data-product]")]
      .map(tr => ({
        productCode: tr.dataset.product,
        unitPrice: parseFloat(tr.querySelector(".rc-price").value || "0"),
        vatRate: parseFloat(tr.querySelector(".rc-vat").value || "0.1"),
        currency: "KRW",
      }))
      .filter(i => i.unitPrice > 0);
    const items = [...serviceItems, ...productItems];
    if (items.length === 0) { alert("단가가 0보다 큰 항목이 최소 1개 필요합니다."); return; }
    try {
      await apiFetch("/api/admin/rate-cards", { method: "POST", body: JSON.stringify({ version, items }) });
      showToast("가격표 초안이 생성되었습니다.");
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
