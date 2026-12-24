using AwesomeDotnet.Rechecker;

try
{
    var options = RecheckOptions.Parse(args);
    var runner = new RecheckRunner(options);
    return await runner.RunAsync(CancellationToken.None);
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
