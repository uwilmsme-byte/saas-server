using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Support;

/// <summary>
/// HUBONE 앱(로컬 UI)이 두드리는 loopback 전용 승인 API. LocalUsageEndpoints와 같은 이유로
/// 127.0.0.1에만 바인딩된다. 승인 UI는 이 고정 DTO만 그린다 — 중앙이 보낸 임의 HTML을 렌더링하지 않는다.
/// </summary>
public static class LocalSupportEndpoints
{
    public static void MapLocalSupportEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/local/support");

        group.MapGet("/pending-requests", async (SupportRequestStore store, CancellationToken ct) =>
        {
            var diagnostics = await store.GetPendingDiagnosticRequestsAsync(ct);
            var actions = await store.GetPendingRemoteActionsAsync(ct);
            return Results.Ok(new
            {
                diagnosticRequests = diagnostics,
                remoteActions = actions,
                serverTimeUtc = DateTime.UtcNow,
            });
        });

        group.MapPost("/diagnostic-requests/{requestId:guid}/approve", async (
            Guid requestId, [FromBody] LocalSupportDecisionRequest body,
            SupportRequestStore store, DeviceCredentialStore credentialStore, ControlPlaneApiClient apiClient,
            DiagnosticCollector collector, ILogger<Program> logger, CancellationToken ct) =>
        {
            var local = await store.GetDiagnosticRequestAsync(requestId, ct);
            if (local is null)
            {
                return Results.NotFound();
            }
            var credential = credentialStore.Load();
            if (credential is null)
            {
                return Results.Problem("Device is not enrolled.", statusCode: 409);
            }

            await apiClient.UpdateDiagnosticStatusAsync(credential.DeviceId, credential.Credential, requestId,
                new DiagnosticRequestStatusUpdateRequest { Status = "Approved", DecidedBy = body.DecidedBy }, ct);
            await store.MarkDiagnosticLocalStatusAsync(requestId, "Approved", ct);

            // 승인 즉시 수집·업로드를 시작한다 — 이 순서 자체가 4단계의 핵심 안전장치다(승인 전에는 이 코드에 도달할 방법이 없다).
            DiagnosticCollectionResult? result = null;
            try
            {
                result = await collector.CollectAsync(local.ProfileCode, ct);

                var uploadUrlResponse = await apiClient.CreateDiagnosticUploadUrlAsync(credential.DeviceId, credential.Credential, requestId,
                    new DiagnosticUploadUrlRequest { ExpectedSizeBytes = result.SizeBytes }, ct);

                await using (var zipStream = File.OpenRead(result.ZipPath))
                {
                    await apiClient.UploadDiagnosticBundleAsync(uploadUrlResponse.UploadUrl, zipStream, ct);
                }

                var redactionSummaryJson = System.Text.Json.JsonSerializer.Serialize(result.Manifest.RedactionSummary);
                var bundleManifestJson = System.Text.Json.JsonSerializer.Serialize(result.Manifest);

                var complete = await apiClient.CompleteDiagnosticAsync(credential.DeviceId, credential.Credential, requestId, new DiagnosticCompleteRequest
                {
                    Outcome = "Succeeded",
                    StorageObjectKey = uploadUrlResponse.StorageObjectKey,
                    Sha256 = result.Sha256,
                    SizeBytes = result.SizeBytes,
                    RedactionPolicyVersion = result.Manifest.RedactionPolicyVersion,
                    RedactionSummaryJson = redactionSummaryJson,
                    BundleManifestJson = bundleManifestJson,
                }, ct);

                await store.MarkDiagnosticLocalStatusAsync(requestId, complete.Status, ct);
                return Results.Ok(complete);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Diagnostic collection/upload failed for request {RequestId}.", requestId);
                try
                {
                    await apiClient.CompleteDiagnosticAsync(credential.DeviceId, credential.Credential, requestId, new DiagnosticCompleteRequest
                    {
                        Outcome = "Failed",
                        FailureCode = "COLLECTION_OR_UPLOAD_FAILED",
                    }, ct);
                }
                catch (Exception reportEx)
                {
                    logger.LogWarning(reportEx, "Failed to report diagnostic failure for request {RequestId} to central.", requestId);
                }
                await store.MarkDiagnosticLocalStatusAsync(requestId, "Failed", ct);
                return Results.Problem("Diagnostic collection/upload failed.", statusCode: 502);
            }
            finally
            {
                // 성공/실패와 무관하게 로컬 임시 파일은 항상 지운다 — 원문/redaction 결과가 디스크에 남지 않는다.
                if (result is not null)
                {
                    collector.CleanupTemp(result);
                }
            }
        });

