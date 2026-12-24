using AwesomeDotnet.Publisher;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    Console.WriteLine("Usage: AwesomeDotnet.Publisher apply|mark-published");
    Console.WriteLine("  apply           Add approved, unpublished submissions to data/projects.json.");
    Console.WriteLine("  mark-published  Mark those submissions published after the catalog commit.");
    return args.Length == 0 ? 1 : 0;
}

var command = args[0];
var settings = PublisherSettings.FromEnvironment();
var store = SubmissionBlobStore.Create(settings);
var catalogPath = settings.ResolveProjectsPath();

return command switch
{
    "apply" => await PublishCatalog.ApplyAsync(store, catalogPath, CancellationToken.None),
    "mark-published" => await PublishCatalog.MarkPublishedAsync(store, catalogPath, CancellationToken.None),
    _ => Fail($"Unknown command '{command}'.")
};

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
