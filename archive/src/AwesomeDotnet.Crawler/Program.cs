using AwesomeDotnet.Crawler;

try
{
    var options = CrawlerOptions.Parse(args);
    var runner = new CrawlerRunner(options);
    return await runner.RunAsync(CancellationToken.None);
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
