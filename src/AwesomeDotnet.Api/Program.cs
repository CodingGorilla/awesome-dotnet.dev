using AwesomeDotnet.Api;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureFunctionsWebApplication()
    .ConfigureServices(services =>
    {
        services.AddSingleton(SubmissionSettings.FromEnvironment());
        services.AddSingleton<CatalogLookup>();
        services.AddSingleton<ISubmissionStore>(sp =>
            SubmissionStoreFactory.Create(sp.GetRequiredService<SubmissionSettings>()));
        services.AddSingleton(sp => ProblemReportStoreFactory.Create(sp.GetRequiredService<SubmissionSettings>()).Reports);
        services.AddSingleton(sp => ProblemReportStoreFactory.Create(sp.GetRequiredService<SubmissionSettings>()).Edits);
        services.AddHttpClient("outbound", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "awesome-dotnet.dev-submissions/1.0 (+https://github.com/CodingGorilla/awesome-dotnet.dev)");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        });
        services.AddHttpClient("foundry", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(25);
        });
        services.AddSingleton<DeterministicChecker>();
        services.AddSingleton<ListingStandards>();
        services.AddSingleton<ReviewFactsCollector>();
        services.AddSingleton<FoundryClient>();
        services.AddSingleton<AiReviewer>();
        services.AddSingleton<SubmissionService>();
        services.AddSingleton<ProblemReportService>();
    })
    .Build();

host.Run();
