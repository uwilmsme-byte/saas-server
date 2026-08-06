window.Views = window.Views || {};

Views.deviceDetail = async function (container, params) {
  const { tenantId, deviceId } = params;
  const [device, heartbeats] = await Promise.all([
    apiFetch(`/api/admin/devices/${deviceId}`),
    apiFetch(`/api/admin/devices/${deviceId}/heartbeats` + qs({ limit: 30 })),
  ]);

  container.innerHTML = `
    <div class="p-crumb"><a href="#/tenants">가입병원</a> / <a href="#/tenants/${tenantId}">병원 상세</a> / ${esc(device.displayName)}</div>
    <div class="p-card">
      <div class="p-card-title">
        ${esc(device.displayName)} ${statusPill(device.enrollmentStatus)}
        ${device.enrollmentStatus !== "Revoked" ? `<button class="p-btn p-btn-sm p-btn-danger" id="revokeBtn">회수(Revoke)</button>` : ""}
      </div>
      <div class="p-card-body">
        <div class="p-form-row"><b>유형</b>&nbsp;${esc(device.deviceType)}</div>
        <div class="p-form-row"><b>호스트명</b>&nbsp;${esc(device.hostname || "-")}</div>
        <div class="p-form-row"><b>Agent 버전</b>&nbsp;${esc(device.agentVersion || "-")}</div>
        <div class="p-form-row"><b>앱 버전</b>&nbsp;${esc(device.currentAppVersion || "-")}</div>
        <div class="p-form-row"><b>등록일</b>&nbsp;${fmtDate(device.registeredAtUtc)}</div>
        <div class="p-form-row"><b>마지막 접속</b>&nbsp;${device.lastSeenAtUtc ? `${fmtDate(device.lastSeenAtUtc)} (${fmtRelative(device.lastSeenAtUtc)})` : "접속 이력 없음"}</div>
        ${device.latestErrorCodes && device.latestErrorCodes.length ? `<div class="p-form-row"><b>최근 오류 코드</b>&nbsp;${device.latestErrorCodes.map(esc).join(", ")}</div>` : ""}
      </div>
    </div>

    <div class="p-card">
      <div class="p-card-title">최근 heartbeat (${heartbeats.length}건)</div>
      <table class="p-table">
        <thead><tr><th>시각</th><th>헬스</th><th>HUBONE</th><th>PBX</th><th>DB</th><th>디스크 여유</th><th>메모리 여유</th><th>업타임</th></tr></thead>
        <tbody>
          ${heartbeats.map(h => `
            <tr>
              <td>${fmtDate(h.recordedAtUtc)}</td>
              <td>${statusPill(h.healthStatus)}</td>
              <td>${esc(h.huboneServiceStatus || "-")}</td>
              <td>${esc(h.pbxServiceStatus || "-")}</td>
              <td>${esc(h.databaseServiceStatus || "-")}</td>
              <td>${fmtBytes(h.diskFreeBytes)}</td>
              <td>${fmtBytes(h.memoryAvailableBytes)}</td>
              <td>${h.uptimeSeconds ? Math.floor(h.uptimeSeconds / 3600) + "h" : "-"}</td>
            </tr>`).join("") || '<tr><td colspan="8" class="p-empty">heartbeat 기록이 없습니다.</td></tr>'}
        </tbody>
      </table>
    </div>
  `;

  const revokeBtn = document.getElementById("revokeBtn");
  if (revokeBtn) {
    revokeBtn.addEventListener("click", async () => {
      if (!confirm(`${device.displayName}을(를) 회수하시겠습니까? 이 서버는 더 이상 인증되지 않습니다.`)) return;
      await apiFetch(`/api/admin/devices/${deviceId}/revoke`, { method: "POST" });
      showToast("회수되었습니다.");
      location.reload();
    });
  }
};
