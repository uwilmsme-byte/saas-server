// tenantBilling.js — 병원 상세의 "계약·청구" 탭. 5단계(구독·과금·청구) Admin API를 하나의 화면에 모은다:
// 계약 생성(기간·가격표·할인/특혜 지정) → 활성화 → 청구 주기 생성 → 청구서 검토/발행 → 입금 기록/조정.
// 미납으로 인한 구독기능 제한은 여기서 운영자가 직접 눌러야만 반영된다(자동 아님 — README "5단계" 참고).
window.Views = window.Views || {};

Views.tenantBilling = async function (el, tenantId) {
  const [contracts, rateCards, products] = await Promise.all([
    apiFetch(`/api/admin/tenants/${tenantId}/contracts`),
    apiFetch("/api/admin/rate-cards"),
    apiFetch("/api/admin/products?activeOnly=true"),
  ]);

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        계약
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">요금제·계약기간·할인(특혜)은 여기서 관리합니다. 실제 결제/세금계산서는 다루지 않습니다 — 입금은 운영자가 확인 후 직접 기록합니다.</span>
        <button class="p-btn p-btn-sm p-btn-primary" id="newContractBtn">+ 새 계약</button>
      </div>
      <table class="p-table">
        <thead><tr><th>계약번호</th><th>상태</th><th>청구주기</th><th>시작일</th><th>종료일</th><th></th></tr></thead>
        <tbody>
          ${contracts.map(c => `
            <tr class="clickable" data-contract="${c.id}">
              <td>${esc(c.contractNumber)}</td>
              <td>${statusPill(c.status, CONTRACT_STATUS_LABELS)}</td>
              <td>${esc(labelOf(BILLING_CYCLE_LABELS, c.billingCycle))} (매월 ${c.billingAnchorDay}일)</td>
              <td>${fmtDate(c.startsOn)}</td>
              <td>${c.endsOn ? fmtDate(c.endsOn) : "무기한"}</td>
              <td><button class="p-btn p-btn-sm" data-open="${c.id}">열기</button></td>
            </tr>`).join("") || '<tr><td colspan="6" class="p-empty">등록된 계약이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
    <div id="contractFormWrap"></div>
    <div id="contractDetailWrap"></div>
  `;

  if (rateCards.every(r => r.status !== "Active")) {
    document.getElementById("contractFormWrap").innerHTML =
      '<p style="font-size:12px;color:var(--c-sub);margin:4px 0">⚠️ "적용중"인 가격표가 없습니다. 계약을 만들기 전에 "요금 정책 &gt; 가격표"에서 먼저 가격표를 발행하세요.</p>';
  }

  document.getElementById("newContractBtn").addEventListener("click", () => showNewContractForm(el, tenantId, rateCards, products));
  el.querySelectorAll("[data-open], tr[data-contract]").forEach(node => {
    node.addEventListener("click", (e) => {
      e.stopPropagation();
      const id = node.dataset.open || node.dataset.contract;
      renderContractDetail(document.getElementById("contractDetailWrap"), tenantId, id, products);
    });
  });

  // 계약이 하나뿐이면 바로 열어서 클릭 한 번을 아낀다.
  if (contracts.length === 1) {
    renderContractDetail(document.getElementById("contractDetailWrap"), tenantId, contracts[0].id, products);
  }
};

// ── 새 계약 생성 폼 ──
function showNewContractForm(el, tenantId, rateCards, products) {
  if (products.length === 0) {
    document.getElementById("contractFormWrap").innerHTML =
      '<p class="p-error">등록된 상품이 없어 계약을 만들 수 없습니다. "요금 정책 &gt; 상품"에서 먼저 상품을 등록하세요.</p>';
    return;
  }
  if (rateCards.length === 0) {
    document.getElementById("contractFormWrap").innerHTML =
      '<p class="p-error">등록된 가격표가 없어 계약을 만들 수 없습니다. "요금 정책 &gt; 가격표"에서 먼저 가격표를 만드세요.</p>';
    return;
  }
  const wrap = document.getElementById("contractFormWrap");
  const today = new Date().toISOString().slice(0, 10);
  let lineRowSeq = 0;

  wrap.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">새 계약</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>계약번호(비우면 자동생성)<input id="ncNumber" type="text" placeholder="예: CTR-2026-0001"></label>
          <label>가격표<select id="ncRateCard">
            ${rateCards.map(r => `<option value="${r.id}" ${r.status === "Active" ? "selected" : ""}>${esc(r.version)} (${labelOf(RATE_CARD_STATUS_LABELS, r.status)})</option>`).join("")}
          </select></label>
        </div>
        <div class="p-form-row">
          <label>계약 시작일<input id="ncStarts" type="date" value="${today}"></label>
          <label><input id="ncNoEnd" type="checkbox" checked style="width:auto"> 종료일 없음(무기한)</label>
          <label>종료일<input id="ncEnds" type="date" value="${today}" disabled></label>
        </div>
        <div class="p-form-row">
          <label>청구주기<select id="ncCycle">
            <option value="Monthly">매월</option><option value="Quarterly">분기(3개월)</option><option value="Yearly">매년</option>
          </select></label>
          <label>청구 시작일(1~28)<input id="ncAnchor" type="number" min="1" max="28" value="1" style="width:70px"></label>
          <label>결제기한(발행 후 며칠)<input id="ncTerms" type="number" value="15" style="width:70px"></label>
          <label>미납 유예기간(일)<input id="ncGrace" type="number" value="14" style="width:70px"></label>
          <label><input id="ncProration" type="checkbox" checked style="width:auto"> 월중 시작/종료 시 일할계산</label>
        </div>
        <div class="p-form-row">
          <label style="flex:1">내부 메모(환자정보·결제수단 정보 절대 기재 금지)<input id="ncNotes" type="text" style="width:100%"></label>
        </div>

        <div class="p-card-title" style="margin-top:16px">
          계약 항목(상품)
          <button class="p-btn p-btn-sm" id="ncAddLineBtn">+ 상품 추가</button>
        </div>
        <table class="p-table">
          <thead><tr><th>상품</th><th>수량</th><th>단가 override</th><th>포함량 override</th><th>할인(특혜)</th><th>할인값</th><th>적용 시작</th><th>적용 종료(무료기간 등)</th><th></th></tr></thead>
          <tbody id="ncLineBody"></tbody>
        </table>

        <div class="p-form-row" style="margin-top:12px">
          <button class="p-btn p-btn-primary" id="ncSaveBtn">계약 생성(초안)</button>
          <button class="p-btn" id="ncCancelBtn">취소</button>
        </div>
      </div>
    </div>
  `;

  document.getElementById("ncNoEnd").addEventListener("change", (e) => {
    document.getElementById("ncEnds").disabled = e.target.checked;
  });
  document.getElementById("ncCancelBtn").addEventListener("click", () => { wrap.innerHTML = ""; });

  function addLineRow() {
    const rowId = `ncLine${lineRowSeq++}`;
    const tbody = document.getElementById("ncLineBody");
    const tr = document.createElement("tr");
    tr.id = rowId;
    tr.innerHTML = `
      <td><select class="nl-product">
        ${products.map(p => `<option value="${p.productCode}" data-type="${p.productType}">${esc(p.displayName)} (${labelOf(PRODUCT_TYPE_LABELS, p.productType)})</option>`).join("")}
      </select></td>
      <td><input type="number" class="nl-qty" value="1" min="0" step="1" style="width:60px"></td>
      <td><input type="number" class="nl-price" placeholder="가격표 단가 사용" step="1" style="width:110px"></td>
      <td><input type="number" class="nl-included" placeholder="가격표 값 사용" step="1" style="width:100px"></td>
      <td><select class="nl-discount">
        <option value="None">없음</option><option value="Percentage">정률(%)</option><option value="FixedAmount">정액(원)</option>
      </select></td>
      <td><input type="number" class="nl-discountvalue" step="0.01" style="width:80px" disabled></td>
      <td><input type="date" class="nl-starts" value="${today}"></td>
      <td><input type="date" class="nl-ends" placeholder="비우면 계속 적용"></td>
      <td><button class="p-btn p-btn-sm p-btn-danger" data-remove-line>삭제</button></td>
    `;
    tbody.appendChild(tr);
    tr.querySelector(".nl-discount").addEventListener("change", (e) => {
      tr.querySelector(".nl-discountvalue").disabled = e.target.value === "None";
    });
    tr.querySelector("[data-remove-line]").addEventListener("click", () => tr.remove());
  }
  document.getElementById("ncAddLineBtn").addEventListener("click", addLineRow);
  addLineRow(); // 기본 1줄은 바로 보여준다

  document.getElementById("ncSaveBtn").addEventListener("click", async () => {
    const noEnd = document.getElementById("ncNoEnd").checked;
    const lineRows = [...document.querySelectorAll("#ncLineBody tr")];
    if (lineRows.length === 0) { alert("계약 항목을 최소 1개 추가하세요."); return; }

    const lineItems = lineRows.map(tr => {
      const productSelect = tr.querySelector(".nl-product");
      const productType = productSelect.selectedOptions[0].dataset.type; // Recurring/OneTime/Metered → 그대로 billingType으로 사용
      const priceRaw = tr.querySelector(".nl-price").value;
      const includedRaw = tr.querySelector(".nl-included").value;
      const discountType = tr.querySelector(".nl-discount").value;
      const discountValueRaw = tr.querySelector(".nl-discountvalue").value;
      const endsRaw = tr.querySelector(".nl-ends").value;
      return {
        productCode: productSelect.value,
        quantity: Number(tr.querySelector(".nl-qty").value || "1"),
        billingType: productType,
        unitPriceOverrideExcludingVat: priceRaw === "" ? null : Number(priceRaw),
        includedQuantityOverride: includedRaw === "" ? null : Number(includedRaw),
        discountType,
        discountValue: discountType === "None" || discountValueRaw === "" ? null : Number(discountValueRaw),
        startsOn: tr.querySelector(".nl-starts").value ? new Date(tr.querySelector(".nl-starts").value).toISOString() : null,
        endsOn: endsRaw ? new Date(endsRaw).toISOString() : null,
      };
    });

    const body = {
      contractNumber: document.getElementById("ncNumber").value.trim() || null,
      startsOn: new Date(document.getElementById("ncStarts").value).toISOString(),
      endsOn: noEnd ? null : new Date(document.getElementById("ncEnds").value).toISOString(),
      billingCycle: document.getElementById("ncCycle").value,
      billingAnchorDay: Number(document.getElementById("ncAnchor").value || "1"),
      rateCardId: document.getElementById("ncRateCard").value,
      paymentTermsDays: Number(document.getElementById("ncTerms").value || "15"),
      graceDays: Number(document.getElementById("ncGrace").value || "14"),
      prorationEnabled: document.getElementById("ncProration").checked,
      notesInternal: document.getElementById("ncNotes").value.trim() || null,
      lineItems,
    };

    try {
      const contract = await apiFetch(`/api/admin/tenants/${tenantId}/contracts`, { method: "POST", body: JSON.stringify(body) });
      showToast(`계약 "${contract.contractNumber}"이(가) 생성되었습니다(초안). 활성화해야 실제로 적용됩니다.`);
      location.reload();
    } catch (err) {
      showError(wrap, err);
    }
  });
}

// ── 계약 상세: 상태 전이 + 계약 항목 + 청구서 ──
async function renderContractDetail(el, tenantId, contractId, products) {
  el.innerHTML = '<div class="p-loading">불러오는 중…</div>';
  const contract = await apiFetch(`/api/admin/contracts/${contractId}`);
  const productByCode = Object.fromEntries(products.map(p => [p.productCode, p]));

  const actionButtons = [];
  if (contract.status === "Draft") {
    actionButtons.push(`<button class="p-btn p-btn-sm p-btn-primary" data-activate>계약 활성화</button>`);
  }
  if (contract.status === "Active" || contract.status === "Suspended") {
    actionButtons.push(`<button class="p-btn p-btn-sm" data-generate-period>청구 주기 생성</button>`);
    actionButtons.push(`<button class="p-btn p-btn-sm p-btn-danger" data-end>계약 종료</button>`);
  }
  if (contract.status !== "Ended" && contract.status !== "Cancelled") {
    actionButtons.push(`<button class="p-btn p-btn-sm p-btn-danger" data-cancel>계약 취소</button>`);
  }

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        ${esc(contract.contractNumber)} ${statusPill(contract.status, CONTRACT_STATUS_LABELS)}
        <span style="font-size:12px;font-weight:400">&nbsp;${actionButtons.join(" ")}</span>
      </div>
      <div class="p-card-body">
        <div class="p-form-row"><b>기간</b>&nbsp;${fmtDate(contract.startsOn)} ~ ${contract.endsOn ? fmtDate(contract.endsOn) : "무기한"}</div>
        <div class="p-form-row"><b>청구주기</b>&nbsp;${esc(labelOf(BILLING_CYCLE_LABELS, contract.billingCycle))}(매월 ${contract.billingAnchorDay}일 기준) · 결제기한 ${contract.paymentTermsDays}일 · 미납유예 ${contract.graceDays}일</div>
      </div>
      <table class="p-table">
        <thead><tr><th>상품</th><th>과금방식</th><th>수량</th><th>단가override</th><th>할인</th><th>적용기간</th></tr></thead>
        <tbody>
          ${contract.lineItems.map(l => `
            <tr>
              <td>${esc(productByCode[l.productCode]?.displayName || l.productCode)}</td>
              <td>${esc(labelOf(CONTRACT_LINE_BILLING_TYPE_LABELS, l.billingType))}</td>
              <td>${l.quantity}</td>
              <td>${l.unitPriceOverrideExcludingVat != null ? Number(l.unitPriceOverrideExcludingVat).toLocaleString() + "원" : "가격표 단가"}</td>
              <td>${l.discountType === "None" ? "-" : `${esc(labelOf(DISCOUNT_TYPE_LABELS, l.discountType))} ${l.discountValue}${l.discountType === "Percentage" ? "%" : "원"}`}</td>
              <td>${fmtDate(l.startsOn)} ~ ${l.endsOn ? fmtDate(l.endsOn) : "계속"}</td>
            </tr>`).join("")}
        </tbody>
      </table>
    </div>

    <div class="p-card">
      <div class="p-card-title">
        구독 기능 제한(미납 대응)
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">grace 기간이 끝나도 자동으로는 아무 것도 꺼지지 않습니다. 필요할 때만 아래에서 직접 실행하세요. core.local_operations(로컬 핵심 기능)는 이 조작으로도 절대 꺼지지 않습니다.</span>
      </div>
      <div class="p-card-body">
        <button class="p-btn p-btn-sm p-btn-danger" data-restrict>지금 구독 기능 제한</button>
        <button class="p-btn p-btn-sm" data-restore>제한 해제</button>
      </div>
    </div>

    <div id="invoiceListWrap"></div>
  `;

  el.querySelector("[data-activate]")?.addEventListener("click", async () => {
    if (!confirm("계약을 활성화할까요? 활성화하는 즉시 이 병원의 구독 상태가 갱신됩니다.")) return;
    await apiFetch(`/api/admin/contracts/${contractId}/activate`, { method: "POST" });
    showToast("계약이 활성화되었습니다.");
    renderContractDetail(el, tenantId, contractId, products);
  });
  el.querySelector("[data-end]")?.addEventListener("click", async () => {
    if (!confirm("계약을 지금 종료할까요? 구독 기능이 즉시 종료 처리됩니다(핵심 로컬 기능은 유지됩니다).")) return;
    await apiFetch(`/api/admin/contracts/${contractId}/end`, { method: "POST" });
    showToast("계약이 종료되었습니다.");
    renderContractDetail(el, tenantId, contractId, products);
  });
  el.querySelector("[data-cancel]")?.addEventListener("click", async () => {
    if (!confirm("계약을 취소할까요?")) return;
    await apiFetch(`/api/admin/contracts/${contractId}/cancel`, { method: "POST" });
    showToast("계약이 취소되었습니다.");
    renderContractDetail(el, tenantId, contractId, products);
  });
  el.querySelector("[data-generate-period]")?.addEventListener("click", async () => {
    const periods = await apiFetch("/api/admin/billing-periods/generate", { method: "POST", body: JSON.stringify({ contractId }) });
    showToast(periods.length > 0 ? `청구 주기 ${periods.length}건이 생성되었습니다(초안 청구서 포함).` : "이미 끝난 청구 주기가 없습니다 — 아직 만들 게 없습니다.");
    renderInvoices(document.getElementById("invoiceListWrap"), tenantId, contractId, products);
  });
  el.querySelector("[data-restrict]").addEventListener("click", async () => {
    if (!confirm("지금 구독 기능을 제한할까요? (핵심 로컬 기능은 계속 동작합니다)")) return;
    await apiFetch(`/api/admin/contracts/${contractId}/restrict-subscription-features`, { method: "POST" });
    showToast("구독 기능이 제한되었습니다.");
  });
  el.querySelector("[data-restore]").addEventListener("click", async () => {
    await apiFetch(`/api/admin/contracts/${contractId}/restore-subscription-features`, { method: "POST" });
    showToast("제한이 해제되었습니다.");
  });

  await renderInvoices(document.getElementById("invoiceListWrap"), tenantId, contractId, products);
}

// ── 청구서 목록 + 상세(라인/입금/조정) ──
async function renderInvoices(el, tenantId, contractId, products) {
  el.innerHTML = '<div class="p-loading">불러오는 중…</div>';
  const invoices = (await apiFetch(`/api/admin/invoices?tenantId=${tenantId}`))
    .filter(i => i.customerContractId === contractId);

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">청구서</div>
      <table class="p-table">
        <thead><tr><th>청구서 번호</th><th>상태</th><th>발행일</th><th>결제기한</th><th>합계</th><th>미수금</th><th></th></tr></thead>
        <tbody>
          ${invoices.map(i => `
            <tr class="clickable" data-invoice="${i.id}">
              <td>${esc(i.invoiceNumber)}</td>
              <td>${statusPill(i.status, INVOICE_STATUS_LABELS)}</td>
              <td>${fmtDate(i.issueDate)}</td>
              <td>${fmtDate(i.dueDate)}</td>
              <td>${Number(i.totalAmountIncludingVat).toLocaleString()}원</td>
              <td>${Number(i.outstandingAmount).toLocaleString()}원</td>
              <td><button class="p-btn p-btn-sm" data-open-invoice="${i.id}">열기</button></td>
            </tr>`).join("") || '<tr><td colspan="7" class="p-empty">청구서가 없습니다. 위 "청구 주기 생성"을 눌러 만드세요.</td></tr>'}
        </tbody>
      </table>
    </div>
    <div id="invoiceDetailWrap"></div>
  `;

  el.querySelectorAll("[data-open-invoice], tr[data-invoice]").forEach(node => {
    node.addEventListener("click", (e) => {
      e.stopPropagation();
      const id = node.dataset.openInvoice || node.dataset.invoice;
      renderInvoiceDetail(document.getElementById("invoiceDetailWrap"), tenantId, contractId, id, products);
    });
  });
}

async function renderInvoiceDetail(el, tenantId, contractId, invoiceId, products) {
  el.innerHTML = '<div class="p-loading">불러오는 중…</div>';
  const invoice = await apiFetch(`/api/admin/invoices/${invoiceId}`);
  const productByCode = Object.fromEntries(products.map(p => [p.productCode, p]));

  const actions = [];
  if (invoice.status === "Draft") {
    actions.push(`<button class="p-btn p-btn-sm" data-recalc>재계산</button>`);
    actions.push(`<button class="p-btn p-btn-sm" data-review>검토 요청</button>`);
    actions.push(`<button class="p-btn p-btn-sm p-btn-primary" data-issue>발행</button>`);
  }
  if (invoice.status === "ReadyForReview") {
    actions.push(`<button class="p-btn p-btn-sm p-btn-primary" data-issue>발행</button>`);
  }
  if (!["Draft", "Voided", "Paid"].includes(invoice.status)) {
    actions.push(`<button class="p-btn p-btn-sm" data-record-payment>입금 기록</button>`);
  }
  if (invoice.status !== "Draft" && invoice.status !== "ReadyForReview") {
    actions.push(`<button class="p-btn p-btn-sm" data-adjust>요금 조정(감액/증액/탕감)</button>`);
  }
  if (!["Paid", "Voided"].includes(invoice.status)) {
    actions.push(`<button class="p-btn p-btn-sm p-btn-danger" data-void>청구서 취소(void)</button>`);
  }

  el.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        ${esc(invoice.invoiceNumber)} ${statusPill(invoice.status, INVOICE_STATUS_LABELS)}
        <span style="font-size:12px;font-weight:400">&nbsp;${actions.join(" ")}</span>
      </div>
      <div class="p-card-body">
        <div class="p-form-row"><b>공급가</b>&nbsp;${Number(invoice.subtotalExcludingVat).toLocaleString()}원 · <b>부가세</b>&nbsp;${Number(invoice.vatAmount).toLocaleString()}원 · <b>합계</b>&nbsp;${Number(invoice.totalAmountIncludingVat).toLocaleString()}원</div>
        <div class="p-form-row"><b>납부</b>&nbsp;${Number(invoice.paidAmount).toLocaleString()}원 / <b>미수금</b>&nbsp;${Number(invoice.outstandingAmount).toLocaleString()}원</div>
      </div>
      <table class="p-table">
        <thead><tr><th>구분</th><th>상품</th><th>수량</th><th>단가</th><th>공급가</th><th>부가세</th><th>합계</th></tr></thead>
        <tbody>
          ${invoice.lineItems.map(l => `
            <tr>
              <td>${esc(labelOf({ Subscription: "정기구독", Usage: "종량", OneTime: "일회성", Discount: "할인", Credit: "크레딧", ManualAdjustment: "수동조정" }, l.lineType))}</td>
              <td>${esc(l.description)}<br><span style="font-size:11px;color:var(--c-sub)">${esc(productByCode[l.productCode]?.displayName || l.productCode)}</span></td>
              <td>${l.quantity}</td>
              <td>${Number(l.unitPriceExcludingVat).toLocaleString()}</td>
              <td>${Number(l.lineAmountExcludingVat).toLocaleString()}원</td>
              <td>${Number(l.vatAmount).toLocaleString()}원</td>
              <td>${Number(l.totalAmountIncludingVat).toLocaleString()}원</td>
            </tr>`).join("")}
        </tbody>
      </table>
    </div>
    <div id="invoiceActionFormWrap"></div>
  `;

  el.querySelector("[data-recalc]")?.addEventListener("click", async () => {
    await apiFetch(`/api/admin/invoices/${invoiceId}/recalculate`, { method: "POST" });
    showToast("재계산되었습니다.");
    renderInvoiceDetail(el, tenantId, contractId, invoiceId, products);
  });
  el.querySelector("[data-review]")?.addEventListener("click", async () => {
    await apiFetch(`/api/admin/invoices/${invoiceId}/submit-for-review`, { method: "POST" });
    showToast("검토 대기로 전환되었습니다.");
    renderInvoiceDetail(el, tenantId, contractId, invoiceId, products);
  });
  el.querySelector("[data-issue]")?.addEventListener("click", async () => {
    if (!confirm("이 청구서를 발행할까요? 발행 후에는 금액을 직접 수정할 수 없고, 조정(adjustment)으로만 바꿀 수 있습니다.")) return;
    await apiFetch(`/api/admin/invoices/${invoiceId}/issue`, { method: "POST" });
    showToast("발행되었습니다.");
    renderInvoiceDetail(el, tenantId, contractId, invoiceId, products);
  });
  el.querySelector("[data-void]")?.addEventListener("click", () => {
    const reason = prompt("취소 사유를 입력하세요:");
    if (!reason) return;
    apiFetch(`/api/admin/invoices/${invoiceId}/void`, { method: "POST", body: JSON.stringify({ reason }) })
      .then(() => { showToast("청구서가 취소되었습니다."); renderInvoiceDetail(el, tenantId, contractId, invoiceId, products); })
      .catch(err => showError(el, err));
  });
  el.querySelector("[data-record-payment]")?.addEventListener("click", () => showPaymentForm(el, tenantId, contractId, invoiceId, products));
  el.querySelector("[data-adjust]")?.addEventListener("click", () => showAdjustmentForm(el, tenantId, contractId, invoiceId, products, invoice.tenantId));
}

function showPaymentForm(el, tenantId, contractId, invoiceId, products) {
  const wrap = document.getElementById("invoiceActionFormWrap");
  wrap.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">입금 기록</div>
      <div class="p-card-body">
        <div class="p-form-row">
          <label>입금 수단<select id="pmMethod">
            ${Object.entries(PAYMENT_METHOD_LABELS).map(([v, l]) => `<option value="${v}">${l}</option>`).join("")}
          </select></label>
          <label>입금액(원)<input id="pmAmount" type="number" step="1"></label>
          <label>참고번호(선택)<input id="pmRef" type="text" placeholder="계좌 적요/거래번호 등"></label>
        </div>
        <div class="p-form-row">
          <label style="flex:1">메모(카드/계좌번호 등 민감정보 기재 금지)<input id="pmNotes" type="text" style="width:100%"></label>
        </div>
        <div class="p-form-row">
          <button class="p-btn p-btn-primary" id="pmSaveBtn">기록</button>
          <button class="p-btn" id="pmCancelBtn">취소</button>
        </div>
      </div>
    </div>`;
  document.getElementById("pmCancelBtn").addEventListener("click", () => { wrap.innerHTML = ""; });
  document.getElementById("pmSaveBtn").addEventListener("click", async () => {
    const amount = Number(document.getElementById("pmAmount").value || "0");
    if (amount <= 0) { alert("입금액을 입력하세요."); return; }
    try {
      await apiFetch(`/api/admin/invoices/${invoiceId}/payments`, {
        method: "POST",
        body: JSON.stringify({
          paymentMethod: document.getElementById("pmMethod").value,
          amount,
          referenceNumber: document.getElementById("pmRef").value.trim() || null,
          notesInternal: document.getElementById("pmNotes").value.trim() || null,
        }),
      });
      showToast("입금이 기록되었습니다.");
      renderInvoiceDetail(el, tenantId, contractId, invoiceId, products);
    } catch (err) {
      showError(wrap, err);
    }
  });
}

function showAdjustmentForm(el, tenantId, contractId, invoiceId, products, invoiceTenantId) {
  const wrap = document.getElementById("invoiceActionFormWrap");
  wrap.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">요금 조정</div>
      <div class="p-card-body">
        <p style="font-size:12px;color:var(--c-sub);margin:0 0 8px">확정된 청구서 금액 자체는 바뀌지 않고, 미수금(outstanding)에 이 조정이 반영됩니다. 모든 조정은 감사 로그에 사유/승인자와 함께 남습니다.</p>
        <div class="p-form-row">
          <label>조정 유형<select id="adjType">
            ${Object.entries(ADJUSTMENT_TYPE_LABELS).map(([v, l]) => `<option value="${v}">${l}</option>`).join("")}
          </select></label>
          <label>금액(공급가, 원)<input id="adjAmount" type="number" step="1"></label>
          <label>부가세율<input id="adjVat" type="number" step="0.01" value="0.10" style="width:70px"></label>
        </div>
        <div class="p-form-row">
          <label>사유 코드<input id="adjReasonCode" type="text" placeholder="예: BETA_COURTESY, BILLING_ERROR"></label>
        </div>
        <div class="p-form-row">
          <label style="flex:1">사유 설명<input id="adjReasonDesc" type="text" style="width:100%" placeholder="예: 베타 기간 청구 오류로 인한 감액"></label>
        </div>
        <div class="p-form-row">
          <button class="p-btn p-btn-primary" id="adjSaveBtn">등록</button>
          <button class="p-btn" id="adjCancelBtn">취소</button>
        </div>
      </div>
    </div>`;
  document.getElementById("adjCancelBtn").addEventListener("click", () => { wrap.innerHTML = ""; });
  document.getElementById("adjSaveBtn").addEventListener("click", async () => {
    const amount = Number(document.getElementById("adjAmount").value || "0");
    const reasonCode = document.getElementById("adjReasonCode").value.trim();
    const reasonDesc = document.getElementById("adjReasonDesc").value.trim();
    if (amount <= 0 || !reasonCode || !reasonDesc) { alert("금액/사유 코드/사유 설명을 모두 입력하세요."); return; }
    try {
      await apiFetch(`/api/admin/invoices/${invoiceId}/adjustments`, {
        method: "POST",
        body: JSON.stringify({
          adjustmentType: document.getElementById("adjType").value,
          amountExcludingVat: amount,
          vatRate: Number(document.getElementById("adjVat").value || "0.1"),
          reasonCode,
          reasonDescription: reasonDesc,
        }),
      });
      showToast("조정이 등록되었습니다.");
      renderInvoiceDetail(el, tenantId, contractId, invoiceId, products);
    } catch (err) {
      showError(wrap, err);
    }
  });
}
