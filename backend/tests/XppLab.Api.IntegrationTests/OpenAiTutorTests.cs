using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using XppLab.Api.Endpoints;

namespace XppLab.Api.IntegrationTests;

public sealed class OpenAiTutorTests
{
    [Fact]
    public async Task ConfiguredProviderUsesBoundedRequestAndParsesOutputText()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tutor:Enabled"] = "true",
            ["Tutor:ApiKey"] = "test-key-not-real",
            ["Tutor:Model"] = "test-model"
        }).Build();
        using var handler = new StubHandler();
        using var client = new HttpClient(handler);
        var tutor = new OpenAiTutor(client, config, NullLogger<OpenAiTutor>.Instance);
        var response = await tutor.AskAsync("How should I start?", "Variables", "Declare an integer", new string('x', 5000), CancellationToken.None);
        Assert.Equal("Start with the type and variable name.", response);
        Assert.Equal("https://api.openai.com/v1/responses", handler.Url);
        Assert.NotNull(handler.Body);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.False(body.RootElement.GetProperty("store").GetBoolean());
        Assert.Equal(700, body.RootElement.GetProperty("max_output_tokens").GetInt32());
        using var input = JsonDocument.Parse(body.RootElement.GetProperty("input").GetString()!);
        Assert.Equal(4000, input.RootElement.GetProperty("learnerCode").GetString()!.Length);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public string? Url;
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri?.AbsoluteUri;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    {"output":[{"type":"reasoning"},{"type":"message","content":[{"type":"output_text","text":"Start with the type and variable name."}]}]}
                    """, Encoding.UTF8, "application/json")
            };
        }
    }
}
