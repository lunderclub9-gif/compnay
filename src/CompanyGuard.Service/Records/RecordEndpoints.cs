using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using CompanyGuard.Service.Blobs;
using CompanyGuard.Service.Identity;
using CompanyGuard.Service.Records;
using CompanyGuard.Service.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CompanyGuard.Service.Records;

public static class RecordEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints, RecordStore store, BlobStore blobs, IdentityStore identity, AccessTokenStore tokens, DataEncryptionKeyStore keyStore)
    {
        var group = endpoints.MapGroup("/api/v1");

        // ---------- contracts ----------
        group.MapGet("/contracts", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ContractRead)) return Forbidden();
            var list = store.ListContracts(v.Value.UserId).Select(c => ToDto(store, c)).ToList();
            return Results.Ok(list);
        });
        group.MapPost("/contracts", (HttpContext ctx, ContractCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ContractCreate)) return Forbidden();
            var now = DateTimeOffset.UtcNow;
            var c = new Contract
            {
                Id = Ids.NewString(), UserId = v.Value.UserId, Reference = req.Reference, Title = req.Title,
                Parties = req.Parties, ContactInfo = req.ContactInfo, StartDateUtc = req.StartDateUtc,
                EndDateUtc = req.EndDateUtc, Status = req.Status.HasValue ? req.Status.Value.ToString() : "draft",
                CreatedByUserId = v.Value.UserId, CreatedAtUtc = now, UpdatedAtUtc = now,
            };
            store.CreateContract(c);
            store.BumpSyncRevision("contract", c.Id);
            return Results.Ok(ToDto(store, c));
        });
        group.MapGet("/contracts/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ContractRead)) return Forbidden();
            var c = store.GetContract(id);
            if (c is null || c.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(ToDto(store, c));
        });
        group.MapPut("/contracts/{id}", (string id, HttpContext ctx, ContractUpdateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ContractUpdate)) return Forbidden();
            var existing = store.GetContract(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var c = new Contract
            {
                Id = existing.Id, UserId = existing.UserId, Reference = req.Reference, Title = req.Title,
                Parties = req.Parties, ContactInfo = req.ContactInfo, StartDateUtc = req.StartDateUtc,
                EndDateUtc = req.EndDateUtc, Status = req.Status.HasValue ? req.Status.Value.ToString() : existing.Status,
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision, OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateContract(c);
            store.BumpSyncRevision("contract", c.Id);
            return Results.Ok(ToDto(store, c));
        });
        group.MapDelete("/contracts/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ContractDelete)) return Forbidden();
            var existingContract = store.GetContract(id);
            if (existingContract is null || existingContract.UserId != v.Value.UserId) return Results.NotFound();
            store.DeleteContract(id);
            store.BumpSyncRevision("contract", id);
            return Results.NoContent();
        });

        // ---------- documents ----------
        group.MapGet("/documents", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentRead)) return Forbidden();
            var list = store.ListDocuments(v.Value.UserId).Select(d => ToDto(store, d)).ToList();
            return Results.Ok(list);
        });
        group.MapPost("/documents", (HttpContext ctx, DocumentCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentUpload)) return Forbidden();
            var now = DateTimeOffset.UtcNow;
            var d = new Document
            {
                Id = Ids.NewString(), UserId = v.Value.UserId, Title = req.Title, Description = req.Description,
                MimeType = req.MimeType, Tags = req.Tags, CreatedByUserId = v.Value.UserId, CreatedAtUtc = now, UpdatedAtUtc = now,
            };
            store.CreateDocument(d);
            store.BumpSyncRevision("document", d.Id);
            return Results.Ok(ToDto(store, d));
        });
        group.MapGet("/documents/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentRead)) return Forbidden();
            var d = store.GetDocument(id);
            if (d is null || d.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(ToDto(store, d));
        });
        group.MapPut("/documents/{id}", (string id, HttpContext ctx, DocumentUpdateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentUpload)) return Forbidden();
            var existing = store.GetDocument(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var d = new Document
            {
                Id = existing.Id, UserId = existing.UserId, Title = req.Title, Description = req.Description,
                MimeType = req.MimeType, Tags = req.Tags, CurrentVersionId = existing.CurrentVersionId,
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, ArchivedAtUtc = existing.ArchivedAtUtc, TrashedAtUtc = existing.TrashedAtUtc,
                Revision = existing.Revision, OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateDocument(d);
            store.BumpSyncRevision("document", d.Id);
            return Results.Ok(ToDto(store, d));
        });
        group.MapPost("/documents/{id}/trash", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentDelete)) return Forbidden();
            var trashDoc = store.GetDocument(id);
            if (trashDoc is null || trashDoc.UserId != v.Value.UserId) return Results.NotFound();
            store.TrashDocument(id);
            store.BumpSyncRevision("document", id);
            return Results.NoContent();
        });
        group.MapPost("/documents/{id}/restore", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentDelete)) return Forbidden();
            var doc = store.GetDocument(id);
            if (doc is null || doc.UserId != v.Value.UserId || doc.TrashedAtUtc is null) return Results.NotFound();
            store.RestoreDocument(id, v.Value.UserId);
            store.BumpSyncRevision("document", id);
            return Results.NoContent();
        });
        group.MapDelete("/documents/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentDelete)) return Forbidden();
            var deleteDoc = store.GetDocument(id);
            if (deleteDoc is null || deleteDoc.UserId != v.Value.UserId) return Results.NotFound();
            store.DeleteDocument(id);
            store.BumpSyncRevision("document", id);
            return Results.NoContent();
        });
        group.MapGet("/documents/{id}/versions", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentRead)) return Forbidden();
            var versionsDoc = store.GetDocument(id);
            if (versionsDoc is null || versionsDoc.UserId != v.Value.UserId) return Results.NotFound();
            var versions = store.ListVersions(id).Select(ToDto).ToList();
            return Results.Ok(versions);
        });
        // Upload a new version (multipart field "file").
        group.MapPost("/documents/{id}/versions", async (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentUpload)) return Forbidden();
            var doc = store.GetDocument(id);
            if (doc is null || doc.UserId != v.Value.UserId) return Results.NotFound();
            if (!ctx.Request.HasFormContentType) return Results.BadRequest(new ApiError(ErrorCodes.Validation, "Formulaire multipart requis."));
            var form = await ctx.Request.ReadFormAsync();
            var file = form.Files.GetFile("file");
            if (file is null) return Results.BadRequest(new ApiError(ErrorCodes.Validation, "Fichier manquant."));
            if (file.Length > 200L * 1024 * 1024) return Results.BadRequest(new ApiError(ErrorCodes.Validation, "Fichier trop volumineux (max 200 Mo)."));
            if (!DocumentValidation.AllowedMimeTypes.Contains(file.ContentType ?? string.Empty)) return Results.BadRequest(new ApiError(ErrorCodes.Validation, "Type de fichier non autorisé."));
            using (var validationStream = file.OpenReadStream())
            {
                if (!DocumentValidation.IsAllowed(file.ContentType, validationStream, out _))
                {
                    return Results.BadRequest(new ApiError(ErrorCodes.Validation, "Le contenu du fichier ne correspond pas au type déclaré."));
                }
            }

            var blobId = Guid.NewGuid();
            int keyVersion = 1;
            string sha256 = "";
            long size = 0;
            await using (var input = file.OpenReadStream())
            {
                var result = await blobs.WriteAsync(input, blobId, keyVersion, ctx.RequestAborted);
                sha256 = result.Sha256Hex;
                size = result.SizeBytes;
            }
            var versionNumber = store.NextVersionNumber(id);
            var version = new DocumentVersion
            {
                Id = Ids.NewString(), DocumentId = id, VersionNumber = versionNumber,
                BlobId = blobId.ToString(), KeyVersion = keyVersion, SizeBytes = size, Sha256 = sha256,
                MimeType = file.ContentType, CreatedByUserId = v.Value.UserId, CreatedAtUtc = DateTimeOffset.UtcNow,
            };
            store.CreateVersion(version);
            // Update document current version.
            var now = DateTimeOffset.UtcNow;
            var updated = new Document
            {
                Id = doc.Id, UserId = doc.UserId, Title = doc.Title, Description = doc.Description,
                MimeType = file.ContentType, Tags = doc.Tags, CurrentVersionId = version.Id,
                CreatedByUserId = doc.CreatedByUserId, CreatedAtUtc = doc.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = doc.DeletedAtUtc, ArchivedAtUtc = doc.ArchivedAtUtc, TrashedAtUtc = doc.TrashedAtUtc,
                Revision = doc.Revision, OriginDeviceId = doc.OriginDeviceId, ChangeSeq = doc.ChangeSeq,
            };
            store.UpdateDocument(updated);
            store.BumpSyncRevision("document", id);
            return Results.Ok(ToDto(version));
        });
        // Download blob of a document (latest version or ?id=versionId).
        group.MapGet("/documents/{id}/blob", async (string id, HttpContext ctx, string? versionId) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentRead)) return Forbidden();
            var doc = store.GetDocument(id);
            if (doc is null || doc.UserId != v.Value.UserId) return Results.NotFound();
            DocumentVersion? ver = null;
            if (!string.IsNullOrWhiteSpace(versionId))
            {
                ver = store.ListVersions(id).FirstOrDefault(x => x.Id == versionId);
            }
            else if (doc.CurrentVersionId is not null)
            {
                ver = store.ListVersions(id).FirstOrDefault(x => x.Id == doc.CurrentVersionId);
            }
            if (ver is null) return Results.NotFound();
            if (!Guid.TryParse(ver.BlobId, out var blobGuid)) return Results.NotFound();
            ctx.Response.ContentType = ver.MimeType ?? "application/octet-stream";
            await blobs.ReadAsync(blobGuid, ver.KeyVersion, ctx.Response.Body, ctx.RequestAborted);
            return Results.Empty;
        });

        // ---------- tasks ----------
        group.MapGet("/tasks", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.TaskRead)) return Forbidden();
            var list = store.ListTasks(v.Value.UserId).Select(t => ToDto(store, t)).ToList();
            return Results.Ok(list);
        });
        group.MapPost("/tasks", (HttpContext ctx, TaskCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.TaskCreate)) return Forbidden();
            var now = DateTimeOffset.UtcNow;
            var t = new TaskItem
            {
                Id = Ids.NewString(), UserId = v.Value.UserId, Title = req.Title, Description = req.Description,
                AssigneeUserId = req.AssigneeUserId, DueAtUtc = req.DueAtUtc, Priority = (ReminderPriority)req.Priority,
                Status = "todo", CreatedByUserId = v.Value.UserId, CreatedAtUtc = now, UpdatedAtUtc = now,
            };
            store.CreateTask(t);
            store.BumpSyncRevision("task", t.Id);
            return Results.Ok(ToDto(store, t));
        });
        group.MapGet("/tasks/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.TaskRead)) return Forbidden();
            var t = store.GetTask(id);
            if (t is null || t.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(ToDto(store, t));
        });
        group.MapPut("/tasks/{id}", (string id, HttpContext ctx, TaskUpdateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.TaskUpdate)) return Forbidden();
            var existing = store.GetTask(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var t = new TaskItem
            {
                Id = existing.Id, UserId = existing.UserId, Title = req.Title, Description = req.Description,
                AssigneeUserId = req.AssigneeUserId, DueAtUtc = req.DueAtUtc, Priority = (ReminderPriority)req.Priority,
                Status = req.Status, CompletedAtUtc = existing.CompletedAtUtc, CompletedByUserId = existing.CompletedByUserId,
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision, OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateTask(t);
            store.BumpSyncRevision("task", t.Id);
            return Results.Ok(ToDto(store, t));
        });
        group.MapDelete("/tasks/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.TaskDelete)) return Forbidden();
            var deleteTask = store.GetTask(id);
            if (deleteTask is null || deleteTask.UserId != v.Value.UserId) return Results.NotFound();
            store.DeleteTask(id);
            store.BumpSyncRevision("task", id);
            return Results.NoContent();
        });
        group.MapPost("/tasks/{id}/complete", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.TaskUpdate)) return Forbidden();
            var existing = store.GetTask(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var t = new TaskItem
            {
                Id = existing.Id, UserId = existing.UserId, Title = existing.Title, Description = existing.Description,
                AssigneeUserId = existing.AssigneeUserId, DueAtUtc = existing.DueAtUtc, Priority = existing.Priority,
                Status = "done", CompletedAtUtc = now, CompletedByUserId = v.Value.UserId,
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision, OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateTask(t);
            store.BumpSyncRevision("task", t.Id);
            return Results.Ok(ToDto(store, t));
        });

        group.MapPost("/contracts/{id}/renew", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.ContractUpdate)) return Forbidden();
            var existing = store.GetContract(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var renewed = new Contract
            {
                Id = existing.Id, UserId = existing.UserId, Reference = existing.Reference, Title = existing.Title,
                Parties = existing.Parties, ContactInfo = existing.ContactInfo,
                StartDateUtc = existing.StartDateUtc ?? now,
                EndDateUtc = (existing.EndDateUtc ?? now).AddYears(1),
                Status = "active",
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision,
                OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateContract(renewed);
            store.BumpSyncRevision("contract", id);
            return Results.Ok(ToDto(store, renewed));
        });

        // ---------- assets ----------
        group.MapGet("/assets", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.AssetRead)) return Forbidden();
            var list = store.ListAssets(v.Value.UserId).Select(a => ToDto(store, a)).ToList();
            return Results.Ok(list);
        });
        group.MapPost("/assets", (HttpContext ctx, AssetCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();
            var now = DateTimeOffset.UtcNow;
            var a = new Asset
            {
                Id = Ids.NewString(), UserId = v.Value.UserId, Name = req.Name, Description = req.Description,
                AssetType = req.AssetType, Identifier = req.Identifier, PurchaseDateUtc = req.PurchaseDateUtc,
                RegistrationInfo = req.RegistrationInfo, ResponsibleUserId = req.ResponsibleUserId, Status = "active",
                CreatedByUserId = v.Value.UserId, CreatedAtUtc = now, UpdatedAtUtc = now,
            };
            store.CreateAsset(a);
            store.BumpSyncRevision("asset", a.Id);
            return Results.Ok(ToDto(store, a));
        });
        group.MapGet("/assets/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.AssetRead)) return Forbidden();
            var a = store.GetAsset(id);
            if (a is null || a.UserId != v.Value.UserId) return Results.NotFound();
            return Results.Ok(ToDto(store, a));
        });
        group.MapPut("/assets/{id}", (string id, HttpContext ctx, AssetUpdateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();
            var existing = store.GetAsset(id);
            if (existing is null || existing.UserId != v.Value.UserId) return Results.NotFound();
            var now = DateTimeOffset.UtcNow;
            var a = new Asset
            {
                Id = existing.Id, UserId = existing.UserId, Name = req.Name, Description = req.Description,
                AssetType = req.AssetType, Identifier = req.Identifier, PurchaseDateUtc = req.PurchaseDateUtc,
                RegistrationInfo = req.RegistrationInfo, ResponsibleUserId = req.ResponsibleUserId, Status = req.Status,
                CreatedByUserId = existing.CreatedByUserId, CreatedAtUtc = existing.CreatedAtUtc, UpdatedAtUtc = now,
                DeletedAtUtc = existing.DeletedAtUtc, Revision = existing.Revision, OriginDeviceId = existing.OriginDeviceId, ChangeSeq = existing.ChangeSeq,
            };
            store.UpdateAsset(a);
            store.BumpSyncRevision("asset", a.Id);
            return Results.Ok(ToDto(store, a));
        });
        group.MapDelete("/assets/{id}", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();
            var deleteAsset = store.GetAsset(id);
            if (deleteAsset is null || deleteAsset.UserId != v.Value.UserId) return Results.NotFound();
            store.DeleteAsset(id);
            store.BumpSyncRevision("asset", id);
            return Results.NoContent();
        });
        group.MapPost("/assets/{id}/maintenance", (string id, HttpContext ctx, MaintenanceCreateRequest req) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.AssetManage)) return Forbidden();
            var assetForMaintenance = store.GetAsset(id);
            if (assetForMaintenance is null || assetForMaintenance.UserId != v.Value.UserId) return Results.NotFound();
            var m = new MaintenanceRecord
            {
                Id = Ids.NewString(), AssetId = id, PerformedAtUtc = req.PerformedAtUtc,
                Description = req.Description, PerformedByUserId = req.PerformedByUserId ?? v.Value.UserId,
                NextDueUtc = req.NextDueUtc, CreatedAtUtc = DateTimeOffset.UtcNow,
            };
            store.AddMaintenance(m);
            return Results.Ok(m);
        });
        group.MapGet("/assets/{id}/maintenance", (string id, HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.AssetRead)) return Forbidden();
            var assetForMaintenanceList = store.GetAsset(id);
            if (assetForMaintenanceList is null || assetForMaintenanceList.UserId != v.Value.UserId) return Results.NotFound();
            var list = store.ListMaintenance(id).ToList();
            return Results.Ok(list);
        });

        group.MapGet("/documents/trash", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentRead)) return Forbidden();
            var list = store.ListTrashedDocuments(v.Value.UserId).Select(d => ToDto(store, d)).ToList();
            return Results.Ok(list);
        });
        group.MapPost("/documents/purge", (HttpContext ctx) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            if (!v.Value.Perms.Contains(Permissions.DocumentDelete)) return Forbidden();
            store.PurgeTrashedDocuments(TimeSpan.FromDays(30));
            return Results.NoContent();
        });

        // ---------- search ----------
        group.MapGet("/search", (HttpContext ctx, string q) =>
        {
            var v = Auth(ctx, tokens, identity); if (v is null) return Unauth();
            // simple search across contracts/documents/tasks/assets
            var contracts = store.ListContracts(v.Value.UserId).Where(c => c.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Reference.Contains(q, StringComparison.OrdinalIgnoreCase)).Select(c => ToDto(store, c));
            var docs = store.ListDocuments(v.Value.UserId).Where(d => d.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).Select(d => ToDto(store, d));
            var tasks = store.ListTasks(v.Value.UserId).Where(t => t.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).Select(t => ToDto(store, t));
            var assets = store.ListAssets(v.Value.UserId).Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).Select(a => ToDto(store, a));
            return Results.Ok(new { contracts, documents = docs, tasks, assets });
        });
    }

    // ---------- helpers ----------
    private static (string UserId, List<string> Perms)? Auth(HttpContext ctx, AccessTokenStore tokens, IdentityStore identity)
    {
        var auth = ctx.Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth["Bearer ".Length..] : null;
        var validated = tokens.Validate(token ?? string.Empty);
        if (validated is null) return null;
        var user = identity.FindUserById(validated.Value.UserId);
        if (user is null) return null;
        var perms = identity.PermissionsForRole(user.RoleId).ToList();
        return (validated.Value.UserId, perms);
    }

    private static IResult Unauth() => Results.Json(new ApiError(ErrorCodes.Unauthenticated, "Non authentifié."), statusCode: 401);
    private static IResult Forbidden() => Results.Json(new ApiError(ErrorCodes.Forbidden, "Permission refusée."), statusCode: 403);

    private static ContractDto ToDto(RecordStore store, Contract c) => new(c.Id, c.UserId, c.Reference, c.Title, c.Parties, c.ContactInfo, c.StartDateUtc, c.EndDateUtc, c.Status, c.CreatedAtUtc, c.UpdatedAtUtc, store.SyncRevision("contract", c.Id));
    private static DocumentDto ToDto(RecordStore store, Document d) => new(d.Id, d.UserId, d.Title, d.Description, d.MimeType, d.Tags, d.CurrentVersionId, d.CreatedAtUtc, d.UpdatedAtUtc, d.ArchivedAtUtc.HasValue, d.TrashedAtUtc.HasValue, store.SyncRevision("document", d.Id));
    private static DocumentVersionDto ToDto(DocumentVersion v) => new(v.Id, v.DocumentId, v.VersionNumber, v.BlobId, v.KeyVersion, v.SizeBytes, v.Sha256, v.MimeType, v.CreatedAtUtc);
    private static TaskDto ToDto(RecordStore store, TaskItem t) => new(t.Id, t.UserId, t.Title, t.Description, t.AssigneeUserId, t.DueAtUtc, (int)t.Priority, t.Status, t.CompletedAtUtc, t.CreatedAtUtc, t.UpdatedAtUtc, store.SyncRevision("task", t.Id));
    private static AssetDto ToDto(RecordStore store, Asset a) => new(a.Id, a.UserId, a.Name, a.Description, a.AssetType, a.Identifier, a.PurchaseDateUtc, a.RegistrationInfo, a.ResponsibleUserId, a.Status, a.CreatedAtUtc, a.UpdatedAtUtc, store.SyncRevision("asset", a.Id));
}