        group.MapPost("/diagnostic-requests/{requestId:guid}/reject", async (
            Guid requestId, [FromBody] LocalSupportDecisionRequest body,
            SupportRequestStore store, DeviceCredentialStore credentialStore, ControlPlaneApiClient apiClient, CancellationToken ct) =>
        {
            var local = await store.GetDiagnosticRequestAsync(requestId, ct);
            if (local is null)
            {
                return Results.NotFound();
            }
            var credential = credentialStore.Load();
            if (credential is null)
            {
                return Results.Problem("Device is not enrolled.", statusCode: 409);
            }

            await apiClient.UpdateDiagnosticStatusAsync(credential.DeviceId, credential.Credential, requestId,
                new DiagnosticRequestStatusUpdateRequest { Status = "Rejected", DecidedBy = body.DecidedBy, RejectionReason = body.RejectionReason }, ct);
            await store.MarkDiagnosticLocalStatusAsync(requestId, "Rejected", ct);
            return Results.NoContent();
        });

        group.MapPost("/remote-actions/{actionId:guid}/approve", async (
            Guid actionId, [FromBody] LocalSupportDecisionRequest body,
            SupportRequestStore store, DeviceCredentialStore credentialStore, ControlPlaneApiClient apiClient,
            RemoteActionExecutor executor, ILogger<Program> logger, CancellationToken ct) =>
        {
            var local = await store.GetRemoteActionAsync(actionId, ct);
            if (local is null)
            {
                return Results.NotFound();
            }
            var credential = credentialStore.Load();
            if (credential is null)
            {
                return Results.Problem("Device is not enrolled.", statusCode: 409);
            }

            await apiClient.UpdateRemoteActionStatusAsync(credential.DeviceId, credential.Credential, actionId,
                new RemoteActionStatusUpdateRequest { Status = "Approved", DecidedBy = body.DecidedBy }, ct);
            await apiClient.UpdateRemoteActionStatusAsync(credential.DeviceId, credential.Credential, actionId,
                new RemoteActionStatusUpdateRequest { Status = "Executing" }, ct);
            await store.MarkRemoteActionLocalStatusAsync(actionId, "Executing", ct);

            var execResult = await executor.ExecuteAsync(local.ActionCode, local.ParametersJson, ct);

            var complete = await apiClient.CompleteRemoteActionAsync(credential.DeviceId, credential.Credential, actionId, new RemoteActionCompleteRequest
            {
                Outcome = execResult.Succeeded ? "Succeeded" : "Failed",
                ResultJson = execResult.ResultJson,
                FailureCode = execResult.FailureCode,
            }, ct);

            await store.MarkRemoteActionLocalStatusAsync(actionId, complete.Status, ct);
            if (!execResult.Succeeded)
            {
                logger.LogWarning("Remote action {ActionId} ({ActionCode}) failed: {FailureCode}", actionId, local.ActionCode, execResult.FailureCode);
            }
            return Results.Ok(complete);
        });

        group.MapPost("/remote-actions/{actionId:guid}/reject", async (
            Guid actionId, [FromBody] LocalSupportDecisionRequest body,
            SupportRequestStore store, DeviceCredentialStore credentialStore, ControlPlaneApiClient apiClient, CancellationToken ct) =>
        {
            var local = await store.GetRemoteActionAsync(actionId, ct);
            if (local is null)
            {
                return Results.NotFound();
            }
            var credential = credentialStore.Load();
            if (credential is null)
            {
                return Results.Problem("Device is not enrolled.", statusCode: 409);
            }

            await apiClient.UpdateRemoteActionStatusAsync(credential.DeviceId, credential.Credential, actionId,
                new RemoteActionStatusUpdateRequest { Status = "Rejected", DecidedBy = body.DecidedBy, RejectionReason = body.RejectionReason }, ct);
            await store.MarkRemoteActionLocalStatusAsync(actionId, "Rejected", ct);
            return Results.NoContent();
        });
    }
}
