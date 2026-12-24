using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

public sealed class XppLabWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Xpplab:ConnectionString", "Host=localhost;Port=5433;Database=xpplab;Username=xpplab;Password=xpplab_dev_local");
        builder.UseSetting("Seed:Enable", "true");
    }
}
