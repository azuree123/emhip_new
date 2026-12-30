// Loads the package made by docs/migration/prepare_inform_package.py. See docs/migration/README.md.
//
//   dotnet run --project tools/Emhip.InformImport -- --package <folder>                      checks only
//   dotnet run --project tools/Emhip.InformImport -- --package <folder> --load
//       --documents <storage root> [--hub-id <guid>] [--replace-guest-data <database name>]
//
// The connection string comes from EMHIP_CONNECTION, so the password stays out of the shell history.

using System.Text.Json;
using Emhip.InformImport;
using Emhip.Infrastructure.Persistence;
using Emhip.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

string? Option(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;

var folder = Option("--package");
if (folder is null) return Fail("Give the package folder: --package <folder>.");

await using var file = File.OpenRead(Path.Combine(folder, "package.json"));
var package = (await JsonSerializer.DeserializeAsync<InformPackage>(file, new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;
Console.WriteLine($"Package: {package.Guests.Count:N0} guests, INFORM data up to {package.SnapshotAt:d MMM yyyy}, “Invited” = {package.Invited}.");

var load = args.Contains("--load");
var connection = Environment.GetEnvironmentVariable("EMHIP_CONNECTION");
if (load && string.IsNullOrWhiteSpace(connection)) return Fail("Set EMHIP_CONNECTION to the database to load.");

// No interceptors on purpose: see InformLoader.
await using var db = new EmhipDbContext(new DbContextOptionsBuilder<EmhipDbContext>()
    .UseSqlServer(connection ?? "Server=not-used", sql => sql.CommandTimeout(300)).Options);

if (!load)
{
    var check = new InformLoader(db, Guid.NewGuid(), storage: null);
    await check.CheckAsync(package);
    return Report(check, "Checked. Nothing was written.");
}

var documents = Option("--documents");
if (documents is null || !Directory.Exists(documents)) return Fail("Give the existing document storage folder: --documents <folder>.");

var database = db.Database.GetDbConnection().Database;
if ((await db.Database.GetPendingMigrationsAsync()).Any())
    return Fail($"{database} is behind this version of EMHIP. Deploy the app first; it updates the database on startup.");

var hubs = await db.Users.Where(u => u.IsActive).Select(u => u.HubId).Distinct().ToListAsync();
Guid hubId;
if (Option("--hub-id") is { } given)
{
    if (!Guid.TryParse(given, out hubId) || !hubs.Contains(hubId)) return Fail("--hub-id is not a hub any active staff member belongs to.");
}
else if (hubs.Count == 1) hubId = hubs[0];
else return Fail($"Active staff belong to {hubs.Count} hubs. Choose one with --hub-id: {string.Join(", ", hubs)}");

if (args.Contains("--replace-guest-data"))
{
    // Typing the name is the confirmation that this is the database meant to be emptied.
    if (Option("--replace-guest-data") != database) return Fail($"To clear the guests in {database}, pass --replace-guest-data {database}.");
    Console.WriteLine($"Clearing existing guest data from {database}…");
    await GuestDataReset.RunAsync(db, Console.WriteLine);
}

Console.WriteLine($"Loading into {database}…");
var loader = new InformLoader(db, hubId, new LocalDocumentStorage(documents), Console.WriteLine);
await loader.LoadAsync(package);
return Report(loader, "Loaded.");

static int Report(InformLoader loader, string done)
{
    foreach (var (what, count) in loader.Counts) Console.WriteLine($"  {count,7:N0}  {what}");
    if (loader.Problems.Count == 0)
    {
        Console.WriteLine(done);
        return 0;
    }

    foreach (var group in loader.Problems.GroupBy(p => p).OrderByDescending(g => g.Count()).Take(30))
        Console.WriteLine($"  PROBLEM x{group.Count()}: {group.Key}");
    return Fail($"{loader.Problems.Count:N0} problems. Nothing was loaded.");
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
