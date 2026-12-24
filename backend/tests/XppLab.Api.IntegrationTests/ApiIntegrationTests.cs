using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace XppLab.Api.IntegrationTests;

public sealed class ApiIntegrationTests : IClassFixture<XppLabWebApplicationFactory>
{
    private readonly XppLabWebApplicationFactory _factory;

    public ApiIntegrationTests(XppLabWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateClient() => _factory.CreateClient();

    private static string UniqueEmail() => "it-" + Guid.NewGuid().ToString("N") + "@example.com";

    private static string FindSeedContentPath()
    {
        return Path.Combine(AppContext.BaseDirectory, "SeedData", "content.json");
    }

    private static JsonDocument LoadSeedContent()
    {
        return JsonDocument.Parse(File.ReadAllText(FindSeedContentPath()));
    }

    private static string GetExerciseSolutionCode(JsonDocument content, string slug)
    {
        foreach (var exercise in content.RootElement.GetProperty("exercises").EnumerateArray())
        {
            if (exercise.GetProperty("slug").GetString() == slug)
            {
                return exercise.GetProperty("solutionCode").GetString() ?? string.Empty;
            }
        }
        throw new InvalidOperationException($"Exercise '{slug}' not found in seed content.");
    }

    private static JsonElement? FindExerciseBySlug(JsonElement exerciseList, string slug)
    {
        foreach (var exercise in exerciseList.EnumerateArray())
        {
            if (exercise.GetProperty("slug").GetString() == slug)
            {
                return exercise;
            }
        }
        return null;
    }

    private async Task<HttpClient> CreateAuthedClientAsync(string email)
    {
        var client = CreateClient();
        var register = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            displayName = "Integration Test " + email,
            password = "Passw0rd!"
        });
        if (!register.IsSuccessStatusCode)
        {
            register = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Passw0rd!" });
        }

