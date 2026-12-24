using AwesomeDotnet.Core;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    PrintUsage();
    return args.Length == 0 ? 1 : 0;
}

var command = args[0];
return command switch
{
    "apply" => await ApplyAsync(),
    "mark-published" => await MarkPublishedAsync(),
    "recheck" => await RecheckAsync(args[1..]),
    _ => Fail($"Unknown command '{command}'.")
};

static void PrintUsage()
{
    Console.WriteLine("Usage: awesome-dotnet apply|mark-published|recheck");
    Console.WriteLine("  apply           Add approved submissions, apply pending catalog edits, and remove entries marked for deletion.");
    Console.WriteLine("  mark-published  Mark those submissions published and catalog edits applied after the catalog commit.");
    Console.WriteLine("  recheck         Recheck every existing project in data/projects.json in place.");
}

static async Task<int> ApplyAsync()
{
    var settings = PublisherSettings.FromEnvironment();
    var store = SubmissionBlobStore.Create(settings);
    var editStore = CatalogEditBlobStore.Create(settings);
    var catalogPath = settings.ResolveProjectsPath();
    return await PublishCatalog.ApplyAsync(store, editStore, catalogPath, CancellationToken.None);
}

static async Task<int> MarkPublishedAsync()
{
    var settings = PublisherSettings.FromEnvironment();
    var store = SubmissionBlobStore.Create(settings);
    var editStore = CatalogEditBlobStore.Create(settings);
    var catalogPath = settings.ResolveProjectsPath();
    return await PublishCatalog.MarkPublishedAsync(store, editStore, catalogPath, CancellationToken.None);
}

static async Task<int> RecheckAsync(string[] recheckArgs)
{
    try
    {
        var options = RecheckOptions.Parse(recheckArgs);
        var runner = new RecheckRunner(options);
        return await runner.RunAsync(CancellationToken.None);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
