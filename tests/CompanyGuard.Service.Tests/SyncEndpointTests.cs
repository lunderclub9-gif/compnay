using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using CompanyGuard.Contracts;
using CompanyGuard.Service.Configuration;
using CompanyGuard.Service.Hosting;
using CompanyGuard.Service.Security;
using CompanyGuard.Service.Setup;
using CompanyGuard.TestSupport;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CompanyGuard.Service.Tests;

public sealed class SyncEndpointTests
{
    private const string Password = "correct-horse-battery-staple";

    [Fact]
    public async Task PushIdempotencyReturnsSameSeqOnDuplicate()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var token = fixture.TokenStore.Read().Token;

        using (var req = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.Prefix + "/admin"))
        { Content = JsonContent.Create(new AdminAccountCreateRequest("admin", "Administrateur", Password)) })
        {
            req.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var resp = await fixture.Client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
        }
        using var loginResp = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Auth.Login), new LoginRequest("admin", Password));
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();

        var op = new SyncPushOperation("task", "t1", "create", "{\"title\":\"x\"}", 0, "idem-1");
        using var push1 = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var r1 = await fixture.Client.SendAsync(push1);
        r1.EnsureSuccessStatusCode();
        var res1 = await r1.Content.ReadFromJsonAsync<SyncPushResponse>();
        var seq1 = res1!.Results[0].ChangeSeq;

        // Duplicate with same idempotency key.
        var op2 = new SyncPushOperation("task", "t1", "create", "{\"title\":\"x\"}", 0, "idem-1");
        using var push2 = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op2 })) };
        push2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var r2 = await fixture.Client.SendAsync(push2);
        r2.EnsureSuccessStatusCode();
        var res2 = await r2.Content.ReadFromJsonAsync<SyncPushResponse>();
        Assert.Equal(seq1, res2!.Results[0].ChangeSeq);
        Assert.True(res2.Results[0].Accepted);
    }

    [Fact]
    public async Task PullReturnsPushedChanges()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var token = fixture.TokenStore.Read().Token;

        using (var req = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.Prefix + "/admin"))
        { Content = JsonContent.Create(new AdminAccountCreateRequest("admin", "Administrateur", Password)) })
        {
            req.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var resp = await fixture.Client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
        }
        using var loginResp = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Auth.Login), new LoginRequest("admin", Password));
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();

        var op = new SyncPushOperation("task", "t2", "create", "{\"title\":\"y\"}", 0, "idem-2");
        using var push = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        using var pr = await fixture.Client.SendAsync(push);
        pr.EnsureSuccessStatusCode();

        using var pullReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull) + "?since=0");
        pullReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var pullResp = await fixture.Client.SendAsync(pullReq);
        pullResp.EnsureSuccessStatusCode();
        var pull = await pullResp.Content.ReadFromJsonAsync<SyncPullResponse>();
        Assert.NotNull(pull);
        Assert.True(pull!.Changes.Count >= 1);
    }

    [Fact]
    public async Task PushWithStaleBaseRevisionReturnsConflict()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);

        var create = new SyncPushOperation("task", "t3", "create", "{\"title\":\"z\"}", 0, "idem-create");
        using var pushCreate = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { create })) };
        pushCreate.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var created = await fixture.Client.SendAsync(pushCreate);
        created.EnsureSuccessStatusCode();
        var createdBody = await created.Content.ReadFromJsonAsync<SyncPushResponse>();
        Assert.True(createdBody!.Results[0].Accepted);
        Assert.Equal(1, createdBody.Results[0].Revision);

        // Stale base revision must be refused and must return the server state.
        var stale = new SyncPushOperation("task", "t3", "update", "{\"title\":\"other\"}", 0, "idem-stale");
        using var pushStale = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { stale })) };
        pushStale.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var staleResp = await fixture.Client.SendAsync(pushStale);
        staleResp.EnsureSuccessStatusCode();
        var staleBody = await staleResp.Content.ReadFromJsonAsync<SyncPushResponse>();
        var result = staleBody!.Results[0];
        Assert.False(result.Accepted);
        Assert.Equal(1, result.Revision);
        Assert.False(string.IsNullOrWhiteSpace(result.ConflictPayloadJson));
        Assert.Equal("Conflit de révision.", result.Error);
    }

    [Fact]
    public async Task RevokedDeviceCannotSync()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        Assert.False(string.IsNullOrWhiteSpace(login.DeviceId));

        using (var revoke = new HttpRequestMessage(HttpMethod.Delete, fixture.Url(ApiRoutes.Devices.Revoke(login.DeviceId))))
        {
            revoke.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            revoke.Content = JsonContent.Create(new DeviceRevokeRequest("test"));
            using var revokeResp = await fixture.Client.SendAsync(revoke);
            revokeResp.EnsureSuccessStatusCode();
        }

        using var pull = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull) + "?since=0&deviceId=" + Uri.EscapeDataString(login.DeviceId));
        pull.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var pullResp = await fixture.Client.SendAsync(pull);
        // Revocation also revokes the device's access token, so the server answers 401 before
        // it reaches the device check. Both statuses mean the device can no longer sync.
        Assert.True(
            pullResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403, got {(int)pullResp.StatusCode}.");
    }

    [Fact]
    public async Task PushRejectsUnsupportedEntityType()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);

        var op = new SyncPushOperation("payroll", "x1", "create", "{}", 0, "idem-unsupported");
        using var push = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var resp = await fixture.Client.SendAsync(push);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<SyncPushResponse>();
        Assert.False(body!.Results[0].Accepted);
        Assert.False(string.IsNullOrWhiteSpace(body.Results[0].Error));
    }

    [Fact]
    public async Task PushedReminderIsWrittenToTheBusinessTable()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);

        const string reminderId = "0193f0a0-0000-7000-8000-000000000001";
        var payload = "{\"title\":\"Rappel hors ligne\",\"dueAtUtc\":\"2026-12-20T09:00:00+01:00\",\"priority\":0,\"completed\":false}";
        var op = new SyncPushOperation("reminder", reminderId, "create", payload, 0, "idem-reminder");
        using var push = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var pushResp = await fixture.Client.SendAsync(push);
        pushResp.EnsureSuccessStatusCode();
        var pushed = await pushResp.Content.ReadFromJsonAsync<SyncPushResponse>();
        Assert.True(pushed!.Results[0].Accepted);

        using var listReq = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Reminders.List));
        listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var listResp = await fixture.Client.SendAsync(listReq);
        listResp.EnsureSuccessStatusCode();
        var reminders = await listResp.Content.ReadFromJsonAsync<List<ReminderDto>>();
        Assert.Contains(reminders!, reminder => reminder.Id == reminderId && reminder.Title == "Rappel hors ligne");
    }

    [Fact]
    public async Task InvalidReminderPayloadIsRejectedWithoutChange()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);

        var op = new SyncPushOperation("reminder", "bad-1", "create", "{\"dueAtUtc\":\"2026-12-20T09:00:00Z\"}", 0, "idem-bad");
        using var push = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var pushResp = await fixture.Client.SendAsync(push);
        pushResp.EnsureSuccessStatusCode();
        var body = await pushResp.Content.ReadFromJsonAsync<SyncPushResponse>();
        Assert.False(body!.Results[0].Accepted);
        Assert.Equal("Charge utile du rappel invalide.", body.Results[0].Error);
    }

    [Fact]
    public async Task DirectReminderWriteExposesRevisionForOfflineUpdate()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);

        var due = DateTimeOffset.Parse("2026-12-21T09:00:00+01:00", System.Globalization.CultureInfo.InvariantCulture);
        using var createReq = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Reminders.Create))
        { Content = JsonContent.Create(new ReminderCreateRequest("Rappel direct", null, null, 0, due, null, null)) };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var createResp = await fixture.Client.SendAsync(createReq);
        var createBody = await createResp.Content.ReadAsStringAsync();
        Assert.True(createResp.IsSuccessStatusCode, $"{(int)createResp.StatusCode}: {createBody}");
        var created = System.Text.Json.JsonSerializer.Deserialize<ReminderDto>(createBody, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.NotNull(created);
        Assert.Equal(1, created!.Revision);

        // A direct update must succeed (regression: $id was bound twice, so every update was 500).
        using var updateReq = new HttpRequestMessage(HttpMethod.Put, fixture.Url(ApiRoutes.Reminders.Update(created.Id)))
        { Content = JsonContent.Create(new ReminderUpdateRequest("Rappel direct modifié", null, null, 0, due.AddHours(1), null, null)) };
        updateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var updateResp = await fixture.Client.SendAsync(updateReq);
        var updateBody = await updateResp.Content.ReadAsStringAsync();
        Assert.True(updateResp.IsSuccessStatusCode, $"{(int)updateResp.StatusCode}: {updateBody}");
        var updated = System.Text.Json.JsonSerializer.Deserialize<ReminderDto>(updateBody, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Equal("Rappel direct modifié", updated!.Title);
        Assert.Equal(2, updated.Revision);

        // An offline update queued with the revision the user saw must be accepted once.
        var payload = "{\"title\":\"Rappel modifié hors ligne\",\"dueAtUtc\":\"2026-12-21T10:00:00+01:00\",\"priority\":0,\"completed\":false}";
        var op = new SyncPushOperation("reminder", created.Id, "update", payload, updated.Revision, "idem-direct-update");
        using var push = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { op })) };
        push.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var pushResp = await fixture.Client.SendAsync(push);
        pushResp.EnsureSuccessStatusCode();
        var pushed = await pushResp.Content.ReadFromJsonAsync<SyncPushResponse>();
        Assert.True(pushed!.Results[0].Accepted);
        Assert.Equal(3, pushed.Results[0].Revision);
    }

    [Fact]
    public async Task PushContractRoundTripsWithCreateUpdateConflictAndDelete()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000c1";

        var create = await PushAsync(fixture, login, new SyncPushOperation("contract", id, "create",
            "{\"reference\":\"C-1\",\"title\":\"Contrat initial\",\"status\":\"draft\"}", 0, "c-create"));
        Assert.True(create.Accepted);
        Assert.Equal(1, create.Revision);

        var update = await PushAsync(fixture, login, new SyncPushOperation("contract", id, "update",
            "{\"reference\":\"C-1\",\"title\":\"Contrat modifié\",\"status\":\"active\"}", 1, "c-update"));
        Assert.True(update.Accepted);
        Assert.Equal(2, update.Revision);

        var stale = await PushAsync(fixture, login, new SyncPushOperation("contract", id, "update",
            "{\"reference\":\"C-1\",\"title\":\"Écrasement\",\"status\":\"active\"}", 1, "c-stale"));
        Assert.False(stale.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(stale.ConflictPayloadJson));

        var contracts = await GetAsync<List<ContractDto>>(fixture, login, ApiRoutes.Contracts.List);
        Assert.Contains(contracts, c => c.Id == id && c.Title == "Contrat modifié");

        var deleted = await PushAsync(fixture, login, new SyncPushOperation("contract", id, "delete", null, 2, "c-delete"));
        Assert.True(deleted.Accepted);
        var afterDelete = await GetAsync<List<ContractDto>>(fixture, login, ApiRoutes.Contracts.List);
        Assert.DoesNotContain(afterDelete, c => c.Id == id);
    }

    [Fact]
    public async Task PushTaskRoundTripsWithCreateUpdateAndDelete()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000a1";

        var create = await PushAsync(fixture, login, new SyncPushOperation("task", id, "create",
            "{\"title\":\"Tâche hors ligne\",\"priority\":1,\"status\":\"todo\"}", 0, "t-create"));
        Assert.True(create.Accepted);
        var update = await PushAsync(fixture, login, new SyncPushOperation("task", id, "update",
            "{\"title\":\"Tâche modifiée\",\"priority\":2,\"status\":\"doing\"}", 1, "t-update"));
        Assert.True(update.Accepted);
        Assert.Equal(2, update.Revision);

        var tasks = await GetAsync<List<TaskDto>>(fixture, login, ApiRoutes.Tasks.List);
        Assert.Contains(tasks, t => t.Id == id && t.Title == "Tâche modifiée" && t.Status == "doing");

        var deleted = await PushAsync(fixture, login, new SyncPushOperation("task", id, "delete", null, 2, "t-delete"));
        Assert.True(deleted.Accepted);
        var afterDelete = await GetAsync<List<TaskDto>>(fixture, login, ApiRoutes.Tasks.List);
        Assert.DoesNotContain(afterDelete, t => t.Id == id);
    }

    [Fact]
    public async Task PullDoesNotDuplicateADeletionFromChangeLogAndTombstone()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000b1";

        Assert.True((await PushAsync(fixture, login, new SyncPushOperation(
            "task", id, "create", "{\"title\":\"Suppression\",\"status\":\"todo\"}", 0, "del-create"))).Accepted);
        var deleted = await PushAsync(fixture, login, new SyncPushOperation("task", id, "delete", null, 1, "del-delete"));
        Assert.True(deleted.Accepted);

        using var pull = new HttpRequestMessage(HttpMethod.Get, fixture.Url(ApiRoutes.Sync.Pull) + "?since=0");
        pull.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await fixture.Client.SendAsync(pull);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<SyncPullResponse>();
        var deletions = body!.Changes.Where(change => change.EntityId == id && change.Operation == "delete").ToList();
        Assert.Single(deletions);
        Assert.Equal(deleted.ChangeSeq, deletions[0].ChangeSeq);
    }

    [Fact]
    public async Task PushDocumentRoundTripsWithCreateAndDelete()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000d1";

        var create = await PushAsync(fixture, login, new SyncPushOperation("document", id, "create",
            "{\"title\":\"Document hors ligne\",\"mimeType\":\"text/plain\"}", 0, "d-create"));
        Assert.True(create.Accepted);

        var documents = await GetAsync<List<DocumentDto>>(fixture, login, ApiRoutes.Documents.List);
        Assert.Contains(documents, d => d.Id == id && d.Title == "Document hors ligne");

        var deleted = await PushAsync(fixture, login, new SyncPushOperation("document", id, "delete", null, 1, "d-delete"));
        Assert.True(deleted.Accepted);
        var afterDelete = await GetAsync<List<DocumentDto>>(fixture, login, ApiRoutes.Documents.List);
        Assert.DoesNotContain(afterDelete, d => d.Id == id);
    }

    [Fact]
    public async Task PushAssetRoundTripsWithCreateUpdateAndConflict()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000e1";

        var create = await PushAsync(fixture, login, new SyncPushOperation("asset", id, "create",
            "{\"name\":\"Camion 1\",\"assetType\":\"vehicle\"}", 0, "a-create"));
        Assert.True(create.Accepted);
        var update = await PushAsync(fixture, login, new SyncPushOperation("asset", id, "update",
            "{\"name\":\"Camion 2\",\"assetType\":\"vehicle\",\"status\":\"maintenance\"}", 1, "a-update"));
        Assert.True(update.Accepted);

        var asset = await GetAsync<AssetDto>(fixture, login, ApiRoutes.Assets.Get(id));
        Assert.Equal("Camion 2", asset.Name);
        Assert.Equal("maintenance", asset.Status);

        var stale = await PushAsync(fixture, login, new SyncPushOperation("asset", id, "update",
            "{\"name\":\"Écrasement\",\"assetType\":\"vehicle\"}", 1, "a-stale"));
        Assert.False(stale.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(stale.ConflictPayloadJson));
    }

    [Fact]
    public async Task PushReminderCompleteAndSnoozeAreApplied()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000f1";

        var create = await PushAsync(fixture, login, new SyncPushOperation("reminder", id, "create",
            "{\"title\":\"Rappel à terminer\",\"dueAtUtc\":\"2026-12-22T09:00:00+01:00\",\"priority\":0,\"completed\":false}", 0, "r-create"));
        Assert.True(create.Accepted);

        var update = await PushAsync(fixture, login, new SyncPushOperation("reminder", id, "update",
            "{\"title\":\"Rappel à terminer\",\"dueAtUtc\":\"2026-12-22T09:00:00+01:00\",\"priority\":0,\"completed\":true,\"snoozedUntilUtc\":\"2026-12-23T09:00:00+01:00\"}", 1, "r-update"));
        Assert.True(update.Accepted);

        var reminders = await GetAsync<List<ReminderDto>>(fixture, login, ApiRoutes.Reminders.List);
        var reminder = Assert.Single(reminders, r => r.Id == id);
        Assert.NotNull(reminder.CompletedAtUtc);
        Assert.NotNull(reminder.SnoozedUntilUtc);
    }

    [Fact]
    public async Task PushTaskCompleteThroughUpdateStampsCompletionAndReplayIsIdempotent()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000a2";

        var create = await PushAsync(fixture, login, new SyncPushOperation("task", id, "create",
            "{\"title\":\"Tâche à terminer\",\"priority\":0,\"status\":\"todo\"}", 0, "tc-create"));
        Assert.True(create.Accepted);

        var complete = new SyncPushOperation("task", id, "update",
            "{\"title\":\"Tâche à terminer\",\"priority\":0,\"status\":\"done\"}", 1, "tc-complete");
        var first = await PushAsync(fixture, login, complete);
        Assert.True(first.Accepted);

        var task = await GetAsync<TaskDto>(fixture, login, ApiRoutes.Tasks.Get(id));
        Assert.Equal("done", task.Status);
        Assert.NotNull(task.CompletedAtUtc);
        var completedAt = task.CompletedAtUtc;

        // Same idempotency key: replay must not duplicate or change the stamp.
        var replay = await PushAsync(fixture, login, complete);
        Assert.True(replay.Accepted);
        Assert.Equal(first.ChangeSeq, replay.ChangeSeq);
        var afterReplay = await GetAsync<TaskDto>(fixture, login, ApiRoutes.Tasks.Get(id));
        Assert.Equal(completedAt, afterReplay.CompletedAtUtc);
    }

    [Fact]
    public async Task PushDocumentTrashAndRestoreThroughUpdate()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);
        const string id = "0193f0a0-0000-7000-8000-0000000000d2";

        var create = await PushAsync(fixture, login, new SyncPushOperation("document", id, "create",
            "{\"title\":\"Document corbeille\",\"mimeType\":\"text/plain\"}", 0, "dt-create"));
        Assert.True(create.Accepted);

        var trash = await PushAsync(fixture, login, new SyncPushOperation("document", id, "update",
            "{\"title\":\"Document corbeille\",\"mimeType\":\"text/plain\",\"trashed\":true}", 1, "dt-trash"));
        Assert.True(trash.Accepted);
        var trashed = await GetAsync<DocumentDto>(fixture, login, ApiRoutes.Documents.Get(id));
        Assert.True(trashed.IsTrashed);

        var stale = await PushAsync(fixture, login, new SyncPushOperation("document", id, "update",
            "{\"title\":\"Document corbeille\",\"mimeType\":\"text/plain\",\"trashed\":false}", 0, "dt-stale"));
        Assert.False(stale.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(stale.ConflictPayloadJson));

        var restore = await PushAsync(fixture, login, new SyncPushOperation("document", id, "update",
            "{\"title\":\"Document corbeille\",\"mimeType\":\"text/plain\",\"trashed\":false}", 2, "dt-restore"));
        Assert.True(restore.Accepted);
        var restored = await GetAsync<DocumentDto>(fixture, login, ApiRoutes.Documents.Get(id));
        Assert.False(restored.IsTrashed);
    }

    [Fact]
    public async Task ContractRenewEndpointExtendsTheEndDateAndBumpsTheRevision()
    {
        using var directory = new TempDirectory();
        await using var fixture = await ServiceFixture.StartAsync(directory);
        var login = await CreateAdminAndLoginAsync(fixture);

        using var createRequest = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Contracts.Create))
        {
            Content = JsonContent.Create(new ContractCreateRequest("C-RENEW", "Contrat à renouveler", null, null,
                new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero), null)),
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var createResponse = await fixture.Client.SendAsync(createRequest);
        Assert.True(createResponse.IsSuccessStatusCode, await createResponse.Content.ReadAsStringAsync());
        var created = await createResponse.Content.ReadFromJsonAsync<ContractDto>();
        Assert.NotNull(created);

        using var renewRequest = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Contracts.Renew(created!.Id)));
        renewRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var renewResponse = await fixture.Client.SendAsync(renewRequest);
        Assert.True(renewResponse.IsSuccessStatusCode, await renewResponse.Content.ReadAsStringAsync());
        var renewed = await renewResponse.Content.ReadFromJsonAsync<ContractDto>();

        Assert.NotNull(renewed);
        Assert.Equal("active", renewed!.Status);
        Assert.Equal(new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero), renewed.EndDateUtc);
        Assert.True(renewed.Revision > created.Revision);
    }

    private static async Task<SyncPushResult> PushAsync(ServiceFixture fixture, LoginResponse login, SyncPushOperation operation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, fixture.Url(ApiRoutes.Sync.Push))
        { Content = JsonContent.Create(new SyncPushRequest(new[] { operation })) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await fixture.Client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        var parsed = System.Text.Json.JsonSerializer.Deserialize<SyncPushResponse>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        return parsed!.Results[0];
    }

    private static async Task<T> GetAsync<T>(ServiceFixture fixture, LoginResponse login, string route)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, fixture.Url(route));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var response = await fixture.Client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return System.Text.Json.JsonSerializer.Deserialize<T>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
    }

    private static async Task<LoginResponse> CreateAdminAndLoginAsync(ServiceFixture fixture)
    {
        var token = fixture.TokenStore.Read().Token;
        using (var req = new HttpRequestMessage(HttpMethod.Post, fixture.Url(SetupRoutes.Prefix + "/admin"))
        { Content = JsonContent.Create(new AdminAccountCreateRequest("admin", "Administrateur", Password)) })
        {
            req.Headers.Add(SetupHeaders.FirstRunToken, token);
            using var resp = await fixture.Client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
        }
        using var loginResp = await fixture.Client.PostAsJsonAsync(fixture.Url(ApiRoutes.Auth.Login), new LoginRequest("admin", Password));
        loginResp.EnsureSuccessStatusCode();
        return (await loginResp.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private sealed class ServiceFixture : IAsyncDisposable
    {
        private readonly ServiceRuntime _runtime;
        private ServiceFixture(ServiceRuntime runtime) => _runtime = runtime;
        public GuardPaths Paths { get; private init; } = null!;
        public FirstRunTokenStore TokenStore { get; private init; } = null!;
        public HttpClient Client { get; private init; } = null!;
        public static async Task<ServiceFixture> StartAsync(TempDirectory directory)
        {
            var paths = new GuardPaths(directory.Combine("root"));
            paths.EnsureCreated();
            var protector = FileKeyProtector.Create(paths.SecretDirectory);
            var runtime = await ServiceHostFactory.BuildAsync(new ServiceHostOptions
            {
                Paths = paths,
                Protector = protector,
                LoopbackPort = 0,
                EnableNotificationPipe = false,
                DnsNames = ["localhost"],
                IpAddresses = [IPAddress.Loopback],
            });
            return new ServiceFixture(runtime)
            {
                Paths = paths,
                TokenStore = new FirstRunTokenStore(paths),
                Client = CreateClient(runtime),
            };
        }
        public string Url(string route)
        {
            var addresses = _runtime.Application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
            return addresses.Single() + route;
        }
        public async ValueTask DisposeAsync() { Client.Dispose(); await _runtime.DisposeAsync(); }
        private static HttpClient CreateClient(ServiceRuntime runtime)
        {
            var pin = runtime.ServerPinSha256;
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                    certificate is not null && string.Equals(Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData())), pin, StringComparison.Ordinal),
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        }
    }
}
