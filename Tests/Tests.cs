
using System.Security.Claims;
using System.Text;

namespace Tests;

[Collection("API Collection")]
public class Tests
{
    private readonly HttpClient aspNetCoreClient;
    private readonly ITestOutputHelper output;

    public Tests(AspNetCoreApplicationFactory factory, ITestOutputHelper output)
    {
        this.aspNetCoreClient = factory.CreateClient();
        this.output = output;
    }

    [Fact(DisplayName = "01. Get a Token from AspNetCore")]
    public async Task GetToken()
    {
        Assert.NotEmpty(await GetTokenAsync());
    }

    // Each test gets a token of its own, so that the tests can run in any order and one at a time.
    private async Task<string> GetTokenAsync()
    {
        var login = new LoginDTO
        {
            Username = "Admin",
            Password = "Admin",
            Claims = new()
            {
                [ClaimTypes.Country] = "Kurdistan",
                [ClaimTypes.Email] = "a@a.a",
            }
        };

        var response = await aspNetCoreClient.PostAsync("login", new StringContent(System.Text.Json.JsonSerializer.Serialize(login), Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    [Fact(DisplayName = "02. Use the Token to call another AspNetCore endpoint")]
    public async Task UseToken()
    {
        this.aspNetCoreClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {await GetTokenAsync()}");

        var response = await this.aspNetCoreClient.GetAsync("hello", TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
    }

    //https://www.codit.eu/blog/locally-integration-testing-azure-functions-applications/?country_sel=be
    [Fact(DisplayName = "03. Use the Token With Functions Registered by ConfigureFunctionsWebApplication()")]
    public async Task TestFunctionsWithConfigureFunctionsWebApplication()
    {
        // The sample's build in the same configuration as this test run (Tests/bin/Debug/net11.0), which the run has just built.
        var testDirectory = new DirectoryInfo(AppContext.BaseDirectory);

        var azureFunctionSampleDirectory = Path.Combine(testDirectory.Parent!.Parent!.Parent!.Parent!.FullName, "AzureFunctions.Sample", "bin", testDirectory.Parent.Name, testDirectory.Name);

        //Wrapped around using. Because the function app stays open and prevents you from building the solution if not dispossed
        await using (var app = (await TemporaryAzureFunctionsApplication.StartNewAsync(new DirectoryInfo(azureFunctionSampleDirectory))))
        {
            var httpClient = new HttpClient();

            var unauthenticatedResponse = await httpClient.GetAsync("http://localhost:7050/api/hello", TestContext.Current.CancellationToken);

            var unauthenticatedResponseOnClass = await httpClient.GetAsync("http://localhost:7050/api/authorized-on-class", TestContext.Current.CancellationToken);

            var unauthenticatedAnonymousResponse = await httpClient.GetAsync("http://localhost:7050/api/allow-anonymous", TestContext.Current.CancellationToken);

            Assert.Equal(401, (int)unauthenticatedResponse.StatusCode);

            Assert.Equal(401, (int)unauthenticatedResponseOnClass.StatusCode);

            Assert.Equal(200, (int)unauthenticatedAnonymousResponse.StatusCode);

            httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {await GetTokenAsync()}");

            var authenticatedResponse = await httpClient.GetAsync("http://localhost:7050/api/hello", TestContext.Current.CancellationToken);

            var authenticatedResponseOnClass = await httpClient.GetAsync("http://localhost:7050/api/authorized-on-class", TestContext.Current.CancellationToken);

            var authenticatedAnonymousResponse = await httpClient.GetAsync("http://localhost:7050/api/allow-anonymous", TestContext.Current.CancellationToken);

            Assert.Equal(200, (int)authenticatedResponse.StatusCode);
            Assert.Equal(200, (int)authenticatedResponseOnClass.StatusCode);
            Assert.Equal(200, (int)authenticatedAnonymousResponse.StatusCode);

            Assert.Equal("Hello", await authenticatedResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal("Hello", await authenticatedResponseOnClass.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal("Hello", await authenticatedAnonymousResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            var claimsResponse = await httpClient.GetAsync("http://localhost:7050/api/claims", TestContext.Current.CancellationToken);

            var claimsDictionary_IActionResult = System.Text.Json.Nodes.JsonNode.Parse(await claimsResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!
                .AsObject().ToDictionary(x => x.Key, x => x.Value!.GetValue<string>());

            Assert.Equal("Admin", claimsDictionary_IActionResult[ClaimTypes.NameIdentifier]);
            Assert.Equal("Kurdistan", claimsDictionary_IActionResult[ClaimTypes.Country]);
            Assert.Equal("a@a.a", claimsDictionary_IActionResult[ClaimTypes.Email]);

            var usaResident = await httpClient.GetAsync("http://localhost:7050/api/usa-resident", TestContext.Current.CancellationToken);

            Assert.Equal(403, (int)usaResident.StatusCode);

            var kurdistan_IActionResult = await httpClient.GetAsync("http://localhost:7050/api/kurdistan-resident", TestContext.Current.CancellationToken);

            Assert.Equal(200, (int)kurdistan_IActionResult.StatusCode);
        }
    }
}