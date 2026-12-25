using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

public sealed class XppLabWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Xpplab:ConnectionString", Environment.GetEnvironmentVariable("XPPLAB_TEST_CONNECTION") ?? "Host=localhost;Port=5433;Database=xpplab_test;Username=xpplab;Password=xpplab_dev_local");
        builder.UseSetting("Seed:Enable", "true");
    }
}
