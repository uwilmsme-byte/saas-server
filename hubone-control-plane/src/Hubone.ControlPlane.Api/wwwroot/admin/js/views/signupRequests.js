window.Views = window.Views || {};

Views.signupRequests = async function (container) {
  container.innerHTML = `
    <div class="p-card">
      <div class="p-card-title">
        가입 신청
        <span style="font-size:12px;color:var(--c-sub);font-weight:400">공개 신청 페이지: <code>/signup/</code></span>
      </div>
      <div class="p-card-body">
        <div class="p-form-row">
          <button class="p-btn p-btn-sm active" data-filter="Pending">대기중</button>
          <button class="p-btn p-btn-sm" data-filter="">전체</button>
          <button class="p-btn p-btn-sm" data-filter="Approved">승인됨</button>
          <button class="p-btn p-btn-sm" data-filter="Rejected">거부됨</button>
        </div>
      </div>
      <div id="signupTableWrap"></div>
    </div>
  `;

  container.querySelectorAll("[data-filter]").forEach(btn => {
    btn.addEventListener("click", () => {
      container.querySelectorAll("[data-filter]").forEach(b => b.classList.remove("active", "p-btn-primary"));
      btn.classList.add("active", "p-btn-primary");
      load(btn.dataset.filter);
    });
  });
  container.querySelector('[data-filter="Pending"]').classList.add("p-btn-primary");

  async function load(status) {
    const wrap = document.getElementById("signupTableWrap");
    wrap.innerHTML = '<div class="p-loading">불러오는 중…</div>';
    const requests = await apiFetch("/api/admin/signup-requests" + qs({ status }));

    if (requests.length === 0) {
      wrap.innerHTML = '<div class="p-empty">해당하는 신청이 없습니다.</div>';
      return;
    }

    wrap.innerHTML = `
      <table class="p-table">
        <thead><tr><th>병원명</th><th>담당자</th><th>연락처</th><th>상태</th><th>신청일</th><th>메시지</th><th></th></tr></thead>
        <tbody>
          ${requests.map(r => `
            <tr data-id="${r.id}">
              <td>${esc(r.clinicName)}</td>
              <td>${esc(r.contactName)}</td>
              <td>${esc(r.contactEmail)}${r.contactPhone ? `<br><span style="font-size:11px;color:var(--c-sub)">${esc(r.contactPhone)}</span>` : ""}</td>
              <td>${statusPill(r.status)}</td>
              <td>${fmtDate(r.submittedAtUtc)}</td>
              <td style="max-width:220px;white-space:normal">${esc(r.message || "-")}</td>
              <td>
                ${r.status === "Pending" ? `
                  <button class="p-btn p-btn-sm p-btn-primary" data-approve="${r.id}">승인</button>
                  <button class="p-btn p-btn-sm p-btn-danger" data-reject="${r.id}">거부</button>
                ` : (r.resultingTenantId ? `<a href="#/tenants/${r.resultingTenantId}">가입병원 보기</a>` : "-")}
              </td>
            </tr>`).join("")}
        </tbody>
      </table>
    `;

    wrap.querySelectorAll("[data-approve]").forEach(btn => {
      btn.addEventListener("click", async () => {
        if (!confirm("이 신청을 승인하면 가입병원/지점이 즉시 생성되고 등록 토큰이 발급됩니다. 계속할까요?")) return;
        try {
          const resp = await apiFetch(`/api/admin/signup-requests/${btn.dataset.approve}/approve`, { method: "POST" });
          alert(
            `승인되었습니다.\n\n` +
            `등록 토큰(1회만 표시됨):\n${resp.enrollmentToken}\n\n` +
            `만료: ${fmtDate(resp.enrollmentTokenExpiresAtUtc)}\n\n` +
            `이 토큰을 신청 병원 담당자에게 안전한 채널로 전달하세요.`
          );
          load(document.querySelector("[data-filter].p-btn-primary").dataset.filter);
        } catch (err) {
          showToast(err.message || "승인 처리 중 오류가 발생했습니다.");
        }
      });
    });

    wrap.querySelectorAll("[data-reject]").forEach(btn => {
      btn.addEventListener("click", async () => {
        const reason = prompt("거부 사유를 입력하세요:");
        if (!reason) return;
        try {
          await apiFetch(`/api/admin/signup-requests/${btn.dataset.reject}/reject`, {
            method: "POST", body: JSON.stringify({ reason }),
          });
          showToast("거부 처리되었습니다.");
          load(document.querySelector("[data-filter].p-btn-primary").dataset.filter);
        } catch (err) {
          showToast(err.message || "거부 처리 중 오류가 발생했습니다.");
        }
      });
    });
  }

  await load("Pending");
};