        string? cookie = null;
        if (register.Headers.TryGetValues("Set-Cookie", out var values))
        {
            foreach (var value in values)
            {
                if (value.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal))
                {
                    cookie = value.Split(';')[0];
                }
            }
        }

        var authed = CreateClient();
        if (cookie is not null)
        {
            authed.DefaultRequestHeaders.Add("Cookie", cookie);
        }
        return authed;
    }

    [Fact]
    public async Task HealthLive_ReturnsLiveStatus()
    {
        var client = CreateClient();
        var response = await client.GetAsync("/health/live");
        Assert.True(response.IsSuccessStatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("live", body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task GetModules_ReturnsSeededModules()
    {
        var client = CreateClient();
        var response = await client.GetAsync("/api/v1/modules");
        Assert.True(response.IsSuccessStatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, body.ValueKind);
        Assert.Equal(12, body.GetArrayLength());
    }

    [Fact]
    public async Task GetExercise_DoesNotLeakSolutionOrHiddenTests()
    {
        var client = CreateClient();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/exercises");
        var exercise = FindExerciseBySlug(list, "first-variable-guided");
        Assert.NotNull(exercise);
        var id = exercise!.Value.GetProperty("id").GetString();

        var detailResponse = await client.GetAsync($"/api/v1/exercises/{id}");
        Assert.True(detailResponse.IsSuccessStatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(detail.TryGetProperty("solutionCode", out _));
        Assert.False(detail.TryGetProperty("SolutionCode", out _));
        if (detail.TryGetProperty("testCases", out var testCases))
        {
            foreach (var testCase in testCases.EnumerateArray())
            {
                var visibility = testCase.GetProperty("visibility").GetString();
                Assert.NotEqual("hidden", visibility);
            }
        }
    }

    [Fact]
    public async Task CheckExerciseWithCorrectSolution_Passes_AndIsIdempotent()
    {
        var client = CreateClient();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/exercises");
        var exercise = FindExerciseBySlug(list, "first-variable-guided");
        Assert.NotNull(exercise);
        var id = exercise!.Value.GetProperty("id").GetString();
        var content = LoadSeedContent();
        var solution = GetExerciseSolutionCode(content, "first-variable-guided");

        var authed = await CreateAuthedClientAsync(UniqueEmail());
        var request = new { code = solution, answer = string.Empty, clientAttemptId = "attempt-" + id, hintsUsed = 0 };

        var response = await authed.PostAsJsonAsync($"/api/v1/exercises/{id}/check", request);
        Assert.True(response.IsSuccessStatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("passed").GetBoolean());

        var replay = await authed.PostAsJsonAsync($"/api/v1/exercises/{id}/check", request);
        Assert.True(replay.IsSuccessStatusCode);
        var json2 = await replay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(json.GetProperty("attemptId").GetString(), json2.GetProperty("attemptId").GetString());
        Assert.True(json2.GetProperty("passed").GetBoolean());
    }

    [Fact]
    public async Task CheckExerciseWithWrongCode_Fails()
    {
        var client = CreateClient();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/exercises");
        var exercise = FindExerciseBySlug(list, "first-variable-guided");
        Assert.NotNull(exercise);
        var id = exercise!.Value.GetProperty("id").GetString();

        var authed = await CreateAuthedClientAsync(UniqueEmail());
        var response = await authed.PostAsJsonAsync($"/api/v1/exercises/{id}/check",
            new { code = "int quantity = 1;", answer = string.Empty, clientAttemptId = (string?)null, hintsUsed = 0 });
        Assert.True(response.IsSuccessStatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(json.GetProperty("passed").GetBoolean());
    }

    [Fact]
    public async Task CheckMultipleChoiceWithCorrectAnswer_Passes()
    {
        var client = CreateClient();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/exercises");
        var exercise = FindExerciseBySlug(list, "aot-overview-concept");
        Assert.NotNull(exercise);
        var id = exercise!.Value.GetProperty("id").GetString();

        var authed = await CreateAuthedClientAsync(UniqueEmail());
        var response = await authed.PostAsJsonAsync($"/api/v1/exercises/{id}/check",
            new { code = string.Empty, answer = "The design-time hierarchy of application objects", clientAttemptId = (string?)null, hintsUsed = 0 });
        Assert.True(response.IsSuccessStatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("passed").GetBoolean());
    }

    [Fact]
    public async Task DraftRevisionConflict_Returns409()
    {
        var client = CreateClient();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/exercises");
        var exercise = FindExerciseBySlug(list, "first-variable-guided");
        Assert.NotNull(exercise);
        var id = exercise!.Value.GetProperty("id").GetString();

        var authed = await CreateAuthedClientAsync(UniqueEmail());

        var initial = await authed.GetFromJsonAsync<JsonElement>($"/api/v1/exercises/{id}/draft");
        Assert.Equal(0, initial.GetProperty("revision").GetInt32());

        var put1 = await authed.PutAsJsonAsync($"/api/v1/exercises/{id}/draft", new { code = "int a = 1;" });
        Assert.True(put1.IsSuccessStatusCode);

        var conflict = await authed.PutAsJsonAsync($"/api/v1/exercises/{id}/draft",
            new { code = "int b = 2;", expectedRevision = 99L });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var put3 = await authed.PutAsJsonAsync($"/api/v1/exercises/{id}/draft",
            new { code = "int b = 2;", expectedRevision = 1L });
        Assert.True(put3.IsSuccessStatusCode);

        var final = await authed.GetFromJsonAsync<JsonElement>($"/api/v1/exercises/{id}/draft");
        Assert.Equal(2, final.GetProperty("revision").GetInt32());
        Assert.Equal("int b = 2;", final.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Preferences_GetAndPatch()
    {
        var authed = await CreateAuthedClientAsync(UniqueEmail());
        var get = await authed.GetFromJsonAsync<JsonElement>("/api/v1/preferences");
        Assert.Equal("system", get.GetProperty("theme").GetString());

        var patch = await authed.PatchAsJsonAsync("/api/v1/preferences", new { theme = "light", editorFontSize = 16 });
        Assert.True(patch.IsSuccessStatusCode);
        var json = await patch.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("light", json.GetProperty("theme").GetString());
        Assert.Equal(16, json.GetProperty("editorFontSize").GetInt32());
    }

    [Fact]
    public async Task ExerciseHints_ReturnProgressiveHints()
    {
        var client = CreateClient();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/exercises");
        var exercise = FindExerciseBySlug(list, "first-variable-guided");
        Assert.NotNull(exercise);
        var id = exercise!.Value.GetProperty("id").GetString();

        var authed = await CreateAuthedClientAsync(UniqueEmail());
        var response = await authed.PostAsync($"/api/v1/exercises/{id}/hints/1", new StringContent(string.Empty));
        Assert.True(response.IsSuccessStatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, json.GetProperty("level").GetInt32());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("body").GetString()));
    }

    [Fact]
    public async Task ExecutionRun_ReturnsOutput()
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/execution/run", new { code = "info(2+3);" });
        Assert.True(response.IsSuccessStatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("success", json.GetProperty("status").GetString());
        var output = json.GetProperty("output");
        Assert.Equal(JsonValueKind.Array, output.ValueKind);
        var joined = string.Join("\n", output.EnumerateArray().Select(a => a.GetString()));
        Assert.Contains("5", joined);
    }

    [Fact]
    public async Task ProtectedEndpoints_Return401_WhenUnauthenticated()
    {
        var client = CreateClient();
        var account = await client.GetAsync("/api/v1/account");
        Assert.Equal(HttpStatusCode.Unauthorized, account.StatusCode);

        var check = await client.PostAsJsonAsync("/api/v1/exercises/00000000-0000-0000-0000-000000000000/check",
            new { code = "info(1);", answer = string.Empty, clientAttemptId = (string?)null, hintsUsed = 0 });
        Assert.Equal(HttpStatusCode.Unauthorized, check.StatusCode);

        var hints = await client.PostAsync("/api/v1/exercises/00000000-0000-0000-0000-000000000000/hints/1", new StringContent(string.Empty));
        Assert.Equal(HttpStatusCode.Unauthorized, hints.StatusCode);
    }
}
