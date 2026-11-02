using App.LibrarySpike;
var result = await LibrarySpikeHarness.RunAsync(); Console.WriteLine(result.Report); return result.Passed ? 0 : 1;
